using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;

namespace Golfie.Save
{
    /// <summary>
    /// A player checkpoint. Only a private candidate can be changed before the file is committed.
    /// </summary>
    internal sealed partial class PlayerSave
    {
        internal const string ChangedElsewhere = "Progress changed on another device. Review this request.";
        public SessionInfo Session { get; set; }
        public long Revision { get; set; }
        public Dictionary<string, int> Values { get; set; } = new(StringComparer.Ordinal);
        public AttemptData Attempt { get; set; }
        public OfflinePermit Offline { get; set; }
        public AttemptData LocalAttempt { get; set; }
        public string LocalPermitId { get; set; }
        public int LocalSlot { get; set; }
        public List<GameCommand> Pending { get; set; } = new();
        public PendingBatch InFlight { get; set; }
        public Dictionary<AdPlacement, string> AdTickets { get; set; }
        public Dictionary<string, Checkout> Checkouts { get; set; }
        public string Conflict { get; set; }
        public int IneligibleWins { get; set; }

        internal bool UnavailableOfflineRound => LocalAttempt != null && Session?.Definition != null &&
            LocalAttempt.RulesVersion != Session.Selection &&
            Array.IndexOf(Session.RetainedSelections, LocalAttempt.RulesVersion) < 0;

        // Commands and confirmations are immutable once accepted. Balances are copied only on a delta.
        internal PlayerSave Candidate()
        {
            var next = (PlayerSave)MemberwiseClone();
            next.Pending = new List<GameCommand>(Pending);
            return next;
        }

        internal void EndOfflineRound()
        {
            LocalAttempt = null;
            LocalPermitId = null;
            LocalSlot = 0;
        }

        // The request ID is enough to correlate an order. Google keeps the token and
        // Cloud Code keeps the nonce, grant amounts and authoritative purchase terms.
        internal sealed class Checkout
        {
            public string RulesVersion { get; }
            public long ExpiresAt { get; }

            public Checkout(string rulesVersion, long expiresAt)
            {
                RulesVersion = rulesVersion;
                ExpiresAt = expiresAt;
            }
        }

        internal void RetainCheckout(PreparePurchaseRequest request, long expiresAt)
        {
            Checkouts = Checkouts == null ? new(StringComparer.Ordinal) : new(Checkouts, StringComparer.Ordinal);
            Checkouts[request.RequestId] = new Checkout(request.ExpectedRulesVersion, expiresAt);
        }

        internal List<string> AbandonedCheckouts(long now, ISet<string> openOrders)
        {
            List<string> expired = null;
            foreach (var pair in Checkouts)
                if (pair.Value.ExpiresAt <= now && !openOrders.Contains(pair.Key))
                    (expired ??= new List<string>()).Add(pair.Key);
            return expired;
        }

        internal void ReleaseCheckouts(IEnumerable<string> requests)
        {
            Checkouts = new Dictionary<string, Checkout>(Checkouts, StringComparer.Ordinal);
            foreach (string id in requests) Checkouts.Remove(id);
            if (Checkouts.Count == 0) Checkouts = null;
        }

        // InFlight identifies a frozen prefix. Later offline wins never change an uncertain request.
        internal sealed class PendingBatch
        {
            public string Id { get; }
            public long Revision { get; }
            public int Count { get; }
            public string Fingerprint { get; }

            public PendingBatch(string id, long revision, int count, string fingerprint)
            {
                Id = id;
                Revision = revision;
                Count = count;
                Fingerprint = fingerprint;
            }
        }

        internal ExecuteBatchRequest PrepareBatch()
        {
            if (InFlight != null || Pending.Count == 0)
                throw new InvalidOperationException("A new batch requires unsent commands.");

            var first = Pending[0];
            int count = 1;
            if (first.Kind == CommandKind.OfflineWin)
            {
                while (count < Pending.Count && count < EconomyLimits.BatchCommands &&
                    Pending[count].Kind == CommandKind.OfflineWin &&
                    Pending[count].AttemptId == first.AttemptId &&
                    Pending[count].RulesVersion == first.RulesVersion)
                    count++;
            }

            string id = Guid.NewGuid().ToString("N");
            var request = Request(id, Revision, count);
            string hash = RequestFingerprint.Batch(Session.ProfileKey, request);
            InFlight = new PendingBatch(id, Revision, count, hash);
            return request;
        }

        private ExecuteBatchRequest Request(string id, long revision, int count)
        {
            var commands = new GameCommand[count];
            Pending.CopyTo(0, commands, 0, count);
            return new ExecuteBatchRequest { BatchId = id, ExpectedRevision = revision, Commands = commands };
        }

        internal ExecuteBatchRequest Request() => Request(InFlight.Id, InFlight.Revision, InFlight.Count);

        internal void RemoveBatch()
        {
            Pending.RemoveRange(0, InFlight.Count);
            InFlight = null;
            Conflict = null;
        }

        private bool CanRebase()
        {
            for (int i = 0; i < InFlight.Count; i++)
            {
                var command = Pending[i];
                if (command.Kind == CommandKind.Win)
                {
                    if (Attempt?.Id != command.AttemptId || Attempt.RulesVersion != command.RulesVersion) return false;
                }
                else if (command.Kind == CommandKind.OfflineWin)
                {
                    // Only unconsumed slots may move to a new revision. Cloud Code then settles
                    // each course against its own terms, even when a sibling course changed.
                    if (Attempt != null || Offline == null || Offline.Id != command.AttemptId ||
                        Offline.ExpiresAt <= Session.ServerUnixTime ||
                        command.OfflineSlot != Offline.NextSlot + i || command.OfflineSlot >= Offline.Capacity)
                        return false;
                }
                else return false;
            }
            return true;
        }

        internal void Acknowledge(BatchResult result)
        {
            if (InFlight == null || result?.BatchId != InFlight.Id || result.Status != CommandStatus.Applied ||
                result.Revision != checked(InFlight.Revision + 1) || result.Results?.Length != InFlight.Count)
                throw new InvalidDataException("The receipt does not match this batch.");
            int rejected = 0;
            for (int i = 0; i < InFlight.Count; i++)
            {
                var receipt = result.Results[i];
                if (receipt?.Id != Pending[i].Id) throw new InvalidDataException("An expected receipt is missing.");
                if (receipt.Status == CommandStatus.Applied) continue;
                if (Pending[i].Kind != CommandKind.OfflineWin || receipt.Status != CommandStatus.Rejected)
                    throw new InvalidDataException("A command has no final result.");
                rejected++;
            }

            // A replay can arrive after a later wallet snapshot. Consume it without reversing newer progress.
            if (result.Revision > Revision)
            {
                ValidateRound(result.Attempt, result.Offline);
                ApplyChanges(result.Revision, result.Changes);
                Attempt = Copy(result.Attempt);
                // Receipts omit unchanged permits. Only a full session can remove one.
                if (result.Offline != null) Offline = Copy(result.Offline);
            }
            RemoveBatch();
            IneligibleWins += rejected;
        }

        internal bool RequiresPurchaseRefresh(PurchaseResult grant) => grant.Revision > Revision &&
            (grant.Status != PurchaseStatus.Granted || grant.Revision != Revision + 1 || grant.Changes is not { Count: > 0 });

        internal void ApplyChanges(long revision, Dictionary<string, int> balances)
        {
            if (revision != checked(Revision + 1) || balances == null)
                throw new InvalidDataException("The wallet requires a fresh snapshot.");
            if (balances.Count > 0)
            {
                Values = new Dictionary<string, int>(Values, StringComparer.Ordinal);
                foreach (var pair in balances) Values[pair.Key] = pair.Value;
            }
            Revision = revision;
        }

        internal void AcceptSession(SessionInfo session, bool allowRebase = true)
        {
            if (session.Progress != null)
            {
                ValidateRound(session.Attempt, session.Offline);
                Values = session.Progress;
                Revision = session.RevisionAtOpen;
                Attempt = session.Attempt;
                Offline = session.Offline;
            }
            var receipt = session.ConfirmedBatch;
            // Consume the transport fields. The checkpoint stores each value exactly once.
            session.Progress = null;
            session.Attempt = null;
            session.Offline = null;
            session.ConfirmedBatch = null;
            session.Gift = null;
            if (session.AdReceipts != null)
            {
                // Retire paid and expired tickets in the same checkpoint as the confirmed balance.
                var remaining = new Dictionary<AdPlacement, string>(AdTickets);
                foreach (var ad in session.AdReceipts)
                    if (!remaining.Remove(ad.Key) || ad.Value.Revision > Revision)
                        throw new InvalidDataException("The ad receipt does not match this checkpoint.");
                AdTickets = remaining.Count == 0 ? null : remaining;
                session.AdReceipts = null;
            }
            Session = session;

            if (receipt != null) Acknowledge(receipt.Result);
            else if (session.ClaimRejected)
            {
                session.ClaimRejected = false;
                Conflict = "These offline results could not be confirmed. Review them before continuing.";
            }
            else if (InFlight != null && InFlight.Revision < Revision && Conflict == null)
            {
                // The protected history has no receipt and this revision can no longer commit.
                // Only an unconsumed attempt or permit slot can be retried on the newer revision.
                if (allowRebase && CanRebase()) InFlight = null;
                else Conflict = ChangedElsewhere;
            }
            if (InFlight == null && Pending.Count > 0) PrepareBatch();
        }

        private static bool ValidId(string value) => Guid.TryParseExact(value, "N", out _);

        private static void ValidateRound(AttemptData attempt, OfflinePermit permit)
        {
            if (attempt != null && (!ValidId(attempt.Id) || !EconomyDefinition.ValidId(attempt.CourseId) ||
                attempt.AbilityUses == null || !EconomyResources.Valid(attempt.RulesVersion)))
                throw new InvalidDataException("The attempt is incomplete.");
            if (permit != null && (!ValidId(permit.Id) || string.IsNullOrEmpty(permit.RulesVersion) ||
                permit.EligibleCourses == null || permit.Capacity < 1 || permit.Capacity > EconomyLimits.OfflineClaims ||
                permit.NextSlot < 0 || permit.NextSlot > permit.Capacity))
                throw new InvalidDataException("The offline permit is incomplete.");
        }
    }
}
