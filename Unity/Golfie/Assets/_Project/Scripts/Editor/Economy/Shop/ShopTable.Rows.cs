using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	public sealed partial class ShopTable
	{
		private GUIStyle _number, _numberHeader;
		private string _nextPrice;
		private bool ShowContents => _width >= 680;
		private bool Wide => _width >= 1000;
		private bool LinkBelow => _method == 2 && !Compact && !ShowContents;
		private static string WalletId(ShopItem item) => Shop.IsListingId(item.name) ? item.name : "";

		private Rect Cell(Rect rect, Column column)
		{
			float left = rect.x + 46;
			float right = rect.xMax - 21;
			float sale = _width < 530 ? 85 : 102;
			float cost = LinkBelow ? 0 : _method == 2 ? 92 : _width < 530 ? 112 : 132;
			float priceX = right - cost - (Compact ? 0 : sale + 3) - (Wide ? 252 : 0);
			float end = priceX - (ShowContents ? (_method == 1 ? 105 : 181) : 0);
			float mid = left + (end - left) * .47f;
			float split = priceX + cost * .42f;
			float y = rect.y;
			float second = Compact ? y + 20 : y;
			return column switch
			{
				Column.Order => Field(rect.x + 17, left - 3, y),
				Column.Listing => Field(left, (Compact ? priceX : mid) - 3, y),
				Column.Reward => Field(Compact ? left : mid, end - 3, second),
				Column.Coins => Field(priceX, split - 3, y),
				Column.Diamonds => Field(split, priceX + cost, y),
				Column.Availability => Field(Compact ? priceX : priceX + cost + 3, right - (Wide ? 252 : 0), second),
				_ => throw new ArgumentOutOfRangeException(nameof(column))
			};
			static Rect Field(float from, float to, float top) => new(from, top, Mathf.Max(0, to - from), 18);
		}

		private Rect Grants(Rect rect)
		{
			var cell = Cell(rect, Column.Reward);
			return ShowContents ? new Rect(cell.xMax + 3, rect.y, Cell(rect, Column.Coins).x - cell.xMax - 6, 18)
				: new Rect(rect.x + 46, cell.yMax, rect.width - 48, 18);
		}

		private void Header(Rect rect, ShopOffer[] offers)
		{
			_number ??= new GUIStyle(EditorStyles.numberField) { alignment = TextAnchor.MiddleRight };
			_numberHeader ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight };
			bool all = _selected.Count > 0 && _rows.All(i => offers[i] == null || _selected.Contains(offers[i]));
			EditorGUI.showMixedValue = !all && _selected.Count > 0;
			if (Check(rect, all, "Select all visible offers") != all)
			{
				_selected.Clear();
				if (!all) _selected.UnionWith(_rows.Select(i => offers[i]).Where(o => o != null));
			}
			EditorGUI.showMixedValue = false;
			if (ShowContents) GUI.Label(Grants(rect), "Grants", EditorStyles.miniBoldLabel);
			if (Wide) GUI.Label(new Rect(rect.xMax - 270, rect.y, 246, 18), "Sale details / uSKU", EditorStyles.miniBoldLabel);
			for (var col = Column.Order; col <= Column.Availability; col++)
			{
				var cell = Cell(rect, col);
				if (_method == 2 && col is Column.Coins or Column.Diamonds)
				{
					if (!LinkBelow && col == Column.Coins)
					{
						cell.xMax = Cell(rect, Column.Diamonds).xMax;
						GUI.Label(cell, "Unity IAP", EditorStyles.centeredGreyMiniLabel);
					}
					continue;
				}
				string title = col switch { Column.Order => "#", Column.Listing => "Listing ID", _ => col.ToString() };
				string hint = col == Column.Order ? "Catalog order. Edit a row number to move the offer." :
					$"Sort by {title}. Click again to reverse. Click # for catalog order.";
				if (col is Column.Coins or Column.Diamonds) hint += " Both costs apply. Zero skips this currency. Enter moves down.";
				if (col == _sort && col != Column.Order) title += _descending ? "▾" : "▴";
				var style = col is Column.Coins or Column.Diamonds or Column.Order ? _numberHeader : EditorStyles.miniBoldLabel;
				EditorGUIUtility.AddCursorRect(cell, MouseCursor.Link);
				if (!GUI.Button(cell, new GUIContent(title, hint), style)) continue;
				GUI.FocusControl(null);
				_descending = _sort == col && !_descending;
				_sort = col;
				ResetView();
			}
		}

		private static bool Check(Rect row, bool value, string tooltip)
		{
			var rect = new Rect(row.x, row.y, 16, 18);
			GUI.Label(rect, new GUIContent("", tooltip));
			return EditorGUI.Toggle(rect, value);
		}

		private void DrawRow(InspectorProperty row, ShopOffer offer, int index)
		{
			bool timed = offer?.Window.Start is SaleStart.Scheduled or SaleStart.FirstWin;
			bool grantLine = offer is IapOffer && !ShowContents;
			int height = (Compact ? 38 : 18) + (timed && !Wide ? 20 : 0) + (grantLine ? 18 : 0);
			var rect = EditorGUILayout.GetControlRect(false, height);
			bool selected = _selected.Contains(offer);
			if (selected) EditorGUI.DrawRect(rect, new Color(.18f, .49f, .77f, .32f));
			if (offer != null && Check(rect, selected, "Edit prices and sales together. Shift-click to select a range.") != selected)
			{
				int to = _rows.IndexOf(index);
				int from = Event.current.shift ? _rows.IndexOf(_anchor) : -1;
				if (from < 0) from = to;
				for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
				{
					var target = ValueEntry.SmartValue[_rows[i]];
					if (selected) _selected.Remove(target);
					else if (target != null) _selected.Add(target);
				}
				_anchor = index;
			}

			if (GUI.Button(new Rect(rect.xMax - 18, rect.y, 18, 18),
				new GUIContent("−", selected ? "Remove selected offers" : "Remove offer (Undo to restore)"), EditorStyles.miniButton))
			{
				GUI.FocusControl(null);
				if (!selected || _selected.Count == 1) Resolver.QueueRemoveAt(index);
				else if (EditorUtility.DisplayDialog("Remove offers?", $"Remove {_selected.Count} selected offers?", "Remove", "Cancel"))
				{
					for (int i = _count - 1; i >= 0; i--)
						if (_selected.Contains(ValueEntry.SmartValue[i])) Resolver.QueueRemoveAt(i);
				}
			}

			var position = Cell(rect, Column.Order);
			int destination = Mathf.Clamp(EditorGUI.DelayedIntField(position, index + 1, _number), 1, _count) - 1;
			GUI.Label(position, new GUIContent("", "Change this number to move the offer in the catalog."));
			if (destination != index)
			{
				// A delayed field can also commit on focus loss. Finish both events before moving its row.
				Property.Tree.DelayActionUntilRepaint(() =>
				{
					var moved = new List<ShopOffer>(ValueEntry.SmartValue);
					if (index >= moved.Count || moved[index] != offer) return;
					GUI.FocusControl(null);
					moved.RemoveAt(index);
					moved.Insert(destination, offer);
					ValueEntry.SmartValue = moved.ToArray();
					_refresh = true;
				});
			}

			if (offer == null)
			{
				GUI.Label(Cell(rect, Column.Listing), "Missing offer");
				return;
			}
			var listing = Cell(rect, Column.Listing);
			string id = offer.CatalogListingId ?? "";
			string edited = offer is IapOffer ? ListingIdDrawer.Pick(listing, id) : EditorGUI.DelayedTextField(listing, id);
			if (edited != id)
			{
				row.Children["catalogListingId"].ValueEntry.WeakSmartValue = edited;
				if (offer is IapOffer && !offer.Item)
					row.Children["item"].ValueEntry.WeakSmartValue = ListingIdDrawer.MatchingItem(edited);
			}
			GUI.Label(listing, new GUIContent("", id));

			var reward = Cell(rect, Column.Reward);
			var item = (ShopItem)EditorGUI.ObjectField(reward, offer.Item, typeof(ShopItem), false);
			if (item != offer.Item)
			{
				row.Children["item"].ValueEntry.WeakSmartValue = item;
				if (item && id == "")
					row.Children["catalogListingId"].ValueEntry.WeakSmartValue =
						offer is IapOffer ? ListingIdDrawer.MatchingId(item) : WalletId(item);
			}
			string contents = Contents(offer.Item);
			string hint = $"{offer.Item?.name}\n{contents}\n{offer.USku}";
			GUI.Label(reward, new GUIContent("", hint));
			if (ShowContents || grantLine) GUI.Label(Grants(rect), new GUIContent(contents, hint), EditorStyles.miniLabel);

			if (offer is WalletOffer wallet)
			{
				Cost(Column.Coins, wallet.Coins, "coins");
				Cost(Column.Diamonds, wallet.Diamonds, "diamonds");
			}
			else if (offer is IapOffer iap)
			{
				var link = Cell(rect, Column.Coins);
				link.xMax = Cell(rect, Column.Diamonds).xMax;
				if (LinkBelow)
				{
					link = Cell(rect, Column.Availability);
					link.y += 18;
				}
				ListingIdDrawer.DrawLink(link, iap);
			}

			var timing = new Rect(rect.xMax - 270, Wide ? rect.y : rect.yMax - 18, 249, 18);
			Schedule(Cell(rect, Column.Availability), timing, row, offer);
			if (Wide && !timed) EditorGUI.SelectableLabel(timing, offer.USku ?? "", EditorStyles.miniLabel);

			string error = string.IsNullOrWhiteSpace(id)
				? (offer is IapOffer ? "Choose a Unity IAP listing." : "Enter a unique listing ID.")
				: Shop.OfferError(offer);
			if (error == null && ((ShopCatalog)Property.ParentValues[0]).TryGetRow(id, out int found) && found < 0)
				error = $"Duplicate listing ID '{id}'.";
			if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);

			void Cost(Column column, Currency current, string field)
			{
				string Name(int i) => $"{Property.Tree.WeakTargets[0].GetHashCode()}.{i}.{field}";
				string name = Name(index);
				var e = Event.current;
				if (e.type == EventType.KeyDown && e.keyCode is KeyCode.Return or KeyCode.KeypadEnter &&
					GUI.GetNameOfFocusedControl() == name && !selected && EditorGUIUtility.editingTextField)
				{
					int step = e.shift ? -1 : 1;
					for (int n = _rows.IndexOf(index) + step; n >= 0 && n < _rows.Count; n += step)
					{
						if (ValueEntry.SmartValue[_rows[n]] is not WalletOffer) continue;
						_nextPrice = Name(_rows[n]);
						break;
					}
				}
				var cell = Cell(rect, column);
				GUI.SetNextControlName(name);
				EditorGUI.BeginChangeCheck();
				int amount = EditorGUI.DelayedIntField(cell, current.Amount, _number);
				if (e.type == EventType.Repaint && _nextPrice == name)
				{
					_nextPrice = null;
					EditorGUI.FocusTextInControl(name);
					GUI.ScrollTo(cell);
				}
				if (!EditorGUI.EndChangeCheck()) return;
				amount = Mathf.Max(0, amount);
				SetValue(row, field, column == Column.Coins ? Currency.Coins(amount) : Currency.Diamonds(amount));
			}
		}

		private void SetValue(InspectorProperty row, string path, object value)
		{
			Apply(row);
			if (!_selected.Contains((ShopOffer)row.ValueEntry.WeakSmartValue)) return;
			foreach (int i in _rows)
			{
				var other = ValueEntry.SmartValue[i];
				if (i == row.Index || !_selected.Contains(other)) continue;
				if (value is Currency && other is not WalletOffer) continue;
				if (path == "window.courseId" && other.Window.Start != SaleStart.FirstWin) continue;
				if (path == "window.startUtcTicks" && other.Window.Start != SaleStart.Scheduled) continue;
				if (path == "window.hours" && other.Window.Start is not (SaleStart.Scheduled or SaleStart.FirstWin)) continue;
				Apply(Property.Children[i]);
			}

			void Apply(InspectorProperty target)
			{
				var field = path.StartsWith("window.", StringComparison.Ordinal)
					? target.Children["window"].Children[path.Substring(7)] : target.Children[path];
				field.ValueEntry.WeakSmartValue = value;
			}
		}

		private static string Contents(ShopItem item) => item switch
		{
			Skin skin => $"{skin.Rarity} {skin.Slot}",
			Bundle bundle => bundle.DisplayContents,
			_ => item ? item.DisplayName : "Choose a reward asset"
		};
	}
}
