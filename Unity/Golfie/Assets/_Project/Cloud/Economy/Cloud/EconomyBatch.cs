using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// One online action, or the ordered results from one protected offline permit.
    /// </summary>
    internal static class EconomyBatch
    {
        internal static bool Valid(ExecuteBatchRequest request)
        {
            if (request == null || !Guid.TryParseExact(request.BatchId, "N", out _) || request.ExpectedRevision < 0 ||
                request.Commands is not { Length: > 0 and <= EconomyLimits.BatchCommands }) return false;

            var first = request.Commands[0];
            if (first == null || !EconomyResources.Valid(first.RulesVersion)) return false;
            var ids = request.Commands.Length > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
            foreach (var command in request.Commands)
            {
                if (command == null || !Guid.TryParseExact(command.Id, "N", out _) ||
                    ids != null && (command.Kind != CommandKind.OfflineWin || command.AttemptId != first.AttemptId ||
                                    command.RulesVersion != first.RulesVersion || !ids.Add(command.Id))) return false;
                switch (command.Kind)
                {
                    case CommandKind.Buy:
                        if (!EconomyDefinition.ValidId(command.CatalogListingId) ||
                            !EconomyDefinition.ValidSku(command.USku)) return false;
                        break;
                    case CommandKind.Upgrade:
                        break;
                    case CommandKind.Begin:
                    case CommandKind.Win:
                    case CommandKind.OfflineWin:
                    case CommandKind.Abandon:
                    case CommandKind.Continue:
                    case CommandKind.UseAbility:
                        if (!EconomyDefinition.ValidId(command.CourseId) ||
                            command.Kind != CommandKind.Begin && !Guid.TryParseExact(command.AttemptId, "N", out _) ||
                            command.Kind == CommandKind.UseAbility && !EconomyDefinition.ValidId(command.AbilityId))
                            return false;
                        break;
                    default:
                        return false;
                }
            }
            return true;
        }

        internal static IEnumerable<string> Keys(GameCommand command)
        {
            yield return SaveKeys.Batches.Name;
            yield return SaveKeys.Attempt.Name;
            if (command.Kind != CommandKind.Abandon) yield return SaveKeys.Progress.Name;
            if (command.Kind != CommandKind.Win) yield break;
            yield return SaveKeys.Offline.Name;
            yield return AdvertisementLedger.Key.Name;
            foreach (string key in CompetitiveProgress.Keys(command.CourseId)) yield return key;
        }

        internal static CommandResult Reject(this GameCommand command, string reason) =>
            new() { Id = command.Id, Status = CommandStatus.Rejected, Reason = reason };

        internal static BatchResult Apply(PlayerData data, EconomyRules rules, ExecuteBatchRequest request, string hash,
            long now, string assignmentId, string assignmentHash, IReadOnlyDictionary<string, long> currentDeadlines = null)
        {
            var results = new CommandResult[request.Commands.Length];
            var first = request.Commands[0];
            bool unlocked = false;
            try
            {
                if (first.Kind == CommandKind.Abandon)
                {
                    data.Set<AttemptData>(SaveKeys.Attempt, null);
                    results[0] = new CommandResult { Id = first.Id };
                }
                else if (first.Kind == CommandKind.OfflineWin)
                {
                    var permit = data.Load(SaveKeys.Offline);
                    if (permit == null || permit.Id != first.AttemptId || permit.ExpiresAt <= now ||
                        data.Load(SaveKeys.Attempt) != null || request.Commands.Length > permit.Capacity - permit.NextSlot)
                        return Fail("offline_claim_invalid");
                    // Check the entire prefix before staging any grant in the session transaction.
                    for (int i = 0; i < request.Commands.Length; i++)
                        if (request.Commands[i].OfflineSlot != permit.NextSlot + i)
                            return Fail("offline_claim_invalid");
                    for (int i = 0; i < request.Commands.Length; i++)
                    {
                        results[i] = Reconcile(data, rules.Definition, request.Commands[i], permit, now, currentDeadlines);
                        unlocked |= results[i].FirstClear;
                    }
                    permit.NextSlot += request.Commands.Length;
                    data.Set(SaveKeys.Offline, permit);
                }
                else
                {
                    if (first.Kind is CommandKind.Begin or CommandKind.Buy or CommandKind.Upgrade &&
                        !EconomyResources.SameTerms(rules.Definition, first))
                        return Fail("rules_changed", CommandStatus.RulesChanged);
                    var result = ApplyOnline(data, rules, first, now, assignmentId, assignmentHash);
                    if (result.Status != CommandStatus.Applied) return Fail(result.Reason);
                    AdvertisementLedger.Record(data, first.Kind, result, now);
                    results[0] = result;
                    unlocked = result.FirstClear;
                }

                // Pending wins cannot unlock a later command in the same batch.
                if (unlocked) SessionRewards.UpdateUnlocks(data, rules.Definition);
                var response = new BatchResult
                {
                    BatchId = request.BatchId, Status = CommandStatus.Applied, Revision = checked(request.ExpectedRevision + 1),
                    AssignmentId = assignmentId, ConfigAssignmentHash = assignmentHash,
                    Results = results
                };
                // OpenSession already carries the complete post-settlement wallet and permit.
                if (first.Kind != CommandKind.OfflineWin)
                {
                    response.Changes = data.IntegerChanges();
                    response.Attempt = data.Load(SaveKeys.Attempt);
                    if (data.Changes.ContainsKey(SaveKeys.Offline.Name)) response.Offline = data.Load(SaveKeys.Offline);
                }
                data.Set(SaveKeys.Revision, response.Revision);
                var batches = data.Load(SaveKeys.Batches);
                int retained = Math.Min(batches.Length, EconomyLimits.RecentBatches - 1);
                var history = new ProcessedBatch[retained + 1];
                Array.Copy(batches, batches.Length - retained, history, 0, retained);
                history[retained] = new ProcessedBatch { Id = request.BatchId, Hash = hash, Result = response };
                data.Set(SaveKeys.Batches, history);
                return response;
            }
            catch (OverflowException) { return Fail("amount_overflow"); }

            BatchResult Fail(string reason, CommandStatus status = CommandStatus.Rejected) =>
                new() { BatchId = request.BatchId, Status = status, Reason = reason, Revision = request.ExpectedRevision };
        }

        private static CommandResult Reconcile(PlayerData data, EconomyDefinition rules, GameCommand claim,
            OfflinePermit permit, long now, IReadOnlyDictionary<string, long> currentDeadlines)
        {
            if (Array.IndexOf(permit.EligibleCourses, claim.CourseId) < 0) return claim.Reject("course_unavailable");
            long issued = EconomyResources.RewardDeadline(rules, permit.Deadlines, claim.CourseId);
            long current = EconomyResources.RewardDeadline(rules, currentDeadlines, claim.CourseId);
            if (issued > 0 && issued <= now || current > 0 && current <= now ||
                !EconomyResources.SameRewards(rules, permit.RulesVersion, claim.CourseId) ||
                claim.RulesVersion != permit.RulesVersion && !EconomyResources.SameRewards(rules, claim.RulesVersion, claim.CourseId))
                return claim.Reject("rules_changed");
            return RoundRules.Finish(data, rules, claim, now, false);
        }

        private static CommandResult ApplyOnline(PlayerData data, EconomyRules rules, GameCommand command, long now,
            string assignmentId, string assignmentHash)
        {
            var definition = rules.Definition;
            var attempt = data.Load(SaveKeys.Attempt);
            switch (command.Kind)
            {
                case CommandKind.Begin:
                    return attempt == null ? RoundRules.Begin(data, definition, command, now, assignmentId, assignmentHash) :
                        command.Reject("attempt_active");
                case CommandKind.Buy:
                    return attempt == null ? rules.Buy(data, command, now) : command.Reject("attempt_active");
                case CommandKind.Upgrade:
                    if (attempt != null || command.Tier <= 0 || command.Tier >= definition.Club.Tiers.Length ||
                        command.Tier != data.Load(SaveKeys.ClubTier) + 1) return command.Reject("upgrade_unavailable");
                    int price = definition.Club.Tiers[command.Tier].CoinsPrice;
                    if (price <= 0 || !data.Spend(SaveKeys.Coins, price)) return command.Reject("upgrade_unavailable");
                    data.Set(SaveKeys.ClubTier, command.Tier);
                    return new CommandResult { Id = command.Id, CoinsDelta = -price };
            }

            if (now - attempt.StartedAt >= EconomyLimits.OfflineLifetimeSeconds)
                return command.Reject("attempt_expired");
            return command.Kind switch
            {
                CommandKind.Continue => RoundRules.Continue(data, definition.Continue, command, attempt),
                CommandKind.UseAbility => RoundRules.UseAbility(data, definition, command, attempt, now),
                CommandKind.Win => RoundRules.Finish(data, definition, command, now, attempt.Continues > 0),
                _ => command.Reject("command_invalid")
            };
        }
    }
}
