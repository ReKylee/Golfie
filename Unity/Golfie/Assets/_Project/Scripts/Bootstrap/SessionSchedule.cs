using System;
using System.Collections;
using Golfie.Economy;
using Golfie.Save;
using UnityEngine;

namespace Golfie.Services
{
    /// <summary>
    /// Arms one wake-up for a known sale, override or daily gift boundary.
    /// </summary>
    internal sealed class SessionSchedule : IDisposable
    {
        private const long SecondsPerDay = 86400;
        private readonly MonoBehaviour _host;
        private readonly ISaveService _save;
        private readonly EconomyService _economy;
        private readonly IAccountService _account;
        private Coroutine _timer;
        private long _wakeAt, _lastAssignmentDeadline, _refreshAt = long.MaxValue;
        private long _nextSale;

        internal SessionSchedule(MonoBehaviour host, ISaveService save, EconomyService economy, IAccountService account)
        {
            _host = host;
            _save = save;
            _economy = economy;
            _account = account;
        }

        internal bool RefreshDue => _save.EstimatedServerUnixTime >= _refreshAt;

        internal void Invalidate() => _nextSale = 0;

        internal void Arm()
        {
            long now = _save.EstimatedServerUnixTime;
            if (_nextSale <= now) _nextSale = _economy.NextSaleBoundary(now);
            long assignment = _save.Session?.AssignmentEndsAt ?? 0;
            if (assignment <= 0 || assignment == _lastAssignmentDeadline) assignment = long.MaxValue;
            long midnight = _save.IsOnline ? (now / SecondsPerDay + 1) * SecondsPerDay : long.MaxValue;
            _refreshAt = Math.Min(assignment, midnight);
            long deadline = Math.Min(_refreshAt, _nextSale);
            if (_timer != null && _wakeAt == deadline) return;
            Stop();
            if (deadline == long.MaxValue) return;
            _wakeAt = deadline;
            _timer = _host.StartCoroutine(Wait(Math.Max(0, deadline - now), assignment));
        }

        private IEnumerator Wait(long seconds, long assignment)
        {
            yield return new WaitForSecondsRealtime(seconds);
            _timer = null;
            long now = _save.EstimatedServerUnixTime;
            if (now >= assignment) _lastAssignmentDeadline = assignment;
            _economy.NotifySaleWindowChanged();
            if (now >= _refreshAt && _save.IsOnline) _ = _account.SyncAsync();
            else Arm();
        }

        internal void Stop()
        {
            if (_timer == null) return;
            _host.StopCoroutine(_timer);
            _timer = null;
        }

        public void Dispose() => Stop();
    }
}
