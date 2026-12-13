using System;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudCode.Subscriptions;
using UnityEngine;

namespace Golfie.Save
{
    /// <summary>
    /// A provider push requests an authoritative refresh. The payload never grants value.
    /// </summary>
    internal sealed class ProgressNotifications
    {
        private readonly Action _refresh;
        private SubscriptionEventCallbacks _callbacks;
        private ISubscriptionEvents _subscription;

        internal ProgressNotifications(Action refresh) => _refresh = refresh;

        internal async void Connect()
        {
            if (_callbacks != null) return;
            var callbacks = new SubscriptionEventCallbacks();
            _callbacks = callbacks;
            callbacks.MessageReceived += OnMessage;
            callbacks.Kicked += Disconnect;
            callbacks.ConnectionStateChanged += ConnectionChanged;
            try
            {
                var subscription = await CloudCodeService.Instance.SubscribeToPlayerMessagesAsync(callbacks);
                if (_callbacks == callbacks) _subscription = subscription;
                else await UnsubscribeAsync(subscription);
            }
            catch (Exception error)
            {
                if (_callbacks != callbacks) return;
                Disconnect();
                Debug.LogWarning($"Progress notifications unavailable ({error.GetType().Name}).");
            }
        }

        private void OnMessage(IMessageReceivedEvent message)
        {
            if (message.MessageType == SaveKeys.ProgressChanged) _refresh();
        }

        private void ConnectionChanged(EventConnectionState state)
        {
            if (state == EventConnectionState.Error) Disconnect();
        }

        internal void Disconnect()
        {
            if (_callbacks == null) return;
            _callbacks.MessageReceived -= OnMessage;
            _callbacks.Kicked -= Disconnect;
            _callbacks.ConnectionStateChanged -= ConnectionChanged;
            _callbacks = null;
            if (_subscription == null) return;
            var subscription = _subscription;
            _subscription = null;
            _ = UnsubscribeAsync(subscription);
        }

        private static async Task UnsubscribeAsync(ISubscriptionEvents subscription)
        {
            try { await subscription.UnsubscribeAsync(); }
            catch (CloudCodeException error)
            {
                Debug.LogWarning($"Could not disconnect progress notifications ({error.ErrorCode}).");
            }
        }
    }
}
