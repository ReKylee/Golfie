using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Golfie.UI
{
	public sealed class SaveRecoveryScreen : MonoBehaviour
	{
		private IStartupRecovery _startup;
		[SerializeField, Required] private GameObject overlay;
		[SerializeField, Required] private GameObject recoveryInput;
		[SerializeField, Required] private TMP_Text error;
		[SerializeField, Required] private Button retry;

		public void Bind(IStartupRecovery startup)
		{
			if (_startup != null) _startup.StartupErrorChanged -= Refresh;
			_startup = startup;
			_startup.StartupErrorChanged += Refresh;
			Refresh();
		}

		private void Awake() => retry.onClick.AddListener(Retry);
		private void Retry() => _ = _startup.StartAsync();

		private void OnDestroy()
		{
			if (_startup != null) _startup.StartupErrorChanged -= Refresh;
			retry.onClick.RemoveListener(Retry);
		}

		private void Refresh()
		{
			if (_startup.StartupError == null)
			{
				overlay.SetActive(false);
				recoveryInput.SetActive(false);
				return;
			}

			error.text = _startup.StartupError;
			overlay.SetActive(true);
			// Game supplies input if the player already has the map open.
			if (!EventSystem.current) recoveryInput.SetActive(true);
			if (EventSystem.current) EventSystem.current.SetSelectedGameObject(retry.gameObject);
		}
	}
}
