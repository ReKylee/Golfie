using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    internal enum CommandAuthority { Invalid, OfflinePermit, Attempt, Course, Shop, Club }

    /// <summary>
    /// One online action, or the ordered results from one protected offline permit.
    /// </summary>
    internal static class EconomyBatch
    {
        internal static CommandAuthority Classify(ExecuteBatchRequest request)
        {
            if (request == null || !Guid.TryParseExact(request.BatchId, "N", out _) || request.ExpectedRevision < 0 ||
                request.Commands is not { Length: > 0 and <= EconomyLimits.BatchCommands }) return CommandAuthority.Invalid;

            var first = request.Commands[0];
            if (first == null || !EconomyResources.Valid(first.RulesVersion)) return CommandAuthority.Invalid;
            if (first.Kind == CommandKind.OfflineWin)
            {
                if (!Guid.TryParseExact(first.AttemptId, "N", out _)) return CommandAuthority.Invalid;
                var ids = request.Commands.Length > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
                foreach (var claim in request.Commands)
                    if (claim?.Kind != CommandKind.OfflineWin || claim.AttemptId != first.AttemptId ||
                        claim.RulesVersion != first.RulesVersion || !Guid.TryParseExact(claim.Id, "N", out _) ||
                        !EconomyDefinition.ValidId(claim.CourseId) || ids != null && !ids.Add(claim.Id))
                        return CommandAuthority.Invalid;
                return CommandAuthority.OfflinePermit;
            }

            if (request.Commands.Length != 1 || !Guid.TryParseExact(first.Id, "N", out _))
                return CommandAuthority.Invalid;
            return first.Kind switch
            {
                CommandKind.Buy when EconomyDefinition.ValidId(first.CatalogListingId) &&
                    EconomyDefinition.ValidSku(first.USku) => CommandAuthority.Shop,
                CommandKind.Upgrade => CommandAuthority.Club,
                CommandKind.Begin when EconomyDefinition.ValidId(first.CourseId) => CommandAuthority.Course,
                CommandKind.Win or CommandKind.Abandon or CommandKind.Continue or CommandKind.UseAbility
                    when EconomyDefinition.ValidId(first.CourseId) && Guid.TryParseExact(first.AttemptId, "N", out _) &&
                         (first.Kind != CommandKind.UseAbility || EconomyDefinition.ValidId(first.AbilityId)) =>
                    CommandAuthority.Attempt,
                _ => CommandAuthority.Invalid
            };
        }

        internal static bool ActiveTermsMatch(CommandAuthority authority, GameCommand command, EconomyDefinition rules,
            IReadOnlyDictionary<string, long> deadlines, long now)
        {
            long deadline = authority switch
            {
                CommandAuthority.Course when command.CourseId != null => deadlines?.Count > 0
                    ? EconomyResources.RewardDeadline(deadlines, rules.Courses.GetValueOrDefault(command.CourseId)) : 0,
                CommandAuthority.Shop => EconomyResources.OfferDeadline(rules, deadlines, command.CatalogListingId),
                CommandAuthority.Club => deadlines.GetValueOrDefault("club"),
                _ => -1
            };
            return (deadline == 0 || deadline > now) && EconomyResources.SameTerms(rules, command);
        }

        internal static IEnumerable<string> Keys(GameCommand command)
        {
            yield return SaveKeys.Batches.Name;
            yield return SaveKeys.Attempt.Name;
            if (command.Kind != CommandKind.Abandon) yield return SaveKeys.Progress.Name;
            if (command.Kind != CommandKind.Win) yield break;
            yield return SaveKeys.Offline.Name;
            yield return AdvertisementLedger.Key.Name;
            yield return SaveKeys.Experience.Name;
            yield return SaveKeys.TotalStars.Name;
            if (command.StickerBits != 0) yield return SaveKeys.Stickers.Name;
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
                    data.SetRecord<AttemptData>(SaveKeys.Attempt, null);
                    results[0] = new CommandResult { Id = first.Id };
                }
                else if (first.Kind == CommandKind.OfflineWin)
                {
                    var permit = data.LoadRecord(SaveKeys.Offline);
                    if (permit == null || permit.Id != first.AttemptId || permit.ExpiresAt <= now ||
                        data.LoadRecord(SaveKeys.Attempt) != null || request.Commands.Length > permit.Capacity - permit.NextSlot)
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
                    data.SetRecord(SaveKeys.Offline, permit);
                }
                else
                {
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
                    response.Attempt = data.LoadRecord(SaveKeys.Attempt);
                    if (data.Changes.ContainsKey(SaveKeys.Offline.Name)) response.Offline = data.LoadRecord(SaveKeys.Offline);
                }
                data.SetRecord(SaveKeys.Revision, response.Revision);
                var batches = data.LoadRecord(SaveKeys.Batches);
                int retained = Math.Min(batches.Length, EconomyLimits.RecentBatches - 1);
                var history = new ProcessedBatch[retained + 1];
                Array.Copy(batches, batches.Length - retained, history, 0, retained);
                history[retained] = new ProcessedBatch { Id = request.BatchId, Hash = hash, Result = response };
                data.SetRecord(SaveKeys.Batches, history);
                return response;
            }
            catch (OverflowException) { return Fail("amount_overflow"); }

            BatchResult Fail(string reason) => new()
            {
                BatchId = request.BatchId, Status = CommandStatus.Rejected, Reason = reason, Revision = request.ExpectedRevision
            };
        }

        private static CommandResult Reconcile(PlayerData data, EconomyDefinition rules, GameCommand claim,
            OfflinePermit permit, long now, IReadOnlyDictionary<string, long> currentDeadlines)
        {
            if (claim.CourseId == null || permit.EligibleCourses == null || Array.IndexOf(permit.EligibleCourses, claim.CourseId) < 0)
                return claim.Reject("course_unavailable");
            var location = rules.Courses.GetValueOrDefault(claim.CourseId);
            if (!EconomyResources.PermitRewardsActive(rules, location, permit, currentDeadlines, now) ||
                claim.RulesVersion != permit.RulesVersion && !EconomyResources.SameRewards(rules, claim.RulesVersion, location))
                return claim.Reject("rules_changed");
            return location.Catalog == null ? claim.Reject("course_unavailable") :
                RoundRules.Finish(data, rules, claim, now, false, location.Course);
        }

        private static CommandResult ApplyOnline(PlayerData data, EconomyRules rules, GameCommand command, long now,
            string assignmentId, string assignmentHash)
        {
            var definition = rules.Definition;
            var attempt = data.LoadRecord(SaveKeys.Attempt);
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
                CommandKind.Win => command.CourseId != null && definition.Courses.TryGetValue(command.CourseId, out var location)
                    ? RoundRules.Finish(data, definition, command, now, attempt.Continues > 0, location.Course)
                    : command.Reject("course_unavailable"),
                _ => command.Reject("command_invalid")
            };
        }
    }
}
