using System;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;
using Icon = Sirenix.OdinInspector.SdfIconType;

namespace Golfie.Economy.Editor
{
	// Draw calculated previews above Odin's editable fields.
	[DrawerPriority(1, 0, 0)]
	public sealed class EconomyPreview : OdinDrawer
	{
		private int _pickups, _stickers, _xp;
		private static Color Tint => EditorGUIUtility.isProSkin ? new Color(.35f, .88f, .7f, .2f) : new Color(0, .45f, .35f, .16f);

		public override bool CanDrawProperty(InspectorProperty property) =>
			property.Tree.WeakTargets[0] is EconomyConfig && property.Info.PropertyType == PropertyType.Value &&
			property.ParentType == typeof(Economy) &&
			property.Name is "winRewards" or "dailyGifts" or "progression" or "club";

		protected override void DrawPropertyLayout(GUIContent label)
		{
			var config = (EconomyConfig)Property.Tree.WeakTargets[0];
			var economy = config.Economy;
			switch (Property.Name)
			{
				case "winRewards":
					Wins(economy.WinRewards);
					GUILayout.Space(8);
					break;
				case "dailyGifts":
					long coins = 0, diamonds = 0;
					foreach (var gift in economy.DailyGifts)
					{
						coins += gift.Coins.Amount;
						diamonds += gift.Diamonds.Amount;
					}
					Result($"Full cycle    Coins  {coins:N0}     Diamonds  {diamonds:N0}");
					break;
				case "progression":
					_xp = Mathf.Max(0, PreviewInput("Total XP", _xp));
					if (EconomyValidation.RankError(economy.Progression) == null)
					{
						var rank = economy.Progression.Evaluate(_xp);
						Result($"{rank.Title}   (Level {rank.Level:N0})    {rank.XpIntoLevel:N0} / {rank.XpForNextLevel:N0} XP");
					}
					break;
				case "club":
					if (economy.Club && EconomyValidation.ClubError(economy.Club) == null)
					{
						long total = 0;
						for (int i = 1; i <= economy.Club.Count; ++i)
							total += economy.Club.Cost(i).Amount;
						Result($"{total:N0} Coins for all {economy.Club.Count} upgrades");
					}
					break;
			}
			CallNextDrawer(label);
		}

		private static void Result(string text)
		{
			var style = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true, padding = new RectOffset(10, 10, 9, 9) };
			var rect = GUILayoutUtility.GetRect(new GUIContent(text), style);
			EditorGUI.DrawRect(rect, Tint);
			GUI.Label(rect, text, style);
			GUILayout.Space(10);
		}

		private static int PreviewInput(string label, int value)
		{
			using var row = new EditorGUILayout.HorizontalScope();
			GUILayout.Label(new GUIContent(label, "Preview only. Changing this value does not modify the economy."), GUILayout.Width(96));
			return EditorGUILayout.IntField(value);
		}

		private void Wins(WinRewards rewards)
		{
			bool compact = Property.LastDrawnValueRect.width < 440;
			GUILayout.Label(new GUIContent("Payout preview", "Coins and XP before ad bonuses. Preview inputs are not saved."), EditorStyles.boldLabel);
			using (compact ? null : new EditorGUILayout.HorizontalScope())
			{
				_pickups = Mathf.Max(0, PreviewInput("Coin pickups", _pickups));
				_stickers = Mathf.Clamp(PreviewInput("New stickers", _stickers), 0, Mathf.Clamp(rewards.Album.StickerSlots, 0, 3));
			}
			float starsWidth = compact ? 48 : 86;
			var header = EditorGUILayout.GetControlRect(false, 26);
			float width = (header.width - starsWidth) / 3;
			GUI.Label(header, "Stars", EditorStyles.miniBoldLabel);
			foreach (string label in new[] { "Coins", compact ? "First XP" : "First clear XP", "Replay XP" })
			{
				GUI.Label(new Rect(header.x + starsWidth, header.y, width, header.height), label, EditorStyles.miniBoldLabel);
				header.x += width;
			}
			try
			{
				int maxCoins = rewards.Coins.ForWin(3, _pickups).Amount;
				int maxXp = rewards.Xp.ForWin(3, true, _stickers);
				for (int stars = 1; stars <= 3; ++stars)
				{
					var row = EditorGUILayout.GetControlRect(false, 30);
					for (int i = 0; i < stars; ++i)
						SdfIcons.DrawIcon(new Rect(row.x + i * (compact ? 14 : 20), row.y + 7, compact ? 12 : 16, 16), Icon.StarFill, new Color(.91f, .64f, .18f));
					Bar(rewards.Coins.ForWin(stars, _pickups).Amount, maxCoins);
					Bar(rewards.Xp.ForWin(stars, true, _stickers), maxXp);
					Bar(rewards.Xp.ForWin(stars, false, _stickers), maxXp);

					void Bar(int value, int max)
					{
						var rect = new Rect(row.x + starsWidth, row.y, width - 8, row.height);
						EditorGUI.DrawRect(rect, new Color(.5f, .5f, .5f, .1f));
						EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value / (float)Math.Max(1, max)), rect.height), Tint);
						GUI.Label(rect, new GUIContent(" " + value.ToString("N0"), value.ToString("N0")), EditorStyles.boldLabel);
						row.x += width;
					}
				}
			}
			catch (OverflowException) { EditorGUILayout.HelpBox("This payout exceeds the supported range.", MessageType.Warning); }
		}
	}
}
