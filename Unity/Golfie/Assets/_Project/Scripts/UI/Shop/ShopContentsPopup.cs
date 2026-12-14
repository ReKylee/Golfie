using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	[RequireComponent(typeof(Popup))]
	public sealed class ShopContentsPopup : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text title;
		[SerializeField, Required] private TMP_Text contents;
		[SerializeField, Required] private Image preview;
		[SerializeField, Required] private ScrollRect scroll;

		private Popup _popup;

		public void Open(string heading, string amount, string description, Sprite artwork)
		{
			if (!_popup) _popup = GetComponent<Popup>();
			title.text = heading;
			contents.text = string.IsNullOrEmpty(amount) ? description :
				string.IsNullOrEmpty(description) ? amount : amount + "\n" + description;
			preview.sprite = artwork;
			preview.enabled = artwork;
			_popup.Open();
			scroll.StopMovement();
			scroll.verticalNormalizedPosition = 1f;
		}

		public void Close() => gameObject.SetActive(false);

		private void OnDisable()
		{
			if (scroll) scroll.StopMovement();
			if (title) title.text = string.Empty;
			if (contents) contents.text = string.Empty;
			if (preview) preview.sprite = null;
		}
	}
}
