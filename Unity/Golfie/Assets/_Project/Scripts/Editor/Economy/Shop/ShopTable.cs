using System;
using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using GUIHelper = Sirenix.Utilities.Editor.GUIHelper;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	[DrawerPriority(1, 0, 0)]
	public sealed partial class ShopTable : OdinValueDrawer<ShopOffer[]>
	{
		private enum Column { Order, Listing, Reward, Coins, Diamonds, Availability }
		private static readonly string[] Methods = { "All", "Wallet", "IAP" };
		private readonly SearchField _search = new();
		private readonly List<int> _rows = new();
		private string _query = "";
		private int _method;
		private Column _sort;
		private bool _descending, _refresh = true;
		private readonly HashSet<ShopOffer> _selected = new();
		private int _anchor = -1, _count = -1;
		private float _width = 500, _height = 20, _room = 20;
		private Vector2 _scroll;
		private bool Compact => _width < 448;
		private IOrderedCollectionResolver Resolver => (IOrderedCollectionResolver)Property.ChildResolver;

		protected override void DrawPropertyLayout(GUIContent label)
		{
			using var layout = new EconomyLayoutScope(Event.current.type);
			if (ValueEntry.ValueCount != 1)
			{
				EditorGUILayout.HelpBox("Select one catalog to edit offers.", MessageType.Info);
				return;
			}

			var offers = ValueEntry.SmartValue ?? Array.Empty<ShopOffer>();
			// Don't move a focused field while typing in a sorted or filtered view.
			if (Event.current.type == EventType.Layout &&
				(_refresh || _count != offers.Length || GUIUtility.keyboardControl == 0 && GUIUtility.hotControl == 0))
			{
				UpdateRows(offers);
				if (_selected.Count > 0) _selected.IntersectWith(_rows.Select(i => offers[i]));
			}

			var bar = EditorGUILayout.GetControlRect(false, 19);
			var add = Compact ? EditorGUILayout.GetControlRect(false, 19) : bar;
			if (!Compact) bar.xMax -= 125;
			var filter = new Rect(bar.xMax - 126, bar.y, 126, 18);
			bar.xMax -= 132;
			string query = _search.OnGUI(bar, _query);
			int method = GUI.Toolbar(filter, _method, Methods, EditorStyles.miniButton);
			if (query != _query || method != _method)
			{
				if (method != _method) GUI.FocusControl(null);
				_query = query;
				_method = method;
				if (method == 2 && _sort is Column.Coins or Column.Diamonds) _sort = Column.Order;
				ResetView();
			}
			if (GUI.Button(new Rect(add.xMax - 119, add.y, 65, 18), "+ Wallet", EditorStyles.miniButtonLeft))
				Add(new WalletOffer());
			if (GUI.Button(new Rect(add.xMax - 54, add.y, 54, 18), "+ IAP", EditorStyles.miniButtonRight))
				Add(new IapOffer());

			var status = EditorGUILayout.GetControlRect(false, 18);
			if (_selected.Count == 0)
			{
				string count = _rows.Count == offers.Length ? $"{offers.Length}" : $"{_rows.Count} of {offers.Length}";
				GUI.Label(status, $"{count} offers     Drop rewards here to add offers", EditorStyles.miniLabel);
			}
			else
			{
				GUI.Label(status, $"Editing prices and sales for {_selected.Count} selected", EditorStyles.miniBoldLabel);
				if (GUI.Button(new Rect(status.xMax - 44, status.y, 44, 18), "Clear", EditorStyles.miniButton))
					_selected.Clear();
			}
			DropRewards(Rect.MinMaxRect(bar.x, bar.y, add.xMax, status.yMax));

			var header = EditorGUILayout.GetControlRect(false, Compact ? 38 : 18);
			if (_height > _room) header.width -= GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.left;
			if (Event.current.type == EventType.Repaint)
			{
				// Inline inspectors need a measured height. Leave room for the host's footer.
				var host = GUIHelper.CurrentWindow;
				float bottom = host ? host.position.yMax : GUIUtility.GUIToScreenPoint(header.position).y + Screen.height;
				float footer = host is EconomyDashboard ? 60 : 95;
				float room = Mathf.Max(120, bottom - GUIUtility.GUIToScreenPoint(header.max).y - footer);
				if (_width != header.width || _room != room) GUIHelper.RequestRepaint();
				_width = header.width;
				_room = room;
			}

			if (_rows.Count == 0)
			{
				GUI.Label(header, offers.Length == 0 ? "No offers yet." : "No matching offers.");
				return;
			}

			Header(header, offers);
			_scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.Height(Mathf.Min(_room, _height)));
			using (var body = new EditorGUILayout.VerticalScope(GUILayout.ExpandHeight(false)))
			{
				foreach (int index in _rows)
					DrawRow(Property.Children[index], offers[index], index);
				if (Event.current.type == EventType.Repaint)
				{
					float height = body.rect.height + 4;
					if (_height != height) GUIHelper.RequestRepaint();
					_height = height;
				}
			}
			EditorGUILayout.EndScrollView();
		}

		private void Add(params ShopOffer[] offers)
		{
			GUI.FocusControl(null);
			Property.Tree.DelayAction(() =>
			{
				ValueEntry.SmartValue = offers.Concat(ValueEntry.SmartValue ?? Array.Empty<ShopOffer>()).ToArray();
				if (offers.Length > 1) _selected.UnionWith(offers);
			});
			_query = "";
			if (offers.All(o => o is IapOffer)) _method = 2;
			else if (_method == 2 || offers.Any(o => o is IapOffer)) _method = 0;
			_sort = Column.Order;
			ResetView();
		}

		private void DropRewards(Rect area)
		{
			var e = Event.current;
			if (e.type is not (EventType.DragUpdated or EventType.DragPerform) || !area.Contains(e.mousePosition)) return;
			var items = DragAndDrop.objectReferences.OfType<ShopItem>().Where(EditorUtility.IsPersistent).ToArray();
			if (items.Length == 0) return;
			DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
			if (e.type == EventType.DragPerform)
			{
				DragAndDrop.AcceptDrag();
				Add(items.Select(item =>
				{
					string native = ListingIdDrawer.MatchingId(item);
					bool iap = item is Bundle || _method == 2 || (_method == 0 && native.Length > 0);
					return ShopOffer.ForEditor(item, iap, iap ? native : WalletId(item));
				}).ToArray());
			}
			e.Use();
		}

		private void ResetView()
		{
			_scroll = Vector2.zero;
			_refresh = true;
			_selected.Clear();
			_anchor = -1;
			_nextPrice = null;
		}

		private void UpdateRows(ShopOffer[] offers)
		{
			_refresh = false;
			_count = offers.Length;
			_rows.Clear();
			bool Matches(string value) => value?.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0;
			for (int i = 0; i < offers.Length; i++)
			{
				var offer = offers[i];
				if ((_method == 1 && offer is not WalletOffer) || (_method == 2 && offer is not IapOffer)) continue;
				if (_query.Length == 0 || Matches(offer?.CatalogListingId) ||
					(offer?.Item != null && (Matches(offer.Item.name) || Matches(offer.Item.DisplayName) || Matches(offer.USku))))
					_rows.Add(i);
			}
			if (_sort == Column.Order) return;
			_rows.Sort((i, j) =>
			{
				var a = offers[i];
				var b = offers[j];
				// Store prices can't be compared with wallet costs.
				if (_sort is Column.Coins or Column.Diamonds && (a is WalletOffer) != (b is WalletOffer))
					return a is WalletOffer ? -1 : 1;
				int order = _descending ? Compare(b, a) : Compare(a, b);
				return order != 0 ? order : i.CompareTo(j);
			});
		}

		private int Compare(ShopOffer a, ShopOffer b)
		{
			if (a == null || b == null) return (a != null).CompareTo(b != null);
			return _sort switch
			{
				Column.Reward => string.CompareOrdinal(a.Item ? a.Item.name : "", b.Item ? b.Item.name : ""),
				Column.Coins => Nullable.Compare((a as WalletOffer)?.Coins.Amount, (b as WalletOffer)?.Coins.Amount),
				Column.Diamonds => Nullable.Compare((a as WalletOffer)?.Diamonds.Amount, (b as WalletOffer)?.Diamonds.Amount),
				Column.Availability => Key(a.Window).CompareTo(Key(b.Window)),
				_ => string.CompareOrdinal(a.CatalogListingId, b.CatalogListingId)
			};

			static (SaleStart, DateTimeOffset?, int, TimeSpan) Key(SaleWindow w) =>
				(w.Start, w.StartUtc, w.FirstWinCourseId, w.Duration);
		}
	}
}
