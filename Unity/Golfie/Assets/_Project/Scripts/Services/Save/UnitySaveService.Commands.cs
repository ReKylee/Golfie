using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Unity.Services.CloudCode;

namespace Golfie.Save
{
    public sealed partial class UnitySaveService
    {
        public async Task<CommandResult> SubmitAsync(GameCommand command)
        {
            if (command == null || !Guid.TryParseExact(command.Id, "N", out _))
                throw new ArgumentException("A command needs a stable request ID.", nameof(command));
            command = PlayerSave.Copy(command);
            await _gate.WaitAsync();
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(UnitySaveService));
                if (_suspended) return Result(command.Id, CommandStatus.Rejected, "An account switch is in progress.");
                if (NeedsReview) return Result(command.Id, CommandStatus.Conflict, _data.Conflict);
                if (PendingCount > 0) return Result(command.Id, CommandStatus.Pending, "Sync pending results first.");
                if (!IsOnline && command.Kind != CommandKind.Win)
                    return Result(command.Id, CommandStatus.Rejected, "This action requires a connection.");
                if (command.Kind == CommandKind.Win && _data.Attempt?.Id != command.AttemptId)
                    return Result(command.Id, CommandStatus.Rejected, "This round is not active.");

                await CommitAsync(next => next.Pending.Add(command));
                if (!IsOnline) return Result(command.Id, CommandStatus.Pending);
                var batch = await FlushCoreAsync();
                // Submit starts with an empty queue, so its response contains only this command.
                return batch?.Results is { Length: 1 } results && results[0].Id == command.Id
                    ? results[0]
                    : Result(command.Id, batch?.Status ?? CommandStatus.Pending, batch?.Reason);
            }
            catch (Exception error) when (IsServiceFailure(error))
            {
                _online = false;
                return Result(command.Id, CommandStatus.Pending, "The command is saved for retry.");
            }
            finally { ReleaseGate(); }
        }

        public async Task FlushAsync()
        {
            await _gate.WaitAsync();
            try
            {
                CheckIdentity();
                if (NeedsReview)
                    await CommitAsync(next => next.Conflict = null);
                await FlushCoreAsync();
            }
            catch (Exception error) when (IsServiceFailure(error)) { _online = false; throw; }
            finally { ReleaseGate(); }
        }

        private async Task<BatchResult> FlushCoreAsync()
        {
            if (NeedsReview || PendingCount == 0) return null;
            CheckIdentity();
            if (_data.Session == null) throw new InvalidOperationException("Open a Cloud Code session first.");
            BatchResult last = null;
            int rebases = 0;
            while (PendingCount > 0 && !NeedsReview)
            {
                bool createdHere = _data.InFlight == null;
                if (createdHere)
                {
                    await CommitAsync(next =>
                    {
                        // A retained online round and an offline permit can use different rules versions.
                        var first = next.Pending[0];
                        int count = 1;
                        if (first.Kind == CommandKind.OfflineWin)
                            while (count < next.Pending.Count && count < EconomyLimits.BatchCommands &&
                                next.Pending[count].Kind == CommandKind.OfflineWin &&
                                next.Pending[count].AttemptId == first.AttemptId &&
                                next.Pending[count].RulesVersion == first.RulesVersion) count++;
                        var commands = new GameCommand[count];
                        for (int i = 0; i < count; i++) commands[i] = PlayerSave.Copy(next.Pending[i]);
                        next.InFlight = new ExecuteBatchRequest
                        {
                            BatchId = Guid.NewGuid().ToString("N"),
                            ExpectedRevision = next.Revision,
                            Commands = commands
                        };
                    });
                }
                var pending = _data.InFlight;
                string fingerprint = RequestFingerprint.Batch(_data.Session.ProfileKey, pending);
                var previous = FindBatch(pending.BatchId, fingerprint);
                if (previous != null)
                {
                    last = previous;
                    await AcknowledgeAsync(pending, previous);
                    continue;
                }

                string token;
                try { token = _data.Session.RequiresIntegrity ? await _integrity(fingerprint) : null; }
                catch
                {
                    // Only a new batch is known not to have reached Cloud Code. An earlier send may have committed.
                    if (createdHere && !pending.Commands.Any(IsResultClaim))
                    {
                        await CommitAsync(next =>
                        {
                            next.RemoveAcknowledged(pending);
                            next.InFlight = null;
                        });
                    }
                    throw;
                }
                CheckIdentity();
                var request = new ExecuteBatchRequest
                {
                    BatchId = pending.BatchId, ExpectedRevision = pending.ExpectedRevision,
                    Commands = pending.Commands, IntegrityToken = token
                };
                var response = await CloudCodeService.Instance.CallModuleEndpointAsync<BatchResult>(
                    EconomyLimits.ModuleName, "ExecuteBatch", new Dictionary<string, object> { ["request"] = request });
                CheckIdentity();
                if (response == null || response.BatchId != pending.BatchId || response.Results == null)
                    throw new InvalidDataException("Cloud Code returned an unrelated batch.");
                // Refresh the assignment before accepting another action at a changed price.
                _online = response.Status != CommandStatus.RulesChanged;
                last = response;

                if (response.Status == CommandStatus.Conflict)
                {
                    await RefreshCoreAsync();
                    previous = FindBatch(pending.BatchId, fingerprint);
                    if (previous != null)
                    {
                        await AcknowledgeAsync(pending, previous);
                        last = previous;
                        continue;
                    }
                    // Spending never gets a new request ID after a conflict.
                    if (rebases++ == 0 && _data.CanRebaseResults(pending))
                    {
                        await CommitAsync(next => next.InFlight = null);
                        continue;
                    }
                    await CommitAsync(next =>
                        next.Conflict = "Progress changed on another device. Review the pending change.");
                    break;
                }

                if (response.Status != CommandStatus.Applied)
                {
                    await CommitAsync(next =>
                    {
                        if (pending.Commands.Any(IsResultClaim))
                            next.Conflict = response.Reason ?? "This result could not be accepted. Review it before continuing.";
                        else
                        {
                            next.RemoveAcknowledged(pending);
                            next.InFlight = null;
                        }
                    });
                    break;
                }

                if (response.Revision > _data.Revision + 1)
                    await RefreshCoreAsync();
                await AcknowledgeAsync(pending, response);
            }
            return last;
        }

        private BatchResult FindBatch(string id, string fingerprint)
        {
            if (!_batches.TryGetValue(id, out var batch)) return null;
            if (batch.Hash != fingerprint)
                throw new InvalidDataException("The batch ID was used for different commands.");
            return batch.Result;
        }

        private async Task AcknowledgeAsync(ExecuteBatchRequest request, BatchResult response)
        {
            await CommitAsync(next => next.Acknowledge(request, response));
            if (CanPublish) ProgressChanged?.Invoke();
            if (CanPublish) CommandsApplied?.Invoke(request.Commands, response);
        }

        private static bool IsResultClaim(GameCommand command) =>
            command.Kind is CommandKind.Win or CommandKind.OfflineWin;

        private static CommandResult Result(string id, CommandStatus status, string reason = null) =>
            new() { Id = id, Status = status, Reason = reason };
    }
}
