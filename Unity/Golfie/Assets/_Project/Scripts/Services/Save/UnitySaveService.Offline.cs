using System;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    public sealed partial class UnitySaveService
    {
        private bool HasPendingWin => _data.Pending.Count > 0 &&
            _data.Pending[0].Kind == CommandKind.Win &&
            _data.Pending[0].AttemptId == _data.Attempt?.Id;

        public async Task<CommandResult> BeginOfflineAsync(string courseId)
        {
            string id = Guid.NewGuid().ToString("N");
            if (!EconomyIndex.ValidId(courseId))
                return Result(id, CommandStatus.Rejected, "Choose a valid course.");
            if (!await _gate.WaitAsync(0))
                return Result(id, CommandStatus.Rejected, "Finish the active round first.");
            try
            {
                if (_disposed || _suspended || NeedsReview || HasOfflineAttempt ||
                    _data.Attempt != null && !HasPendingWin)
                    return Result(id, CommandStatus.Rejected, "Finish the active round first.");
                // Submit only queues Begin into an empty queue, so an unresolved Begin is always first.
                if (_data.Pending.Count > 0 && _data.Pending[0].Kind == CommandKind.Begin)
                    return Result(id, CommandStatus.Rejected,
                        "Reconnect to confirm the online round before starting an offline round.");
                var permit = _data.Offline;
                long now = EstimatedServerUnixTime;
                int slot = _nextOfflineSlot;
                if (permit == null || permit.ExpiresAt <= now || slot >= permit.Capacity)
                    return Result(id, CommandStatus.Rejected, "Connect to enable more offline rounds.");

                await CommitAsync(next =>
                {
                    next.LocalPermitId = permit.Id;
                    next.LocalSlot = slot;
                    next.LocalAttempt = new AttemptData
                    {
                        Id = id, CourseId = courseId, RulesVersion = permit.RulesVersion,
                        StartedAt = now,
                        AssignmentId = permit.AssignmentId, ConfigAssignmentHash = permit.ConfigAssignmentHash
                    };
                });
                if (CanPublish) ProgressChanged?.Invoke();
                return Result(id, CommandStatus.Applied);
            }
            finally { ReleaseGate(); }
        }

        public async Task<CommandResult> CompleteOfflineAsync(GameCommand command)
        {
            if (command == null || !Guid.TryParseExact(command.Id, "N", out _))
                throw new ArgumentException("A command needs a stable request ID.", nameof(command));
            command = PlayerSave.Copy(command);
            if (!await _gate.WaitAsync(0))
                return Result(command.Id, CommandStatus.Rejected, "This offline round is not active.");
            try
            {
                if (_disposed || _suspended || NeedsReview || _data.LocalAttempt == null ||
                    _data.LocalAttempt.CourseId != command.CourseId ||
                    _data.LocalAttempt.Id != command.AttemptId || string.IsNullOrEmpty(_data.LocalPermitId))
                    return Result(command.Id, CommandStatus.Rejected, "This offline round is not active.");
                int slot = _data.LocalSlot;
                if (_data.Pending.Count >= 32 || slot >= EconomyLimits.OfflineClaims)
                    return Result(command.Id, CommandStatus.Rejected, "Sync pending results before continuing.");
                string permitId = _data.LocalPermitId;
                int version = _data.LocalAttempt.RulesVersion;
                await CommitAsync(next =>
                {
                    command.Kind = CommandKind.OfflineWin;
                    command.AttemptId = permitId;
                    command.OfflineSlot = slot;
                    command.RulesVersion = version;
                    next.Pending.Add(command);
                    next.LocalAttempt = null;
                    next.LocalPermitId = null;
                    next.LocalSlot = 0;
                });
                if (CanPublish) ProgressChanged?.Invoke();
                return Result(command.Id, CommandStatus.Pending, "Saved offline. Rewards are confirmed after syncing.");
            }
            finally { ReleaseGate(); }
        }

        private static int NextOfflineSlot(PlayerSave data)
        {
            int slot = data.Offline?.NextSlot ?? 0;
            foreach (var command in data.Pending)
                if (command.Kind == CommandKind.OfflineWin && command.AttemptId == data.Offline?.Id)
                    slot = Math.Max(slot, command.OfflineSlot + 1);
            return slot;
        }

        public async Task<CommandResult> AbandonOfflineAsync()
        {
            string id = Guid.NewGuid().ToString("N");
            if (!await _gate.WaitAsync(0))
                return Result(id, CommandStatus.Rejected, "Wait for account synchronization before abandoning this round.");
            try
            {
                if (_disposed || _suspended)
                    return Result(id, CommandStatus.Rejected, "Wait for account synchronization before abandoning this round.");
                if (_data.LocalAttempt == null)
                    return Result(id, CommandStatus.Rejected, "There is no active offline round.");
                await CommitAsync(next =>
                {
                    next.LocalAttempt = null;
                    next.LocalPermitId = null;
                    next.LocalSlot = 0;
                });
                if (CanPublish) ProgressChanged?.Invoke();
                return Result(id, CommandStatus.Applied);
            }
            finally { ReleaseGate(); }
        }

        public async Task DiscardPendingAsync()
        {
            if (!await _gate.WaitAsync(0)) return;
            try
            {
                if (_disposed || _suspended || !NeedsReview) return;
                // Available only after a definitive server rejection; uncertain requests remain durable.
                await CommitAsync(next =>
                {
                    next.Pending.Clear();
                    next.InFlight = null;
                    next.Conflict = null;
                    next.LocalAttempt = null;
                    next.LocalPermitId = null;
                    next.LocalSlot = 0;
                });
                if (CanPublish) ProgressChanged?.Invoke();
            }
            finally { ReleaseGate(); }
        }
    }
}
