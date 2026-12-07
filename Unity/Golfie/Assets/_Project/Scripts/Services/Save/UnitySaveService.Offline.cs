using System;
using Golfie.Contracts;

namespace Golfie.Save
{
    public sealed partial class UnitySaveService
    {
        private bool HasPendingWin => _data.Pending.Count > 0 &&
            _data.Pending[0].Kind == CommandKind.Win &&
            _data.Pending[0].AttemptId == _data.Attempt?.Id;

        public CommandResult BeginOffline(string courseId)
        {
            string id = Guid.NewGuid().ToString("N");
            if (!EconomyIndex.ValidId(courseId))
                return Result(id, CommandStatus.Rejected, "Choose a valid course.");
            if (_disposed || _suspended || IsSyncing || NeedsReview || HasOfflineAttempt ||
                _data.Attempt != null && !HasPendingWin)
                return Result(id, CommandStatus.Rejected, "Finish the active round first.");
            // Submit only queues Begin into an empty queue, so an unresolved Begin is always first.
            if (_data.Pending.Count > 0 && _data.Pending[0].Kind == CommandKind.Begin)
                return Result(id, CommandStatus.Rejected,
                    "Reconnect to confirm the online round before starting an offline round.");
            var permit = _data.Offline;
            if (permit == null || permit.ExpiresAt <= EstimatedServerUnixTime ||
                _nextOfflineSlot >= permit.Capacity)
                return Result(id, CommandStatus.Rejected, "Connect to enable more offline rounds.");

            var next = _data.Clone();
            next.LocalPermitId = permit.Id;
            next.LocalSlot = _nextOfflineSlot;
            next.LocalAttempt = new AttemptData
            {
                Id = id, CourseId = courseId, RulesVersion = permit.RulesVersion,
                StartedAt = EstimatedServerUnixTime,
                AssignmentId = permit.AssignmentId, ConfigAssignmentHash = permit.ConfigAssignmentHash
            };
            Commit(next);
            ProgressChanged?.Invoke();
            StatusChanged?.Invoke();
            return Result(id, CommandStatus.Applied);
        }

        public CommandResult CompleteOffline(GameCommand command)
        {
            if (command == null || !Guid.TryParseExact(command.Id, "N", out _))
                throw new ArgumentException("A command needs a stable request ID.", nameof(command));
            if (_disposed || _suspended || IsSyncing || NeedsReview || _data.LocalAttempt == null ||
                _data.LocalAttempt.CourseId != command.CourseId ||
                _data.LocalAttempt.Id != command.AttemptId || string.IsNullOrEmpty(_data.LocalPermitId))
                return Result(command.Id, CommandStatus.Rejected, "This offline round is not active.");
            int slot = _data.LocalSlot;
            if (_data.Pending.Count >= 32 || slot >= EconomyLimits.OfflineClaims)
                return Result(command.Id, CommandStatus.Rejected, "Sync pending results before continuing.");
            var pending = PlayerSave.Copy(command);
            pending.Kind = CommandKind.OfflineWin;
            pending.AttemptId = _data.LocalPermitId;
            pending.OfflineSlot = slot;
            pending.RulesVersion = _data.LocalAttempt.RulesVersion;
            var next = _data.Clone();
            next.Pending.Add(pending);
            next.LocalAttempt = null;
            next.LocalPermitId = null;
            next.LocalSlot = 0;
            Commit(next);
            ProgressChanged?.Invoke();
            StatusChanged?.Invoke();
            return Result(command.Id, CommandStatus.Pending, "Saved offline. Rewards are confirmed after syncing.");
        }

        private static int NextOfflineSlot(PlayerSave data)
        {
            int slot = data.Offline?.NextSlot ?? 0;
            foreach (var command in data.Pending)
                if (command.Kind == CommandKind.OfflineWin && command.AttemptId == data.Offline?.Id)
                    slot = Math.Max(slot, command.OfflineSlot + 1);
            return slot;
        }

        public CommandResult AbandonOffline()
        {
            string id = Guid.NewGuid().ToString("N");
            if (_disposed || _suspended || IsSyncing)
                return Result(id, CommandStatus.Rejected, "Wait for account synchronization before abandoning this round.");
            if (_data.LocalAttempt == null)
                return Result(id, CommandStatus.Rejected, "There is no active offline round.");
            var next = _data.Clone();
            next.LocalAttempt = null;
            next.LocalPermitId = null;
            next.LocalSlot = 0;
            Commit(next);
            ProgressChanged?.Invoke();
            StatusChanged?.Invoke();
            return Result(id, CommandStatus.Applied);
        }

        public void DiscardPending()
        {
            if (_disposed || _suspended || IsSyncing || !NeedsReview) return;
            // Available only after a definitive server rejection; uncertain requests remain durable.
            var next = _data.Clone();
            next.Pending.Clear();
            next.InFlight = null;
            next.Conflict = null;
            next.LocalAttempt = null;
            next.LocalPermitId = null;
            next.LocalSlot = 0;
            Commit(next);
            ProgressChanged?.Invoke();
            StatusChanged?.Invoke();
        }
    }
}
