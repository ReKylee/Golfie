#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Scripting;

namespace Golfie.Services
{
    /// <summary>
    /// Dispatches Android network changes on Unity's main thread for the application lifetime.
    /// </summary>
    internal sealed class AndroidNetwork : AndroidJavaProxy, IDisposable
    {
        private const string Network = "com.golfie.connectivity.DefaultNetwork";
        private readonly AndroidJavaObject _callback;
        private Action<bool> _changed;

        internal AndroidNetwork(bool online, Action<bool> onChanged) : base(Network + "$Listener")
        {
            _changed = onChanged;
            _callback = new AndroidJavaObject(Network, AndroidApplication.currentContext, this, online);
        }

        [Preserve]
        public void changed(bool online) =>
            AndroidApplication.InvokeOnUnityMainThread(() => _changed?.Invoke(online));

        public void Dispose()
        {
            _changed = null;
            _callback.Call("close");
            _callback.Dispose();
        }
    }
}
#endif
