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
        private readonly IPlayerEconomy _economy;
        private Coroutine _timer;
        private double _wakeAt;
        private long _lastAssignmentDeadline, _refreshAt = long.MaxValue;

        internal event Action RefreshRequested;

        internal SessionSchedule(MonoBehaviour host, ISaveService save, IPlayerEconomy economy)
        {
            _host = host;
            _save = save;
            _economy = economy;
        }

        internal bool RefreshDue => _save.EstimatedServerUnixTime >= _refreshAt;

        internal void Arm()
        {
            long now = _save.EstimatedServerUnixTime;
            long assignment = _save.Session?.AssignmentEndsAt ?? 0;
            // An offline clock ahead of the server may have already fired this boundary.
            if (now < _lastAssignmentDeadline) _lastAssignmentDeadline = 0;
            if (assignment <= 0 || assignment == _lastAssignmentDeadline) assignment = long.MaxValue;
            long midnight = _save.IsOnline ? (now / SecondsPerDay + 1) * SecondsPerDay : long.MaxValue;
            _refreshAt = Math.Min(assignment, midnight);
            long deadline = Math.Min(_refreshAt, _economy.NextContentBoundary(now));
            if (deadline == long.MaxValue)
            {
                Stop();
                return;
            }

            // The same UTC deadline can move after the first trusted clock sample. Compare
            // the actual wake-up within the one-second precision of the server clock.
            long seconds = Math.Max(0, deadline - now);
            double wakeAt = Time.realtimeSinceStartupAsDouble + seconds;
            if (_timer != null && Math.Abs(_wakeAt - wakeAt) < 1) return;
            Stop();
            _wakeAt = wakeAt;
            _timer = _host.StartCoroutine(Wait(seconds));
        }

        private IEnumerator Wait(long seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            _timer = null;
            long now = _save.EstimatedServerUnixTime;
            long assignment = _save.Session?.AssignmentEndsAt ?? 0;
            if (now >= assignment) _lastAssignmentDeadline = assignment;
            bool refresh = now >= _refreshAt && _save.IsOnline;
            _economy.NotifyWindowChanged();
            if (refresh) RefreshRequested?.Invoke();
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
