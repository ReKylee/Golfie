using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private readonly Dictionary<string, CatalogCard> _cards = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<int>> _offersBySku = new(StringComparer.Ordinal);
        private string[] _cardIds = Array.Empty<string>(), _filteredCardIds = Array.Empty<string>();
        private string _catalogSearch = "", _catalogSelectionId;
        private bool _showItemDetails, _catalogSettings, _deliverySettings, _catalogFieldsChanged;
        private Vector2 _galleryScroll, _detailScroll;
        private GUIStyle _cardName, _placeholder;

        // View data only. The editable values remain in the selected canonical ShopCatalogDefinition.
        private readonly struct CatalogCard
        {
            internal readonly string Sku, Title, Price;
            internal readonly int ItemIndex;
            internal CatalogCard(string sku, string title, string price, int itemIndex)
            { Sku = sku; Title = title; Price = price; ItemIndex = itemIndex; }
        }

        private void ResetCatalogSelection()
        {
            _catalogSelectionId = null;
            _catalogSearch = "";
            _showItemDetails = false;
            _catalogSettings = false;
            _galleryScroll = _detailScroll = Vector2.zero;
        }

        private void RebuildCatalogCards()
        {
            _cards.Clear();
            _offersBySku.Clear();
            if (_draft.Value is not ShopCatalogDefinition catalog) return;
            for (int i = 0; i < catalog.Offers.Length; i++)
            {
                string sku = catalog.Offers[i]?.USku;
                if (string.IsNullOrEmpty(sku)) continue;
                if (!_offersBySku.TryGetValue(sku, out var indexes)) _offersBySku.Add(sku, indexes = new List<int>());
                indexes.Add(i);
            }
            var owned = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.Items.Length; i++)
            {
                string sku = catalog.Items[i]?.USku ?? "";
                owned.Add(sku);
                _cards.Add("item:" + i, Card(sku, i));
            }
            foreach (string sku in _offersBySku.Keys)
                if (!owned.Contains(sku)) _cards.Add("reference:" + sku, Card(sku, -1));
            _cardIds = _cards.Keys.ToArray();
            if (_catalogSelectionId == null || !_cards.ContainsKey(_catalogSelectionId))
                _catalogSelectionId = _cardIds.FirstOrDefault();
            FilterCatalogCards();

            CatalogCard Card(string sku, int index)
            {
                string title = NativeItem(sku)?.DisplayName ?? (string.IsNullOrEmpty(sku) ? "New item" : sku);
                string price = "No offer";
                if (_offersBySku.TryGetValue(sku, out var indexes))
                {
                    if (indexes.Count > 1) return new CatalogCard(sku, title, indexes.Count + " offers", index);
                    var offer = catalog.Offers[indexes[0]];
                    price = offer.Kind == PurchaseKind.Iap ? "Store purchase" :
                        offer.CoinsPrice > 0 && offer.DiamondsPrice > 0 ? offer.CoinsPrice + " Coins + " + offer.DiamondsPrice + " Diamonds" :
                        offer.DiamondsPrice > 0 ? offer.DiamondsPrice + " Diamonds" : offer.CoinsPrice + " Coins";
                }
                return new CatalogCard(sku, title, price, index);
            }
        }

        private void FilterCatalogCards() => _filteredCardIds = _cardIds.Where(id =>
            _cards[id].Title.IndexOf(_catalogSearch, StringComparison.OrdinalIgnoreCase) >= 0 ||
            _cards[id].Sku.IndexOf(_catalogSearch, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();

        private void DrawCatalog(Rect rect, ShopCatalogDefinition catalog)
        {
            bool wide = rect.width >= 850;
            using (new GUILayout.AreaScope(new Rect(rect.x, rect.y, rect.width, 26)))
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                string search = EditorGUILayout.TextField(_catalogSearch, EditorStyles.toolbarSearchField, GUILayout.MinWidth(100));
                if (search != _catalogSearch) { _catalogSearch = search; FilterCatalogCards(); }
                if (!wide)
                {
                    int page = GUILayout.Toolbar(_showItemDetails ? 1 : 0, new[] { "Browse", "Details" }, EditorStyles.toolbarButton, GUILayout.Width(120));
                    if (page != (_showItemDetails ? 1 : 0)) { _showItemDetails = page == 1; GUIUtility.ExitGUI(); }
                }
                if (GUILayout.Button("Catalog settings", EditorStyles.toolbarButton, GUILayout.Width(110)))
                { _catalogSettings = !_catalogSettings; _showItemDetails = true; GUIUtility.ExitGUI(); }
                if (GUILayout.Button("Add", EditorStyles.toolbarDropDown, GUILayout.Width(45))) ShowAddCatalogMenu(catalog);
            }
            rect.yMin += 30;
            if (wide)
            {
                float galleryWidth = Mathf.Clamp(rect.width * .36f, 280, 390);
                DrawCatalogGallery(new Rect(rect.x, rect.y, galleryWidth, rect.height));
                var details = new Rect(rect.x + galleryWidth + 16, rect.y, rect.width - galleryWidth - 16, rect.height);
                EditorGUI.DrawRect(new Rect(details.x - 8, details.y, 1, details.height), new Color(.1f, .1f, .1f, .5f));
                DrawCatalogDetails(details, catalog);
            }
            else if (_showItemDetails) DrawCatalogDetails(rect, catalog);
            else DrawCatalogGallery(rect);
        }

        private void DrawCatalogGallery(Rect rect)
        {
            _cardName ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            const float rowHeight = 132;
            float width = rect.width - 16;
            int columns = Mathf.Max(1, Mathf.FloorToInt(width / 130));
            float cellWidth = width / columns;
            int rows = Mathf.CeilToInt(_filteredCardIds.Length / (float)columns);
            _galleryScroll = GUI.BeginScrollView(rect, _galleryScroll, new Rect(0, 0, width, rows * rowHeight));
            bool selected = false;
            try
            {
                int first = Mathf.Max(0, Mathf.FloorToInt(_galleryScroll.y / rowHeight)) * columns;
                int last = Mathf.Min(_filteredCardIds.Length, (Mathf.CeilToInt((_galleryScroll.y + rect.height) / rowHeight) + 1) * columns);
                for (int i = first; i < last; i++)
                {
                    string id = _filteredCardIds[i];
                    var card = _cards[id];
                    var cell = new Rect(i % columns * cellWidth + 3, i / columns * rowHeight + 3, cellWidth - 6, rowHeight - 7);
                    bool active = id == _catalogSelectionId;
                    GUI.Box(cell, GUIContent.none, EditorStyles.helpBox);
                    if (_contentIssues.TryGetValue(card.Sku, out string issue))
                        GUI.Label(new Rect(cell.xMax - 22, cell.y + 5, 16, 16), new GUIContent(EditorGUIUtility.IconContent("console.warnicon.sml").image, issue));
                    if (active) EditorGUI.DrawRect(new Rect(cell.x, cell.y, 3, cell.height), Accent);
                    if (GUI.Button(cell, new GUIContent("", card.Sku + "\n" + GrantsFor(card.Sku)), GUIStyle.none))
                    { _catalogSelectionId = id; _showItemDetails = true; _detailScroll = Vector2.zero; selected = true; }
                    DrawAssetPreview(new Rect(cell.center.x - 30, cell.y + 6, 60, 60), card.Sku);
                    GUI.Label(new Rect(cell.x + 6, cell.y + 68, cell.width - 12, 32), card.Title, _cardName);
                    GUI.Label(new Rect(cell.x + 4, cell.y + 101, cell.width - 8, 18), card.Price, EditorStyles.centeredGreyMiniLabel);
                    if (card.ItemIndex < 0) GUI.Label(new Rect(cell.x + 6, cell.y + 4, cell.width - 12, 16), "Shared item", EditorStyles.miniLabel);
                }
            }
            finally { GUI.EndScrollView(); }
            if (_filteredCardIds.Length == 0) GUI.Label(new Rect(rect.x + 12, rect.y + 12, rect.width - 24, 40), "No matching items. Use Add to define an item or offer.", EditorStyles.wordWrappedLabel);
            if (selected) GUIUtility.ExitGUI();
        }

        private void DrawAssetPreview(Rect rect, string sku)
        {
            var asset = PreviewFor(sku);
            if (!asset) { GUI.Label(rect, EditorGUIUtility.IconContent("DefaultAsset Icon"), (_placeholder ??= new GUIStyle { alignment = TextAnchor.MiddleCenter })); return; }
            if (asset is Sprite sprite && sprite.texture && sprite.rect.width > 0 && sprite.rect.height > 0 &&
                sprite.packingRotation != SpritePackingRotation.Any)
            {
                float scale = Mathf.Min(rect.width / sprite.rect.width, rect.height / sprite.rect.height);
                var size = sprite.rect.size * scale;
                var target = new Rect(rect.center - size * .5f, size);
                var padding = UnityEngine.Sprites.DataUtility.GetPadding(sprite);
                target.x += padding.x * scale;
                target.y += padding.w * scale;
                target.width -= (padding.x + padding.z) * scale;
                target.height -= (padding.y + padding.w) * scale;
                var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
                var coordinates = Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w);
                if (sprite.packingRotation is SpritePackingRotation.FlipHorizontal or SpritePackingRotation.Rotate180)
                { coordinates.x += coordinates.width; coordinates.width = -coordinates.width; }
                if (sprite.packingRotation is SpritePackingRotation.FlipVertical or SpritePackingRotation.Rotate180)
                { coordinates.y += coordinates.height; coordinates.height = -coordinates.height; }
                GUI.DrawTextureWithTexCoords(target, sprite.texture, coordinates);
                return;
            }
            var texture = AssetPreview.GetAssetPreview(asset) ?? AssetPreview.GetMiniThumbnail(asset);
            if (texture) GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit);
            if (AssetPreview.IsLoadingAssetPreview(asset.GetEntityId())) Repaint();
        }

        private void DrawCatalogDetails(Rect rect, ShopCatalogDefinition catalog)
        {
            using var area = new GUILayout.AreaScope(rect);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, GUILayout.ExpandHeight(true));
            _catalogFieldsChanged = false;
            float labels = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 130;
            _tree.BeginDraw(false);
            try
            {
                var root = _tree.GetPropertyAtPath("Value");
                if (_catalogSettings)
                {
                    EditorGUILayout.LabelField("Catalog settings", EditorStyles.boldLabel);
                    DrawEditable(root.Children[nameof(ShopCatalogDefinition.Id)]);
                    DrawEditable(root.Children[nameof(ShopCatalogDefinition.Window)]);
                    DrawDeliverySettings();
                    GUILayout.Space(18);
                }
                if (_catalogSelectionId != null && _cards.TryGetValue(_catalogSelectionId, out var card))
                {
                    DrawItemHeading(card);
                    if (_contentIssues.TryGetValue(card.Sku, out string issue)) EditorGUILayout.HelpBox(issue + ". Publication is blocked while this item is offered or granted.", MessageType.Warning);
                    if (card.ItemIndex >= 0)
                    {
                        var item = root.Children[nameof(ShopCatalogDefinition.Items)].Children[card.ItemIndex];
                        DrawEditable(item.Children[nameof(ItemDefinition.USku)]);
                        GUILayout.Space(10);
                        EditorGUILayout.LabelField("Grants", EditorStyles.boldLabel);
                        DrawEditable(item.Children[nameof(ItemDefinition.Grants)], GUIContent.none);
                    }
                    else
                    {
                        EditorGUILayout.LabelField(card.Sku, EditorStyles.miniLabel);
                        EditorGUILayout.LabelField(GrantsFor(card.Sku), EditorStyles.wordWrappedLabel);
                        if (_itemSources.TryGetValue(card.Sku, out string source) && GUILayout.Button("Edit item in " + _entries[source].Title, EditorStyles.linkLabel))
                        { EditorApplication.delayCall += () => { if (this) { Run(() => Select(source)); Repaint(); } }; }
                    }
                    GUILayout.Space(18);
                    DrawItemOffers(root, catalog, card);
                    if (card.ItemIndex >= 0)
                    {
                        GUILayout.Space(16);
                        using (new EditorGUI.DisabledScope(_offersBySku.ContainsKey(card.Sku)))
                            if (GUILayout.Button(new GUIContent("Remove item", "Remove its offers first."), GUILayout.Width(100)))
                                EditCatalog(catalog, () => catalog.Items = catalog.Items.Where((_, index) => index != card.ItemIndex).ToArray());
                    }
                }
                else EditorGUILayout.LabelField("Select an item to edit its grants and offers.", EditorStyles.wordWrappedLabel);
            }
            finally
            {
                _tree.EndDraw();
                EditorGUIUtility.labelWidth = labels;
                EditorGUILayout.EndScrollView();
            }
            if (_catalogFieldsChanged) Changed();
        }

        private void DrawItemHeading(CatalogCard card)
        {
            Rect heading = EditorGUILayout.GetControlRect(false, 106);
            DrawAssetPreview(new Rect(heading.x, heading.y, 96, 96), card.Sku);
            GUI.Label(new Rect(heading.x + 108, heading.y + 12, heading.width - 108, 28), card.Title, _heading);
            GUI.Label(new Rect(heading.x + 108, heading.y + 44, heading.width - 108, 36), card.ItemIndex >= 0 ? "Owned by this catalog" : "Referenced from another catalog", EditorStyles.wordWrappedMiniLabel);
            var asset = NativeItem(card.Sku);
            using (new EditorGUI.DisabledScope(!asset))
                if (GUI.Button(new Rect(heading.x + 108, heading.y + 78, 110, 20), "Inspect asset")) Selection.activeObject = asset;
            GUILayout.Space(8);
        }

        private void DrawItemOffers(InspectorProperty root, ShopCatalogDefinition catalog, CatalogCard card)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Offers for this item", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(card.Sku)))
                    if (GUILayout.Button("Add offer", GUILayout.Width(85))) AddOffer(catalog, card.Sku);
            }
            if (!_offersBySku.TryGetValue(card.Sku, out var indexes))
            { EditorGUILayout.LabelField("No offers in this catalog.", EditorStyles.miniLabel); return; }
            foreach (int index in indexes)
            {
                var offer = catalog.Offers[index];
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(offer.Kind == PurchaseKind.Iap ? "Store purchase" : "Wallet purchase", EditorStyles.miniBoldLabel);
                    if (offer.Kind == PurchaseKind.Iap && GUILayout.Button("Inspect listing", EditorStyles.miniButton, GUILayout.Width(95)))
                        Run(() => InspectListing(offer.CatalogListingId));
                    if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(60)))
                        EditCatalog(catalog, () => catalog.Offers = catalog.Offers.Where((_, i) => i != index).ToArray());
                }
                var property = root.Children[nameof(ShopCatalogDefinition.Offers)].Children[index];
                DrawEditable(property.Children[nameof(OfferDefinition.CatalogListingId)]);
                DrawEditable(property.Children[nameof(OfferDefinition.Kind)]);
                if (offer.Kind == PurchaseKind.Wallet || offer.CoinsPrice != 0 || offer.DiamondsPrice != 0)
                {
                    if (offer.Kind == PurchaseKind.Iap) EditorGUILayout.HelpBox("Store offers must have zero wallet prices.", MessageType.Warning);
                    DrawEditable(property.Children[nameof(OfferDefinition.CoinsPrice)]);
                    DrawEditable(property.Children[nameof(OfferDefinition.DiamondsPrice)]);
                }
                else EditorGUILayout.LabelField("The localized price comes from the native IAP catalog and store.", EditorStyles.wordWrappedMiniLabel);
                DrawEditable(property.Children[nameof(OfferDefinition.Window)]);
            }
        }

        private static void InspectListing(string id)
        {
            var listing = AssetDatabase.LoadMainAssetAtPath(EconomyResources.ListingPath(id));
            if (!listing) throw new InvalidOperationException($"Unity could not import the IAP listing '{id}'.");
            Selection.activeObject = listing;
            EditorGUIUtility.PingObject(listing);
        }

        private void DrawEditable(InspectorProperty property, GUIContent label = null)
        {
            EditorGUI.BeginChangeCheck();
            if (label == null) property.Draw(); else property.Draw(label);
            _catalogFieldsChanged |= EditorGUI.EndChangeCheck();
        }

        private void ShowAddCatalogMenu(ShopCatalogDefinition catalog)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("New item"), false, () => EditCatalog(catalog, () =>
            {
                catalog.Items = catalog.Items.Append(new ItemDefinition()).ToArray();
                _catalogSelectionId = "item:" + (catalog.Items.Length - 1);
                _showItemDetails = true;
            }));
            foreach (string sku in _references.Items.Keys)
            {
                string selected = sku;
                menu.AddItem(new GUIContent("Offer for existing item/" + (NativeItem(sku)?.DisplayName ?? sku) + " (" + sku + ")"), false, () => AddOffer(catalog, selected));
            }
            menu.ShowAsContext();
        }

        private void AddOffer(ShopCatalogDefinition catalog, string sku) => EditCatalog(catalog, () =>
        {
            catalog.Offers = catalog.Offers.Append(new OfferDefinition { USku = sku }).ToArray();
            if (!_cards.Values.Any(card => card.Sku == sku && card.ItemIndex >= 0)) _catalogSelectionId = "reference:" + sku;
            _showItemDetails = true;
        });

        private void EditCatalog(ShopCatalogDefinition catalog, Action edit) => EditorApplication.delayCall += () =>
        {
            if (!this || !ReferenceEquals(_draft?.Value, catalog)) return;
            edit();
            _tree.UpdateTree();
            Changed();
            Repaint();
        };

        private void DrawDeliverySettings()
        {
            _deliverySettings = EditorGUILayout.Foldout(_deliverySettings, "Content delivery", true);
            if (!_deliverySettings) return;
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            EditorGUILayout.LabelField(settings && settings.BuildRemoteCatalog ? "Remote Addressables catalog enabled" : "Local Addressables content; CCD is not active", EditorStyles.wordWrappedMiniLabel);
            using var actions = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("Addressables Groups", GUILayout.Width(145))) EditorApplication.ExecuteMenuItem("Window/Asset Management/Addressables/Groups");
            if (GUILayout.Button("Profiles", GUILayout.Width(70))) EditorApplication.ExecuteMenuItem("Window/Asset Management/Addressables/Profiles");
        }
    }
}
