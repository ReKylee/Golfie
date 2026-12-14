using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.RemoteConfig.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// Protected ad reservations. Only verified provider callbacks consume reward tickets.
    /// </summary>
    internal sealed class AdvertisementLedger
    {
        internal static readonly SaveKey<AdvertisementLedger> Key = new("advertising");
        private const long Day = 86400;
        private const int TicketLifetime = 15 * 60;

        public long FirstSeen { get; set; }
        public long Purchased { get; set; }
        public long LastAd { get; set; }
        public int Wins { get; set; }
        public int WinsAtLastAd { get; set; }
        public int Interstitials { get; set; }
        public Dictionary<AdPlacement, Ticket> Pending { get; set; } = new();
        public Dictionary<string, Delivery> Received { get; set; } = new();

        internal static AdvertisementLedger Initialize(long now) => new() { FirstSeen = now };

        internal static IEnumerable<string> Keys(AdPlacement placement, bool reserving)
        {
            yield return Key.Name;
            if (reserving || placement is AdPlacement.Continue or AdPlacement.Undo)
                yield return SaveKeys.Attempt.Name;
            if (placement != AdPlacement.Continue)
                yield return SaveKeys.Progress.Name;
        }

        internal static void Record(PlayerData data, CommandKind kind, CommandResult result, long now)
        {
            if (kind == CommandKind.Begin)
            {
                if (data.Load(AdProgress.WinCoins) != 0) data.Set(AdProgress.WinCoins, 0);
                return;
            }
            if (kind != CommandKind.Win) return;
            var ledger = data.LoadRecord(Key) ?? Initialize(now);
            ledger.Wins = checked(ledger.Wins + 1);
            data.Set(AdProgress.WinCoins, result.CoinsDelta);
            data.SetRecord(Key, ledger);
        }

        internal static void RecordGift(PlayerData data, CommandResult result)
        {
            data.Set(AdProgress.GiftCoins, result.CoinsDelta);
            data.Set(AdProgress.GiftDiamonds, result.DiamondsDelta);
        }

        internal static void RecordPurchase(PlayerData data, long now)
        {
            var ledger = data.LoadRecord(Key) ?? Initialize(now);
            ledger.Purchased = now;
            data.SetRecord(Key, ledger);
        }

        internal sealed class Ticket
        {
            public string Id { get; set; }
            public long ExpiresAt { get; set; }
            public string AttemptId { get; set; }
            public string AbilityId { get; set; }
            public int PriorUses { get; set; }
            public int Win { get; set; }
            public AdReceipt Quote { get; set; }
        }

        internal sealed class Delivery
        {
            public long At { get; set; }
            public AdPlacement Placement { get; set; }
            public string TicketId { get; set; }
            public AdReceipt Receipt { get; set; }
        }

        internal string Prepare(PlayerData data, AdvertisingDefinition ads, EconomyDefinition round,
            AdPlacement placement, long now, long deadline, Metadata assignment)
        {
            var attempt = data.LoadRecord(SaveKeys.Attempt);
            if (deadline > 0 && deadline <= now ||
                !ads.Allows(placement, attempt, now, data.Load) ||
                attempt != null && now - attempt.StartedAt >= EconomyLimits.OfflineLifetimeSeconds)
                return null;

            if (placement == AdPlacement.Interstitial)
            {
                if (Wins < ads.MinimumWins || now - FirstSeen < ads.MinimumDays * Day ||
                    Wins - WinsAtLastAd < ads.LevelInterval || now - LastAd < ads.CooldownSeconds ||
                    Purchased > 0 && now - Purchased < ads.PurchaseSuppressionDays * Day ||
                    data.Load(AdProgress.WinCoins) <= 0)
                    return null;

                // Reserve before presentation. A display failure can only reduce interruptions.
                StartDay(now);
                if (Interstitials >= ads.InterstitialDailyLimit) return null;
                Interstitials++;
                LastAd = now;
                WinsAtLastAd = Wins;
                Reserve(data);
                return Guid.NewGuid().ToString("N");
            }

            long expiresAt = Math.Min(now + TicketLifetime, (now / Day + 1) * Day);
            var ticket = new Ticket
            {
                AttemptId = attempt?.Id,
                ExpiresAt = deadline > 0 ? Math.Min(expiresAt, deadline) : expiresAt
            };
            RewardDefinition reward = default;
            switch (placement)
            {
                case AdPlacement.Continue:
                    if (round.Continue.DiamondPrices.Length == 0 || round.Continue.ExtraMoves <= 0) return null;
                    break;
                case AdPlacement.Undo:
                    if (!round.AbilityRules.TryGetValue(ads.RewardedUndoAbilityId, out var undo) ||
                        undo.Effect != AbilityEffect.Undo || data.Load(SaveKeys.Coins) >= undo.CoinsPrice) return null;
                    var free = SaveKeys.FreeUses(undo.Id);
                    if (undo.FreeUsesAvailable(data.Load(free.Remaining), data.Load(free.Week), AbilityDefinition.WeekAt(now)) > 0)
                        return null;
                    ticket.AbilityId = undo.Id;
                    ticket.PriorUses = attempt.AbilityUses.GetValueOrDefault(undo.Id);
                    if (undo.MaxUsesPerAttempt > 0 && ticket.PriorUses >= undo.MaxUsesPerAttempt) return null;
                    break;
                case AdPlacement.Shop:
                    reward.Diamonds = ads.ShopDiamonds;
                    break;
                case AdPlacement.Gift:
                    reward = new RewardDefinition
                    {
                        Coins = data.Load(AdProgress.GiftCoins), Diamonds = data.Load(AdProgress.GiftDiamonds)
                    };
                    break;
                case AdPlacement.Win:
                    ticket.Win = Wins;
                    reward.Coins = data.Load(AdProgress.WinCoins);
                    break;
                default:
                    return null;
            }

            // Preserve a payable quote across native close. A different attempt or spent Undo
            // invalidates the old ticket, so it must not block a new round for fifteen minutes.
            if (Pending.TryGetValue(placement, out var prior) && prior.ExpiresAt > now &&
                prior.AttemptId == ticket.AttemptId)
            {
                if (prior.Win != ticket.Win || prior.AbilityId != ticket.AbilityId) return null;
                if (prior.PriorUses == ticket.PriorUses) return prior.Id;
            }
            ticket.Id = Guid.NewGuid().ToString("N");
            if (ticket.AttemptId == null)
                ticket.Quote = new AdReceipt
                {
                    Reward = reward, AssignmentId = assignment.AssignmentId,
                    ConfigAssignmentHash = assignment.ConfigAssignmentHash
                };
            Pending[placement] = ticket;
            Reserve(data);
            return ticket.Id;
        }

        private void StartDay(long now)
        {
            if (LastAd / Day == now / Day) return;
            Interstitials = 0;
            // The ingress rejects stale signed events. Retain two days of delivery acknowledgements.
            foreach (string id in new List<string>(Received.Keys))
                if (Received[id].At < now - 2 * Day) Received.Remove(id);
        }

        // Only openings with unsettled reservations read this ledger. Pending tickets survive a refresh.
        internal Dictionary<AdPlacement, AdReceipt> Resolve(Dictionary<AdPlacement, string> tickets, long now)
        {
            Dictionary<AdPlacement, AdReceipt> results = null;
            foreach (var ticket in tickets)
            {
                if (Pending.TryGetValue(ticket.Key, out var pending) && pending.Id == ticket.Value &&
                    pending.ExpiresAt > now) continue;
                (results ??= new()).Add(ticket.Key, default);
            }
            if (results == null) return null;

            // Search the short provider replay window once, without a second index or another Cloud Save key.
            foreach (var delivery in Received.Values)
                if (tickets.TryGetValue(delivery.Placement, out var id) && id == delivery.TicketId)
                    results[delivery.Placement] = delivery.Receipt;
            return results;
        }

        private void Reserve(PlayerData data)
        {
            data.SetRecord(Key, this);
            // Include the player's lock in this batch without changing the visible economy revision.
            data.SetRecord(SaveKeys.Revision, data.LoadRecord(SaveKeys.Revision));
        }

        internal bool Confirm(PlayerData data, AdPlacement placement, string ticketId, string eventId, long now)
        {
            if (Received.TryGetValue(eventId, out var prior))
                return prior.Placement == placement && prior.TicketId == ticketId;
            if (!Pending.TryGetValue(placement, out var ticket) || ticket.Id != ticketId || now >= ticket.ExpiresAt)
                return false;

            if (ticket.AttemptId != null)
            {
                var attempt = data.LoadRecord(SaveKeys.Attempt);
                if (attempt?.Id != ticket.AttemptId || now - attempt.StartedAt >= EconomyLimits.OfflineLifetimeSeconds)
                    return false;
                if (placement == AdPlacement.Continue)
                {
                    if (attempt.Continues != 0) return false;
                    attempt.Continues = 1;
                }
                else
                {
                    if (attempt.AbilityUses.GetValueOrDefault(ticket.AbilityId) != ticket.PriorUses) return false;
                    attempt.AbilityUses[ticket.AbilityId] = checked(ticket.PriorUses + 1);
                }
                data.SetRecord(SaveKeys.Attempt, attempt);
            }
            else
            {
                var reward = ticket.Quote.Reward;
                data.Credit(SaveKeys.Coins, reward.Coins);
                data.Credit(SaveKeys.Diamonds, reward.Diamonds);
                if (placement == AdPlacement.Win && ticket.Win == Wins) data.Set(AdProgress.WinCoins, 0);
                if (placement == AdPlacement.Gift)
                {
                    data.Set(AdProgress.GiftCoins, 0);
                    data.Set(AdProgress.GiftDiamonds, 0);
                }
            }

            StartDay(now);
            if (placement != AdPlacement.Continue)
            {
                int today = checked((int)(now / Day));
                var counter = AdProgress.Allowance(placement);
                int uses = data.Load(counter.Day) == today ? data.Load(counter.Uses) : 0;
                if (uses == 0) data.Set(counter.Day, today);
                data.Set(counter.Uses, checked(uses + 1));
            }
            Pending.Remove(placement);
            var receipt = ticket.Quote;
            receipt.Revision = checked(data.LoadRecord(SaveKeys.Revision) + 1);
            Received.Add(eventId, new Delivery { At = now, Placement = placement, TicketId = ticketId, Receipt = receipt });
            LastAd = now;
            WinsAtLastAd = Wins;
            data.SetRecord(Key, this);
            data.SetRecord(SaveKeys.Revision, receipt.Revision);
            return true;
        }
    }
}
