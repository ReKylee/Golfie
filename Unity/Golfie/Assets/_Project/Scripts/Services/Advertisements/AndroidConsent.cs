#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Scripting;

namespace Golfie.Advertisements
{
    /// <summary>
    /// Returns a single Android consent result to Unity's main thread.
    /// </summary>
    internal sealed class AndroidConsent : AndroidJavaProxy
    {
        private const string Bridge = "com.golfie.privacy.AdConsent";
        private readonly Action<bool, bool, bool> _completed;

        private AndroidConsent(Action<bool, bool, bool> completed) : base(Bridge + "$Result") =>
            _completed = completed;

        internal static void Request(bool review, Action<bool, bool, bool> completed)
        {
            try
            {
                using var bridge = new AndroidJavaClass(Bridge);
                bridge.CallStatic("request", AndroidApplication.currentActivity, review, new AndroidConsent(completed));
            }
            catch (AndroidJavaException)
            {
                completed(false, false, false);
            }
        }

        [Preserve]
        public void complete(bool success, bool allowed, bool optionsRequired) =>
            AndroidApplication.InvokeOnUnityMainThread(() => _completed(success, allowed, optionsRequired));
    }
}
#endif
