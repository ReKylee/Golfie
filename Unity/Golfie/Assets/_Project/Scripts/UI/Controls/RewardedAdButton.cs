using System;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Services;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Golfie.UI
{
	/// <summary>
	/// Lives on the open panel so it can reveal the button when a placement becomes available.
	/// Display completion drives presentation only. The confirmed save owns the reward.
	/// </summary>
	public sealed class RewardedAdButton : MonoBehaviour
	{
		[SerializeField, Required] private Button button;
		[SerializeField] private AdPlacement placement;
		[SerializeField] private UnityEvent displayed = new();
		[SerializeField] private UnityEvent unavailable = new();

		private IAdDisplay _ads;
		private bool _allowed = true, _interactive = true, _watching;
		private int _generation;

		private void OnEnable()
		{
			_ads = ServiceProvider.Ads;
			if (_ads != null) _ads.Changed += Refresh;
			button.onClick.AddListener(Watch);
			Refresh();
		}

		private void OnDisable()
		{
			button.onClick.RemoveListener(Watch);
			if (_ads != null) _ads.Changed -= Refresh;
			_ads = null;
			_watching = false;
			_generation++;
		}

		internal void SetAvailability(bool allowed, bool interactive)
		{
			if (_allowed == allowed && _interactive == interactive) return;
			_allowed = allowed;
			_interactive = interactive;
			Refresh();
		}

		private void Refresh()
		{
			bool visible = _allowed && _ads?.Available(placement) == true;
			if (button.gameObject.activeSelf != visible) button.gameObject.SetActive(visible);
			button.interactable = _interactive && !_watching;
		}

		private async void Watch()
		{
			if (!_allowed || !_interactive || _watching || _ads == null || _ads.IsBusy) return;
			int generation = _generation;
			_watching = true;
			button.interactable = false;
			bool shown;
			try { shown = await _ads.ShowAsync(placement); }
			catch (Exception) { shown = false; }
			if (!this || generation != _generation) return;
			_watching = false;
			Refresh();
			(shown ? displayed : unavailable).Invoke();
		}
	}
}
