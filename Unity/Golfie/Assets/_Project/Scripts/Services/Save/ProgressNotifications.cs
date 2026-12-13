using System;
using System.Globalization;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudCode.Subscriptions;
using UnityEngine;

namespace Golfie.Save
{
    /// <summary>
    /// Player progress and project assignment messages request an authoritative session refresh.
    /// </summary>
    internal sealed class ProgressNotifications
    {
        private readonly string _environmentId;
        private readonly Action _refresh;
        private Action _stopPlayer, _stopProject;
        private int _interruptedChannels;
        private long _lastBoundary;

        internal bool NeedsConnection => _stopPlayer == null || _stopProject == null;

        internal ProgressNotifications(string environmentId, Action refresh)
        {
            _environmentId = environmentId;
            _refresh = refresh;
        }

        internal void Connect()
        {
            if (_stopPlayer == null) Subscribe(project: false);
            if (_stopProject == null) Subscribe(project: true);
        }

        internal void Disconnect()
        {
            _stopPlayer?.Invoke();
            _stopProject?.Invoke();
        }

        private async void Subscribe(bool project)
        {
            var callbacks = new SubscriptionEventCallbacks();
            ISubscriptionEvents subscription = null;
            bool stopped = false, interrupted = false;
            if (project) _stopProject = Stop;
            else _stopPlayer = Stop;
            callbacks.MessageReceived += Received;
            callbacks.Kicked += ConnectionLost;
            callbacks.ConnectionStateChanged += ConnectionChanged;
            try
            {
                var cloud = CloudCodeService.Instance;
                subscription = project
                    ? await cloud.SubscribeToProjectMessagesAsync(callbacks)
                    : await cloud.SubscribeToPlayerMessagesAsync(callbacks);
                // A player switch can finish before the native subscription opens.
                if (stopped) await UnsubscribeAsync(subscription);
            }
            catch (Exception error)
            {
                if (stopped) return;
                Stop();
                Debug.LogWarning($"Cloud Code notifications unavailable ({error.GetType().Name}).");
            }

            void Received(IMessageReceivedEvent message)
            {
                if (message.EnvironmentId != _environmentId) return;
                if (project)
                {
                    if (message.MessageType != SaveKeys.AssignmentChanged ||
                        !long.TryParse(message.Message, NumberStyles.None, CultureInfo.InvariantCulture, out long boundary) ||
                        boundary <= _lastBoundary) return;
                    _lastBoundary = boundary;
                }
                else if (message.MessageType != SaveKeys.ProgressChanged) return;
                _refresh();
            }

            void ConnectionChanged(EventConnectionState state)
            {
                // Both channels share a socket. Reconcile once after the last interrupted
                // channel recovers. The initial subscription already has a session read.
                if (state == EventConnectionState.Unsynced && !interrupted)
                {
                    interrupted = true;
                    _interruptedChannels++;
                }
                else if (state == EventConnectionState.Subscribed && interrupted)
                {
                    interrupted = false;
                    if (--_interruptedChannels == 0) _refresh();
                }
                else if (state == EventConnectionState.Error) ConnectionLost();
            }

            void ConnectionLost()
            {
                if (stopped) return;
                Stop();
                // The other channel may already have recovered while waiting for this one.
                // Explicit disconnects bypass this path and never restart synchronization.
                if (interrupted && _interruptedChannels == 0 && (_stopPlayer != null || _stopProject != null))
                    _refresh();
            }

            void Stop()
            {
                if (stopped) return;
                stopped = true;
                if (interrupted) _interruptedChannels--;
                callbacks.MessageReceived -= Received;
                callbacks.Kicked -= ConnectionLost;
                callbacks.ConnectionStateChanged -= ConnectionChanged;
                if (project) _stopProject = null;
                else _stopPlayer = null;
                if (subscription != null) _ = UnsubscribeAsync(subscription);
            }
        }

        private static async Task UnsubscribeAsync(ISubscriptionEvents subscription)
        {
            try { await subscription.UnsubscribeAsync(); }
            catch (CloudCodeException error)
            {
                Debug.LogWarning($"Could not disconnect Cloud Code notifications ({error.ErrorCode}).");
            }
        }
    }
}
