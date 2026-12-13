using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud
{
    /// <summary>
    /// Player scope serializes initialization and mutations. All durable player values belong to Cloud Save.
    /// </summary>
    [StateScope(Scope.Player)]
    public sealed partial class PlayerEconomy
    {
        private readonly IGameApiClient _api;
        private readonly RulesResolver _rules;
        private readonly GooglePlayServices _google;

        public PlayerEconomy(IGameApiClient api, RulesResolver rules, GooglePlayServices google)
        {
            _api = api;
            _rules = rules;
            _google = google;
        }

        [CloudCodeFunction("OpenSession", Access.Player)]
        public async Task<SessionInfo> OpenSession([CloudCodeService] IExecutionContext context, SessionRequest request)
        {
            var (player, profile) = Player(context);
            if (request?.InstalledKeys == null || request.InstalledKeys.Length > 2048 || request.KnownRevision < -1)
                throw new ArgumentException("Invalid session request.");

            var claims = request.OfflineClaims;
            if (claims != null && (request.ReceiptId != null || EconomyBatch.Classify(claims) != CommandAuthority.OfflinePermit) ||
                request.ReceiptId != null && !Guid.TryParseExact(request.ReceiptId, "N", out _))
                throw new ArgumentException("Invalid pending request.");

            string pendingBatchId = claims?.BatchId ?? request.ReceiptId;
            string hash = claims == null ? null : RequestFingerprint.Batch(profile, claims);
            bool proof = RequestFingerprint.RequiresIntegrity(context.EnvironmentId);
            if (!await VerifyRequestAsync(proof, request.IntegrityToken, async () =>
                await (await _google.GetAsync(context)).VerifyIntegrityAsync(
                    RequestFingerprint.Session(profile, request.KnownRevision, hash ?? pendingBatchId,
                        request.HasMorePending), request.IntegrityToken)))
                throw new UnauthorizedAccessException("Google Play integrity verification failed.");

            var keys = new List<string>
            {
                SaveKeys.Attempt.Name, SaveKeys.Offline.Name, SaveKeys.Progress.Name,
                SaveKeys.Experience.Name, SaveKeys.TotalStars.Name, SaveKeys.Stickers.Name
            };
            if (pendingBatchId != null) keys.Add(SaveKeys.Batches.Name);
            bool resolveAds = request.AdTickets is { Count: > 0 };
            if (resolveAds)
            {
                foreach (var ticket in request.AdTickets)
                    if (!AdProgress.PaysCurrency(ticket.Key) || !Guid.TryParseExact(ticket.Value, "N", out _))
                        throw new ArgumentException("Invalid ad ticket.");
                keys.Add(AdvertisementLedger.Key.Name);
            }
            var data = await PlayerData.ReadAsync(_api, context, player, keys);
            var attempt = data.LoadRecord(SaveKeys.Attempt);
            var (session, rules) = await _rules.SessionAsync(context, request.InstalledKeys, attempt?.RulesVersion);
            session.ServerUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            session.AccountId = RequestFingerprint.AccountId(profile);
            session.ProfileKey = profile;
            session.RequiresIntegrity = proof;

            bool created = data.RevisionLock == null;
            if (created)
            {
                data.SetRecord(SaveKeys.AccountId, session.AccountId);
                data.SetRecord(AdvertisementLedger.Key, AdvertisementLedger.Initialize(session.ServerUnixTime));
            }
            long revision = data.LoadRecord(SaveKeys.Revision);
            if (resolveAds)
                session.AdReceipts = data.LoadRecord(AdvertisementLedger.Key).Resolve(request.AdTickets, session.ServerUnixTime);
            if (pendingBatchId != null)
            {
                session.ConfirmedBatch = data.FindBatch(pendingBatchId);
                if (session.ConfirmedBatch != null && claims != null && session.ConfirmedBatch.Hash != hash)
                    throw new ArgumentException("The batch identifier is already in use.");

                // Only the original protected revision may consume these slots. A stale client receives
                // the current checkpoint and can rebase claims whose slots are still unconsumed.
                if (!created && session.ConfirmedBatch == null && claims?.ExpectedRevision == revision)
                {
                    var permit = data.LoadRecord(SaveKeys.Offline);
                    var result = EconomyBatch.Apply(data, rules, claims, hash, session.ServerUnixTime,
                        permit?.AssignmentId, permit?.ConfigAssignmentHash, session.Deadlines);
                    if (result.Status == CommandStatus.Applied)
                        session.ConfirmedBatch = data.LoadRecord(SaveKeys.Batches)[^1];
                    else if (result.Reason == "offline_claim_invalid")
                        session.ClaimRejected = true;
                    else
                        throw new InvalidOperationException("Offline rewards could not be committed.");
                }
            }
            if (attempt == null && !request.HasMorePending && (pendingBatchId == null || session.ConfirmedBatch != null))
                SessionRewards.Open(data, rules.Definition, session);

            if (data.Changes.Count > 0)
            {
                if (!data.Changes.ContainsKey(SaveKeys.Revision.Name))
                    data.SetRecord(SaveKeys.Revision, created ? revision : checked(revision + 1));
                revision = data.LoadRecord(SaveKeys.Revision);
                if (!await data.CommitAsync(_api, context, player))
                    throw new InvalidOperationException("Concurrent account change. Reopen the session.");
            }

            session.RevisionAtOpen = revision;
            if (created || revision != request.KnownRevision)
            {
                // After the final commit the session takes ownership of the decoded map.
                session.Progress = data.Progress;
                session.Progress[SaveKeys.Experience.Name] = data.LoadRecord(SaveKeys.Experience);
                session.Progress[SaveKeys.TotalStars.Name] = data.LoadRecord(SaveKeys.TotalStars);
                session.Progress[SaveKeys.Stickers.Name] = data.LoadRecord(SaveKeys.Stickers);
                session.Attempt = attempt;
                session.Offline = data.LoadRecord(SaveKeys.Offline);
            }
            return session;
        }

        [CloudCodeFunction("ExecuteBatch", Access.Player)]
        public async Task<BatchResult> ExecuteBatch([CloudCodeService] IExecutionContext context, ExecuteBatchRequest request)
        {
            var (player, profile) = Player(context);
            var authority = EconomyBatch.Classify(request);
            if (authority is CommandAuthority.Invalid or CommandAuthority.OfflinePermit)
                return Failure("request_invalid");
            var command = request.Commands[0];
            var data = await PlayerData.ReadAsync(_api, context, player, EconomyBatch.Keys(command));
            if (data.RevisionLock == null) return Failure("open_session_required");
            string hash = RequestFingerprint.Batch(profile, request);
            var recorded = data.FindBatch(request.BatchId);
            if (recorded != null) return recorded.Hash == hash ? recorded.Result : Failure("request_id_reused");
            if (request.ExpectedRevision != data.LoadRecord(SaveKeys.Revision))
                return Failure("revision_changed", CommandStatus.Conflict);
            if (!await VerifyRequestAsync(RequestFingerprint.RequiresIntegrity(context.EnvironmentId), request.IntegrityToken,
                async () => await (await _google.GetAsync(context)).VerifyIntegrityAsync(hash, request.IntegrityToken)))
                return Failure("integrity_rejected");

            EconomyRules rules;
            string assignment, assignmentHash;
            long now;
            if (authority == CommandAuthority.Attempt)
            {
                var attempt = data.LoadRecord(SaveKeys.Attempt);
                if (attempt == null || command.AttemptId != attempt.Id || command.CourseId != attempt.CourseId)
                    return Failure("attempt_changed");
                // An owner can close the round even if the accepted content has since been retired.
                if (command.RulesVersion != attempt.RulesVersion)
                    return Failure("rules_changed", CommandStatus.RulesChanged);
                rules = command.Kind == CommandKind.Abandon ? null : await _rules.VersionAsync(context, attempt.RulesVersion);
                now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                assignment = attempt.AssignmentId;
                assignmentHash = attempt.ConfigAssignmentHash;
            }
            else
            {
                var active = await _rules.ActiveAsync(context);
                rules = active.Rules;
                now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (!EconomyBatch.ActiveTermsMatch(authority, command, rules.Definition, active.Deadlines, now))
                    return Failure("rules_changed", CommandStatus.RulesChanged);
                assignment = active.Assignment.AssignmentId;
                assignmentHash = active.Assignment.ConfigAssignmentHash;
            }
            var result = EconomyBatch.Apply(data, rules, request, hash, now, assignment, assignmentHash);
            if (result.Status != CommandStatus.Applied) return result;
            return await data.CommitAsync(_api, context, player) ? result : Failure("revision_changed", CommandStatus.Conflict);

            BatchResult Failure(string reason, CommandStatus status = CommandStatus.Rejected) =>
                new() { BatchId = request?.BatchId, Status = status, Reason = reason };
        }

        internal static Task<bool> VerifyRequestAsync(bool requiresIntegrity, string token, Func<Task<bool>> verify) =>
            !requiresIntegrity ? Task.FromResult(true) :
            token is not { Length: > 0 and <= 65536 } ? Task.FromResult(false) : verify();

        internal static (string Id, string Profile) Player(IExecutionContext context)
        {
            string player = context.PlayerId;
            if (string.IsNullOrWhiteSpace(player) || player != context.ScopeId || string.IsNullOrWhiteSpace(context.AccessToken))
                throw new UnauthorizedAccessException("The authenticated player scope is required.");
            return (player, context.ProjectId + "/" + context.EnvironmentId + "/" + player);
        }
    }
}
