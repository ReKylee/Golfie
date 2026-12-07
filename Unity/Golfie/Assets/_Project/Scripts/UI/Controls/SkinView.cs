using Golfie.Economy;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Golfie.UI
{
	public sealed class SkinView : MonoBehaviour
	{
		[SerializeField] private Skin skin;
		private AsyncOperationHandle<GameObject> _instance;

		private void OnEnable()
		{
			if (skin == null || skin.Visual == null || !skin.Visual.RuntimeKeyIsValid())
				return;

			// Each view owns its handle, even when several views show the same skin.
			_instance = Addressables.InstantiateAsync(skin.Visual, transform, trackHandle: false);
		}

		private void OnDisable()
		{
			if (_instance.IsValid())
				Addressables.Release(_instance);
			_instance = default;
		}
	}
}
