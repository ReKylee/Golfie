using System;
using System.IO;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    internal sealed partial class UnitySaveService
    {
        public async Task<CommandResult> SubmitAsync(GameCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.Kind == CommandKind.OfflineWin || !Guid.TryParseExact(command.Id, "N", out _))
                return Result(command.Id, CommandStatus.Rejected, "Invalid command.");
            command = PlayerSave.Copy(command);
            await _gate.WaitAsync();
            try
            {
                if (!IsOnline || HasOfflineAttempt)
                    return Result(command.Id, CommandStatus.Rejected, "This action requires an online session.");
                if (NeedsReview) return Result(command.Id, CommandStatus.Conflict, SyncMessage);
                if (PendingCount != 0) return Result(command.Id, CommandStatus.Pending, "Sync pending results first.");
                var attempt = _data.Attempt;
                if (command.AttemptId != attempt?.Id || command.RulesVersion != (attempt?.RulesVersion ?? Session.Selection))
                    return Result(command.Id, CommandStatus.RulesChanged, "The round or offer changed.");

                ExecuteBatchRequest request = null;
                await CommitAsync(next =>
                {
                    next.Pending.Add(command);
                    request = next.PrepareBatch();
                });
                return await SendQueuedAsync(command.Id, request);
            }
            finally { ReleaseGate(); }
        }

        private async Task<CommandResult> SendQueuedAsync(string id, ExecuteBatchRequest request)
        {
            try
            {
                var response = await FlushCoreAsync(request);
                if (response == null) return Result(id, CommandStatus.Pending);
                foreach (var result in response.Results)
                    if (result.Id == id) return result;
                return Result(id, response.Status, response.Reason);
            }
            catch (Exception error) when (IsServiceFailure(error))
            {
                _connection = Connection.Offline;
                return Result(id, CommandStatus.Pending, "The request was saved for retry.");
            }
        }

        public async Task FlushAsync()
        {
            await _gate.WaitAsync();
            try
            {
                if (!IsOnline || _data.UnavailableOfflineRound) return;
                if (NeedsReview) await CommitAsync(next =>
                {
                    if (next.Conflict != null) next.Conflict = null;
                    else next.IneligibleWins = 0;
                });
                await FlushCoreAsync();
                await RefreshAfterSettlementAsync();
            }
            catch (Exception error) when (IsServiceFailure(error)) { _connection = Connection.Offline; throw; }
            finally { ReleaseGate(); }
        }

        private Task RefreshAfterSettlementAsync()
        {
            // Session opening defers maintenance while claims are outstanding. A shop-only
            // change does not require another read after a successful reconciliation.
            if (!IsOnline || PendingCount != 0 || HasOfflineAttempt || _data.Attempt != null) return Task.CompletedTask;
            long now = EstimatedServerUnixTime;
            return Load(SaveKeys.DailyRewardLastDay) < now / 86400 || _data.Offline == null ||
                _data.Offline.ExpiresAt <= now || !EconomyResources.SamePermit(Session.Definition, Session.Deadlines, _data.Offline)
                ? RefreshCoreAsync() : Task.CompletedTask;
        }

        // A fresh request ID is permitted only after a definitive revision conflict on an unconsumed claim.
        private async Task<BatchResult> FlushCoreAsync(ExecuteBatchRequest prepared = null)
        {
            BatchResult last = null;
            bool rebased = false;
            while (PendingCount > 0 && !NeedsReview && IsOnline)
            {
                if (_data.InFlight == null)
                    await CommitAsync(next => prepared = next.PrepareBatch());
                var request = prepared ?? _data.Request();
                // A reconnect already needs today's assignment and checkpoint. Let the session
                // settle the permit against that same read, including any outstanding gift.
                if (request.Commands[0].Kind == CommandKind.OfflineWin)
                {
                    last = await RefreshCoreAsync(allowRebase: !rebased, claims: request);
                    prepared = null;
                    if (last == null)
                    {
                        if (_data.InFlight?.Id == request.BatchId || NeedsReview) return null;
                        rebased = true;
                    }
                    continue;
                }
                if (_installation.RequiresIntegrity)
                {
                    try { request.IntegrityToken = await _integrity.RequestAsync(_data.InFlight.Fingerprint); }
                    catch
                    {
                        // An earlier send may already have committed. Only a new, unsent action is reversible.
                        if (prepared != null && request.Commands[0].Kind != CommandKind.Win) await CommitAsync(next => next.RemoveBatch());
                        throw;
                    }
                }
                CheckIdentity();
                var response = await Cloud.ExecuteBatch(request);
                CheckIdentity();
                if (response?.BatchId != request.BatchId || response.Results == null ||
                    response.Status is not (CommandStatus.Applied or CommandStatus.Rejected or
                        CommandStatus.RulesChanged or CommandStatus.Conflict))
                    throw new InvalidDataException("Cloud Code returned an unrelated batch.");
                prepared = null;

                if (response.Status == CommandStatus.Conflict)
                {
                    last = await RefreshCoreAsync(allowRebase: !rebased);
                    if (last != null) continue;
                    if (_data.InFlight.Id != request.BatchId)
                    {
                        rebased = true;
                        continue;
                    }
                    if (!NeedsReview) await CommitAsync(next => next.Conflict = PlayerSave.ChangedElsewhere);
                    return response;
                }

                if (response.Status != CommandStatus.Applied)
                {
                    await CommitAsync(next =>
                    {
                        if (request.Commands[0].Kind == CommandKind.Win)
                            next.Conflict = response.Status == CommandStatus.RulesChanged
                                ? "The reward rules changed. Review this result."
                                : "This result could not be confirmed. Review it before continuing.";
                        else next.RemoveBatch();
                    });
                    // An expired quote is a definitive refusal. Refresh the view, never retry the spend.
                    if (response.Status == CommandStatus.RulesChanged)
                    {
                        try { await RefreshCoreAsync(); }
                        catch (Exception error) when (IsServiceFailure(error)) { _connection = Connection.Offline; }
                    }
                    return response;
                }

                await CommitAsync(next =>
                {
                    next.Acknowledge(response);
                    if (next.Pending.Count > 0) prepared = next.PrepareBatch();
                });
                ProgressChanged?.Invoke();
                CommandsApplied?.Invoke(request.Commands, response);
                last = response;
            }
            return last;
        }

        private static CommandResult Result(string id, CommandStatus status, string reason = null) =>
            new() { Id = id, Status = status, Reason = reason };
    }
}
