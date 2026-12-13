using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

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
        public Dictionary<string, long> Received { get; set; } = new();

        internal static AdvertisementLedger Initialize(long now) => new() { FirstSeen = now };

        internal static void Record(PlayerData data, CommandKind kind, CommandResult result, long now)
        {
            if (kind == CommandKind.Begin)
            {
                if (data.Load(AdProgress.WinCoins) != 0) data.Set(AdProgress.WinCoins, 0);
                return;
            }
            if (kind != CommandKind.Win) return;
            var ledger = data.Load(Key) ?? Initialize(now);
            ledger.Wins = checked(ledger.Wins + 1);
            data.Set(AdProgress.WinCoins, result.CoinsDelta);
            data.Set(Key, ledger);
        }

        internal static void RecordGift(PlayerData data, CommandResult result)
        {
            data.Set(AdProgress.GiftCoins, result.CoinsDelta);
            data.Set(AdProgress.GiftDiamonds, result.DiamondsDelta);
        }

        internal static void RecordPurchase(PlayerData data, long now)
        {
            var ledger = data.Load(Key) ?? Initialize(now);
            ledger.Purchased = now;
            data.Set(Key, ledger);
        }

        internal sealed class Ticket
        {
            public string Id { get; set; }
            public long ExpiresAt { get; set; }
            public string AttemptId { get; set; }
            public string AbilityId { get; set; }
            public int PriorUses { get; set; }
            public int Win { get; set; }
            public RewardDefinition Reward { get; set; }
        }

        internal string Prepare(PlayerData data, AdvertisingDefinition ads, EconomyDefinition round,
            AdPlacement placement, long now, long deadline)
        {
            var attempt = data.Load(SaveKeys.Attempt);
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
                    ticket.Reward = new RewardDefinition { Diamonds = ads.ShopDiamonds };
                    break;
                case AdPlacement.Gift:
                    ticket.Reward = new RewardDefinition
                    {
                        Coins = data.Load(AdProgress.GiftCoins), Diamonds = data.Load(AdProgress.GiftDiamonds)
                    };
                    break;
                case AdPlacement.Win:
                    ticket.Win = Wins;
                    ticket.Reward = new RewardDefinition { Coins = data.Load(AdProgress.WinCoins) };
                    break;
                default:
                    return null;
            }

            // A native close can precede the provider event. A retry reuses its exact quote.
            if (Pending.TryGetValue(placement, out var prior) && prior.ExpiresAt > now)
                return prior.AttemptId == ticket.AttemptId && prior.Win == ticket.Win &&
                    prior.PriorUses == ticket.PriorUses ? prior.Id : null;
            ticket.Id = Guid.NewGuid().ToString("N");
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
                if (Received[id] < now - 2 * Day) Received.Remove(id);
        }

        private void Reserve(PlayerData data)
        {
            data.Set(Key, this);
            // Include the player's lock in this batch without changing the visible economy revision.
            data.Set(SaveKeys.Revision, data.Load(SaveKeys.Revision));
        }

        internal bool Confirm(PlayerData data, AdPlacement placement, string ticketId, string eventId, long now)
        {
            if (Received.ContainsKey(eventId)) return true;
            if (!Pending.TryGetValue(placement, out var ticket) || ticket.Id != ticketId || now >= ticket.ExpiresAt)
                return false;

            if (ticket.AttemptId != null)
            {
                var attempt = data.Load(SaveKeys.Attempt);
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
                data.Set(SaveKeys.Attempt, attempt);
            }
            else
            {
                var reward = ticket.Reward;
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
            Received.Add(eventId, now);
            LastAd = now;
            WinsAtLastAd = Wins;
            data.Set(Key, this);
            data.Set(SaveKeys.Revision, checked(data.Load(SaveKeys.Revision) + 1));
            return true;
        }
    }
}
