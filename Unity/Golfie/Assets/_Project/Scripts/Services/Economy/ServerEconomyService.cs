using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Save;
using static Golfie.Economy.EconomyAction;

namespace Golfie.Economy
{
    public sealed class ServerEconomyService : IEconomyService
    {
        private readonly Economy _rules;
        private readonly CourseCatalog _courses;
        private readonly ProfileSaveService _save;
        private readonly IWalletServer _server;
        private readonly bool _allowProvisional;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private int _serverVersion;

        public bool Online { get; private set; }
        public bool NeedsReview { get; private set; }
        public bool IsSyncing => _gate.CurrentCount == 0;
        public event Action StatusChanged;

        private Guid NextTicket()
        {
            var batch = _save.Confirmed.Offline;
            if (batch.Id == Guid.Empty || batch.RulesVersion != _rules.Version) return Guid.Empty;
            int slot = batch.Used;
            foreach (var claim in _save.Pending)
            {
                if (claim.Action != OfflineWin) continue;
                if (slot >= OfflineBatch.Capacity || claim.RulesVersion != batch.RulesVersion ||
                    claim.AttemptId != batch.Ticket(slot))
                    return Guid.Empty;
                slot++;
            }
            return slot < OfflineBatch.Capacity ? batch.Ticket(slot) : Guid.Empty;
        }

        public string SyncMessage
        {
            get
            {
                if (NeedsReview) return "Account conflict. Review pending result.";
                if (_save.Pending.Count > 0)
                {
                    if (!Online && _save.Pending[0].Action is Win or OfflineWin && NextTicket() == Guid.Empty)
                        return $"Rewards pending ({_save.Pending.Count}). Connect for more wins.";
                    return (Online ? "" : "Offline. ") + (_save.Pending[0].Action is Win or OfflineWin
                        ? $"Rewards pending ({_save.Pending.Count})." : "Awaiting confirmation.");
                }
                if (_save.OfflineAttempt.Id != Guid.Empty) return "Offline attempt. Rewards require sync.";
                if (!Online) return NextTicket() != Guid.Empty || _save.Confirmed.Attempt.Id != Guid.Empty
                    ? "Offline. Rewards require sync." : "Offline. Connect for rewarded play.";
                return _serverVersion != _rules.Version ? "Update course rules to play." : "";
            }
        }

        public ServerEconomyService(Economy rules, CourseCatalog courses, ProfileSaveService save,
            IWalletServer server, bool allowProvisional = false)
        {
            _rules = rules;
            _courses = courses;
            _save = save;
            _server = server;
            _allowProvisional = allowProvisional;
            CheckAccount();
        }

        private void CheckAccount()
        {
            if (_save.IsDemo || _save.PlayerId != _server.PlayerId)
                throw new InvalidOperationException("The wallet belongs to a different account.");
        }

        public async Task SyncAsync()
        {
            await _gate.WaitAsync();
            try
            {
                if (!await RefreshAsync()) return;
                NeedsReview = false;
                while (_save.Pending.Count > 0)
                {
                    var result = await SubmitAsync();
                    if (result.Status != EconomyStatus.Applied || !Online) return;
                }

                await RenewTicketsAsync();
            }
            finally
            {
                _gate.Release();
                StatusChanged?.Invoke();
            }
        }

        private async Task RenewTicketsAsync()
        {
            if (_serverVersion != _rules.Version || _save.Pending.Count != 0 ||
                _save.Confirmed.Attempt.Id != Guid.Empty || _save.OfflineAttempt.Id != Guid.Empty ||
                NextTicket() != Guid.Empty) return;
            var request = new EconomyRequest(Guid.NewGuid(), _save.Confirmed.Revision, _rules.Version, PrepareOffline);
            if (await SendAsync(request) != null) await RefreshAsync();
        }

        public async ValueTask<EconomyReceipt> ExecuteAsync(EconomyRequest request)
        {
            await _gate.WaitAsync();
            try
            {
                CheckAccount();
                EconomyReceipt Result(EconomyStatus status) => new(status, request.RequestId, _save.Confirmed.Revision);
                if (!request.Valid || request.Action is OfflineWin or PrepareOffline)
                    return Result(EconomyStatus.Invalid);
                if (NeedsReview) return Result(EconomyStatus.Conflict);
                if (_save.Pending.Any(p => p.RequestId == request.RequestId || p.Action is not (Win or OfflineWin)))
                    return Result(EconomyStatus.Pending);
                var head = _save.Confirmed;
                if (head.RequestId == request.RequestId && head.RequestHash == request.Hash(_save.PlayerId))
                    return head;
                var active = _save.Load(SaveKeys.LastReceipt).Attempt;
                if (request.AttemptId != active.Id ||
                    (request.ExpectedRevision != head.Revision && request.Action != Win))
                    return Result(EconomyStatus.Conflict);

                bool local = _save.OfflineAttempt.Id != Guid.Empty;
                if (request.Action == Win)
                {
                    if (active.Id == Guid.Empty || active.CourseId != request.CourseId ||
                        active.RulesVersion != request.RulesVersion)
                        return Result(EconomyStatus.Rejected);
                    if (request.RulesVersion == _rules.Version &&
                        (_courses.Find(request.CourseId) is not Course course ||
                         !course.TryScore(request.RemainingMoves, request.CoinPickups, request.StickerBits,
                             active.Continues > 0 ? _rules.Continues.ExtraMoves : 0, out _)))
                        return Result(EconomyStatus.Rejected);
                    if (local)
                        request = new EconomyRequest(request.RequestId, head.Revision, request.RulesVersion,
                            OfflineWin, _save.OfflineTicket, request.CourseId, request.RemainingMoves,
                            request.CoinPickups, request.StickerBits);
                }
                else if (local && request.Action == Abandon)
                {
                    _save.Store(head, null, _save.Pending, default);
                    return Result(EconomyStatus.Applied);
                }
                else if (request.Action == Begin)
                {
                    // Probe before sending. A lost Begin reply cannot safely become an offline start.
                    if (local || !Online || !await RefreshAsync())
                        return BeginOffline(request, active);
                    if (_save.Confirmed.Revision != head.Revision) return Result(EconomyStatus.Conflict);
                }
                else if (local || !Online)
                    return Result(EconomyStatus.Rejected);

                if (request.Action != OfflineWin && _save.Pending.Count != 0)
                    return Result(EconomyStatus.Conflict);
                _save.Store(_save.Confirmed, null, _save.Pending.Append(request).ToArray(), default);
                if (!Online || _save.Pending.Count > 1) return Result(EconomyStatus.Pending);
                var result = await SubmitAsync();
                if (result.Status == EconomyStatus.Applied && request.Action is Win or OfflineWin)
                    await RenewTicketsAsync();
                return result;
            }
            finally
            {
                _gate.Release();
                StatusChanged?.Invoke();
            }
        }

        private EconomyReceipt BeginOffline(EconomyRequest request, AttemptState active)
        {
            var head = _save.Confirmed;
            var course = _courses.Find(request.CourseId);
            Guid ticket = NextTicket();
            if (request.RulesVersion != _rules.Version || ticket == Guid.Empty ||
                (active.Id != Guid.Empty && _save.OfflineAttempt.Id == Guid.Empty) ||
                course == null || (!course.Verified && !_allowProvisional) ||
                !course.IsUnlocked(_save.Load(SaveKeys.BestStars(course.Id)),
                    course.Previous == null ? 0 : _save.Load(SaveKeys.BestStars(course.Previous.Id))))
                return new EconomyReceipt(EconomyStatus.Rejected, request.RequestId, head.Revision);

            var attempt = new AttemptState(Guid.NewGuid(), course.Id, _rules.Version,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            _save.Store(head, null, _save.Pending, attempt, ticket);
            return new EconomyReceipt(EconomyStatus.Applied, request.RequestId, head.Revision,
                action: Begin, rulesVersion: _rules.Version, attempt: attempt);
        }

        private async Task<EconomyReceipt> SubmitAsync()
        {
            var request = _save.Pending[0];
            var head = _save.Confirmed;
            bool win = request.Action is Win or OfflineWin;
            bool compatible = request.Action switch
            {
                Win => head.Attempt.Id == request.AttemptId && head.Attempt.RulesVersion == request.RulesVersion,
                OfflineWin => head.Attempt.Id == Guid.Empty && head.Offline.Id != Guid.Empty &&
                    head.Offline.RulesVersion == request.RulesVersion && head.Offline.Used < OfflineBatch.Capacity &&
                    head.Offline.Ticket(head.Offline.Used) == request.AttemptId,
                _ => head.Revision == request.ExpectedRevision
            };
            if (!compatible)
            {
                NeedsReview = true;
                return new EconomyReceipt(EconomyStatus.Conflict, request.RequestId, head.Revision);
            }
            // Only an unconsumed attempt can move across revisions. Never reprice or repeat a spend.
            if (head.Revision != request.ExpectedRevision)
            {
                request = new EconomyRequest(request.RequestId, head.Revision, request.RulesVersion, request.Action,
                    request.AttemptId, request.CourseId, request.RemainingMoves, request.CoinPickups, request.StickerBits);
                var pending = _save.Pending.ToArray();
                pending[0] = request;
                StoreQueue(pending);
            }
            var result = await SendAsync(request);
            if (!result.HasValue)
                return new EconomyReceipt(EconomyStatus.Pending, request.RequestId, head.Revision);
            if (result.Value.Status == EconomyStatus.Applied)
            {
                if (!await RefreshAsync(result.Value))
                    return new EconomyReceipt(EconomyStatus.Pending, request.RequestId, head.Revision);
            }
            else
            {
                if (!win) StoreQueue(_save.Pending.Skip(1).ToArray());
                else NeedsReview = result.Value.Status != EconomyStatus.Conflict;
                if (result.Value.Status is EconomyStatus.Conflict or EconomyStatus.RulesChanged)
                    await RefreshAsync();
            }
            return result.Value;
        }

        private async Task<EconomyReceipt?> SendAsync(EconomyRequest request)
        {
            CheckAccount();
            EconomyReceipt result;
            try { result = await _server.SendAsync(request); }
            catch (IOException) { Online = false; return null; }
            CheckAccount();
            if (result.RequestId != request.RequestId || result.Status == EconomyStatus.Applied &&
                (result.RequestHash != request.Hash(_save.PlayerId) || result.Revision != request.ExpectedRevision + 1))
                throw new InvalidDataException("The server returned an unrelated receipt.");
            return result;
        }

        private async Task<bool> RefreshAsync(EconomyReceipt? acknowledged = null)
        {
            CheckAccount();
            (int version, EconomyReceipt head, Dictionary<string, int> values) snapshot;
            try { snapshot = await _server.ReadAsync(); }
            catch (IOException) { Online = false; return false; }
            CheckAccount();
            var (version, head, values) = snapshot;
            if (version < 1 || values == null || head.Revision < _save.Confirmed.Revision ||
                head.Revision < (acknowledged?.Revision ?? 0) ||
                (head.Revision == 0 ? !head.Equals(default(EconomyReceipt)) : head.Status != EconomyStatus.Applied))
                throw new InvalidDataException("Invalid or stale server wallet.");

            var pending = _save.Pending;
            if (pending.Count > 0)
            {
                string hash = pending[0].Hash(_save.PlayerId);
                if (hash == acknowledged?.RequestHash || hash == head.RequestHash || hash == head.LastWinHash)
                {
                    pending = pending.Skip(1).ToArray();
                    NeedsReview = false;
                }
            }
            _save.Store(head, values, pending, _save.OfflineAttempt, _save.OfflineTicket);
            _serverVersion = version;
            Online = true;
            return true;
        }

        private void StoreQueue(IReadOnlyList<EconomyRequest> pending) =>
            _save.Store(_save.Confirmed, null, pending, _save.OfflineAttempt, _save.OfflineTicket);

        public void DiscardConflict()
        {
            if (IsSyncing || !NeedsReview) return;
            StoreQueue(_save.Pending.Skip(1).ToArray());
            NeedsReview = false;
            StatusChanged?.Invoke();
        }
    }
}
