using System;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    internal sealed partial class UnitySaveService
    {
        private bool HasPendingWin => PendingCount > 0 && _data.Pending[0].Kind == CommandKind.Win &&
            _data.Pending[0].AttemptId == _data.Attempt?.Id;

        private int NextSlot(OfflinePermit permit)
        {
            if (PendingCount == 0) return permit.NextSlot;
            var last = _data.Pending[PendingCount - 1];
            return last.Kind == CommandKind.OfflineWin && last.AttemptId == permit.Id
                ? Math.Max(last.OfflineSlot + 1, permit.NextSlot) : permit.NextSlot;
        }

        public bool CanBeginOffline(string courseId)
        {
            if (_disposed || _suspended || Session == null || NeedsReview || HasOfflineAttempt ||
                _data.Attempt != null && !HasPendingWin ||
                PendingCount != 0 && _data.Pending[0].Kind == CommandKind.Begin) return false;

            var permit = _data.Offline;
            long now = EstimatedServerUnixTime;
            if (permit == null || permit.ExpiresAt <= now || NextSlot(permit) >= permit.Capacity ||
                Array.IndexOf(permit.EligibleCourses, courseId) < 0 ||
                !EconomyResources.SameRewards(Session.Definition, permit.RulesVersion, courseId)) return false;
            long issued = EconomyResources.RewardDeadline(Session.Definition, permit.Deadlines, courseId);
            long current = EconomyResources.RewardDeadline(Session.Definition, Session.Deadlines, courseId);
            return (issued == 0 || issued > now) && (current == 0 || current > now);
        }

        public async Task<CommandResult> BeginOfflineAsync(string courseId)
        {
            string id = Guid.NewGuid().ToString("N");
            await _gate.WaitAsync();
            try
            {
                if (!CanBeginOffline(courseId))
                    return Result(id, CommandStatus.Rejected, "Connect to enable more rewarded rounds.");
                var permit = _data.Offline;
                int slot = NextSlot(permit);
                long now = EstimatedServerUnixTime;
                await CommitAsync(next =>
                {
                    next.LocalPermitId = permit.Id;
                    next.LocalSlot = slot;
                    next.LocalAttempt = new AttemptData
                    {
                        Id = id, CourseId = courseId, RulesVersion = next.Session.Selection, StartedAt = now,
                        AssignmentId = permit.AssignmentId, ConfigAssignmentHash = permit.ConfigAssignmentHash
                    };
                });
                OfflineRoundChanged?.Invoke(_data.LocalAttempt, CommandKind.Begin);
                ProgressChanged?.Invoke();
                return Result(id, CommandStatus.Applied);
            }
            finally { ReleaseGate(); }
        }

        public async Task<CommandResult> CompleteOfflineAsync(GameCommand command)
        {
            if (command == null || !Guid.TryParseExact(command.Id, "N", out _))
                throw new ArgumentException("A result requires a stable ID.", nameof(command));
            command = PlayerSave.Copy(command);
            await _gate.WaitAsync();
            try
            {
                var attempt = _data.LocalAttempt;
                if (attempt == null || _data.UnavailableOfflineRound || attempt.CourseId != command.CourseId || attempt.Id != command.AttemptId ||
                    _data.Pending.Exists(pending => pending.Id == command.Id))
                    return Result(command.Id, CommandStatus.Rejected, "This offline round is not active.");
                command.Kind = CommandKind.OfflineWin;
                command.AttemptId = _data.LocalPermitId;
                command.OfflineSlot = _data.LocalSlot;
                command.RulesVersion = attempt.RulesVersion;
                bool send = IsOnline && PendingCount == 0 && !NeedsReview;
                ExecuteBatchRequest request = null;
                await CommitAsync(next =>
                {
                    next.Pending.Add(command);
                    next.EndOfflineRound();
                    if (send) request = next.PrepareBatch();
                });
                ProgressChanged?.Invoke();
                if (send) return await SendQueuedAsync(command.Id, request);
                return Result(command.Id, CommandStatus.Pending, "Saved offline. Rewards are confirmed after syncing.");
            }
            finally { ReleaseGate(); }
        }

        public async Task<CommandResult> AbandonOfflineAsync()
        {
            await _gate.WaitAsync();
            try
            {
                if (!HasOfflineAttempt) return Result(null, CommandStatus.Rejected, "There is no offline round.");
                var attempt = _data.LocalAttempt;
                await EndLocalAttemptAsync(attempt);
                await RefreshAfterSettlementAsync();
                return Result(attempt.Id, CommandStatus.Applied);
            }
            finally { ReleaseGate(); }
        }

        private async Task EndLocalAttemptAsync(AttemptData attempt)
        {
            await CommitAsync(next => next.EndOfflineRound(), prune: true);
            OfflineRoundChanged?.Invoke(attempt, CommandKind.Abandon);
            ProgressChanged?.Invoke();
        }

        public async Task DiscardPendingAsync()
        {
            await _gate.WaitAsync();
            try
            {
                if (_data.UnavailableOfflineRound)
                {
                    await EndLocalAttemptAsync(_data.LocalAttempt);
                    return;
                }
                // Only the definitively rejected prefix is eligible. Newer claims remain queued.
                if (!CanDiscardPending) return;
                await CommitAsync(next => next.RemoveBatch());
                ProgressChanged?.Invoke();
            }
            finally { ReleaseGate(); }
        }
    }
}
