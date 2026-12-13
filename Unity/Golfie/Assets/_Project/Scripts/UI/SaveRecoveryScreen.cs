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
		[SerializeField, Required] private Bootstrap bootstrap;
		[SerializeField, Required] private GameObject overlay;
		[SerializeField, Required] private GameObject recoveryInput;
		[SerializeField, Required] private TMP_Text error;
		[SerializeField, Required] private Button retry;

		private void OnEnable()
		{
			bootstrap.StartupErrorChanged += Refresh;
			retry.onClick.AddListener(bootstrap.RetryStartup);
			Refresh();
		}

		private void OnDisable()
		{
			bootstrap.StartupErrorChanged -= Refresh;
			retry.onClick.RemoveListener(bootstrap.RetryStartup);
		}

		private void Refresh()
		{
			if (bootstrap.StartupError == null)
			{
				overlay.SetActive(false);
				recoveryInput.SetActive(false);
				return;
			}

			error.text = bootstrap.StartupError;
			overlay.SetActive(true);
			// Game supplies input if the player already has the map open.
			if (!EventSystem.current) recoveryInput.SetActive(true);
			if (EventSystem.current) EventSystem.current.SetSelectedGameObject(retry.gameObject);
		}
	}
}
