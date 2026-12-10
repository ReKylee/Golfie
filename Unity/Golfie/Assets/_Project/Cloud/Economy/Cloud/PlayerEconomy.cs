using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;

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
        public async Task<SessionInfo> OpenSession([CloudCodeService] IExecutionContext context)
        {
            string player = Player(context);
            var data = await PlayerData.ReadAsync(_api, context, player,
                new[] { SaveKeys.Attempt.Name, SaveKeys.Offline.Name, SaveKeys.Coins.Name, SaveKeys.Diamonds.Name, SaveKeys.AccountId.Name });
            if (data.RevisionLock == null)
            {
                if (data.Load(SaveKeys.Coins) != 0 || data.Load(SaveKeys.Diamonds) != 0 ||
                    data.Load(SaveKeys.Attempt) != null || data.Load(SaveKeys.Offline) != null)
                    throw new InvalidDataException("Protected progress exists without its revision.");
                // Only this serialized player scope creates the revision. No stale initializer can overwrite gameplay.
                await _api.CloudSaveData.SetProtectedItemBatchAsync(context, context.ServiceToken, context.ProjectId,
                    player, new SetItemBatchBody(new List<SetItemBody> { new(SaveKeys.Revision.Name, 0L),
                        new(SaveKeys.AccountId.Name, RequestFingerprint.AccountId(Profile(context))) }));
            }
            var active = await _rules.ActiveAsync(context);
            var retained = new List<EconomyDefinition>();
            foreach (int version in new[] { data.Load(SaveKeys.Attempt)?.RulesVersion ?? 0,
                data.Load(SaveKeys.Offline)?.RulesVersion ?? 0 }.Where(version => version > 0 && version != active.Rules.Definition.Version).Distinct())
                retained.Add((await _rules.VersionAsync(context, version)).Definition);
            string profile = Profile(context);
            return new SessionInfo
            {
                Definition = active.Rules.Definition, RetainedDefinitions = retained.ToArray(),
                ConfigAssignmentHash = active.Assignment.ConfigAssignmentHash, AssignmentId = active.Assignment.AssignmentId,
                ServerUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                AccountId = RequestFingerprint.AccountId(profile), ProfileKey = profile, RequiresIntegrity = active.RequiresIntegrity
            };
        }

        [CloudCodeFunction("ExecuteBatch", Access.Player)]
        public async Task<BatchResult> ExecuteBatch([CloudCodeService] IExecutionContext context, ExecuteBatchRequest request)
        {
            string player = Player(context);
            if (!EconomyRules.Valid(request)) return Failure("request_invalid");
            var header = await PlayerData.ReadAsync(_api, context, player,
                new[] { SaveKeys.Attempt.Name, SaveKeys.Offline.Name, SaveKeys.Batches.Name });
            if (header.RevisionLock == null) return Failure("open_session_required");
            string hash = RequestFingerprint.Batch(Profile(context), request);
            var recorded = header.FindBatch(request.BatchId);
            if (recorded != null) return recorded.Hash == hash ? recorded.Result : Failure("request_id_reused");
            if (request.ExpectedRevision != header.Load(SaveKeys.Revision))
                return new BatchResult { BatchId = request.BatchId, Status = CommandStatus.Conflict,
                    Reason = "revision_changed", Revision = header.Load(SaveKeys.Revision) };

            var attempt = header.Load(SaveKeys.Attempt);
            var offline = header.Load(SaveKeys.Offline);
            EconomyRules rules;
            string assignment, assignmentHash;
            bool requiresIntegrity;
            bool offlineBatch = request.Commands.All(command => command.Kind == CommandKind.OfflineWin);
            bool continuing = attempt != null && request.Commands.All(command =>
                command.Kind is CommandKind.Win or CommandKind.UseAbility or CommandKind.Continue or CommandKind.Abandon);
            if (offlineBatch && offline != null)
            {
                rules = await _rules.VersionAsync(context, offline.RulesVersion);
                assignment = offline.AssignmentId;
                assignmentHash = offline.ConfigAssignmentHash;
                requiresIntegrity = await _rules.RequiresIntegrityAsync(context);
            }
            else if (continuing)
            {
                rules = await _rules.VersionAsync(context, attempt.RulesVersion);
                assignment = attempt.AssignmentId;
                assignmentHash = attempt.ConfigAssignmentHash;
                requiresIntegrity = await _rules.RequiresIntegrityAsync(context);
            }
            else
            {
                var active = await _rules.ActiveAsync(context);
                rules = active.Rules;
                assignment = active.Assignment.AssignmentId;
                assignmentHash = active.Assignment.ConfigAssignmentHash;
                requiresIntegrity = active.RequiresIntegrity;
            }
            var data = await PlayerData.ReadAsync(_api, context, player, rules.Keys(request.Commands));
            var result = rules.Evaluate(data, request, hash, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), assignment, assignmentHash);
            if (result.Status != CommandStatus.Applied || data.Changes.Count == 0) return result;
            if (!await VerifyRequestAsync(requiresIntegrity, request.IntegrityToken,
                async () => await (await _google.GetAsync(context)).VerifyIntegrityAsync(hash, request.IntegrityToken)))
                return Failure("integrity_rejected");
            if (await data.CommitAsync(_api, context, player)) return result;
            return new BatchResult { BatchId = request.BatchId, Status = CommandStatus.Conflict, Reason = "revision_changed" };

            BatchResult Failure(string reason) => new()
            { BatchId = request?.BatchId, Status = CommandStatus.Rejected, Reason = reason };
        }

        internal static Task<bool> VerifyRequestAsync(bool requiresIntegrity, string token, Func<Task<bool>> verify) =>
            !requiresIntegrity ? Task.FromResult(true) :
            token is not { Length: > 0 and <= 65536 } ? Task.FromResult(false) : verify();

        internal static string Player(IExecutionContext context) =>
            !string.IsNullOrWhiteSpace(context.PlayerId) &&
            string.Equals(context.PlayerId, context.ScopeId, StringComparison.Ordinal) &&
            !string.IsNullOrWhiteSpace(context.AccessToken) ? context.PlayerId :
                throw new UnauthorizedAccessException("The authenticated player scope is required.");

        private static string Profile(IExecutionContext context) =>
            context.ProjectId + "/" + context.EnvironmentId + "/" + Player(context);

    }
}
