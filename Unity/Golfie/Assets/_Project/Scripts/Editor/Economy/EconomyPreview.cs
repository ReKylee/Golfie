using System;
using Golfie.Contracts;
using UnityEditor;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    // Scenario inputs and charts are transient views of the edited definition.
    internal sealed class EconomyPreview
    {
        internal static readonly Color Gold = new(.92f, .68f, .26f);
        internal static readonly Color Blue = new(.37f, .67f, .93f);
        private static readonly Color Green = new(.32f, .76f, .64f);
        private static GUIStyle _valueStyle;
        private ProgressionDefinition _progression;
        private AnimationCurve _curve;
        private Rect _curveBounds;
        private string _error;
        private long _totalCoins, _totalDiamonds;
        private int _xp, _pickups, _stickers;
        private float _width;

        internal void Refresh(object value)
        {
            _error = null;
            _progression = null;
            _curve = null;
            _totalCoins = _totalDiamonds = 0;
            try
            {
                if (value is ProgressionDefinition progression && progression.Ranks?.Length > 0)
                {
                    EconomyResources.ValidateProgression(progression);
                    _progression = progression;
                    int levels = Math.Clamp(progression.Ranks[^1].MinimumLevel + 5, 20, 100);
                    var points = new Keyframe[levels];
                    long total = 0;
                    for (int i = 0; i < levels; i++)
                    {
                        var progress = _progression.Evaluate(total);
                        points[i] = new Keyframe(i + 1, progress.XpForNextLevel);
                        total += progress.XpForNextLevel;
                    }
                    _curve = new AnimationCurve(points);
                    _curveBounds = new Rect(1, 0, levels - 1, progression.MaximumRequirement * 1.1f);
                }
                else if (value is ClubDefinition club && club.Tiers?.Length > 0)
                {
                    var points = new Keyframe[Math.Min(100, club.Tiers.Length)];
                    int maxPrice = 1;
                    for (int i = 0; i < club.Tiers.Length; i++)
                    {
                        _totalCoins += club.Tiers[i].CoinsPrice;
                        maxPrice = Math.Max(maxPrice, club.Tiers[i].CoinsPrice);
                        if (i < points.Length) points[i] = new Keyframe(i, club.Tiers[i].CoinsPrice);
                    }
                    _curve = new AnimationCurve(points);
                    _curveBounds = new Rect(0, 0, Math.Max(1, points.Length - 1), maxPrice * 1.1f);
                }
                else if (value is RewardDefinition[] gifts)
                    foreach (var gift in gifts) { _totalCoins += gift.Coins; _totalDiamonds += gift.Diamonds; }
            }
            catch (ArgumentException error) { _error = error.Message; }
        }

        internal void Draw(object value, float width)
        {
            _width = width;
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Warning);
            switch (value)
            {
                case ProgressionDefinition progression: DrawProgression(progression); break;
                case WinDefinition wins: DrawWins(wins); break;
                case RewardDefinition[] gifts: DrawGifts(gifts); break;
                case ClubDefinition club: DrawClub(club); break;
                case CourseCatalogDefinition catalog:
                    DrawCourses(catalog);
                    break;
            }
            GUILayout.Space(10);
        }

        private static void DrawCourses(CourseCatalogDefinition catalog)
        {
            int approved = 0, count = catalog.Courses?.Length ?? 0;
            if (catalog.Courses != null)
                foreach (var course in catalog.Courses)
                    if (course?.Approved == true) approved++;
            using (new EditorGUILayout.HorizontalScope())
            {
                Metric("Area", catalog.Id, Blue);
                Metric("Courses", count.ToString("N0"), Gold);
                Metric("Approved for rewards", approved + " / " + count, Green);
            }
            EditorGUILayout.HelpBox("The row order controls this area's map. Prerequisites use stable course IDs and may reference another area. Only approved courses can grant trusted rewards.", MessageType.Info);
        }

        private void DrawProgression(ProgressionDefinition definition)
        {
            if (_progression == null) return;
            EditorGUILayout.LabelField("XP required for the next level", EditorStyles.boldLabel);
            DrawCurve(Blue);
            _xp = Math.Max(0, EditorGUILayout.IntField(new GUIContent("Total XP preview", "Preview only. This does not change player data or configuration."), _xp));
            var progress = _progression.Evaluate(_xp);
            var badge = progress.Rank.BadgeColor;
            using (new EditorGUILayout.HorizontalScope())
            {
                Metric("Level", progress.Level.ToString("N0"), Blue);
                Metric("Rank", progress.Rank.Title, new Color(badge.R, badge.G, badge.B, badge.A));
                Metric("XP into level", progress.XpIntoLevel.ToString("N0") + " / " + progress.XpForNextLevel.ToString("N0"), Green);
            }
            int count = Math.Min(20, definition.Ranks.Length);
            int columns = Mathf.Clamp(Mathf.FloorToInt(_width / 150), 1, 5);
            var rankArea = EditorGUILayout.GetControlRect(false, 34 * Mathf.CeilToInt(count / (float)columns));
            for (int i = 0; i < count; i++)
            {
                var rank = definition.Ranks[i];
                var color = rank.BadgeColor;
                float width = rankArea.width / columns;
                var cell = new Rect(rankArea.x + i % columns * width, rankArea.y + i / columns * 34, width - 6, 29);
                EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 4), new Color(color.R, color.G, color.B, color.A));
                cell.y += 6;
                GUI.Label(cell, new GUIContent("Lv " + rank.MinimumLevel + "  " + rank.Title, rank.Id), EditorStyles.miniLabel);
            }
            if (count < definition.Ranks.Length) EditorGUILayout.LabelField("The first 20 ranks are shown here; the table contains every rank.", EditorStyles.miniLabel);
        }

        private void DrawWins(WinDefinition rewards)
        {
            EditorGUILayout.LabelField("Payout scenario", EditorStyles.boldLabel);
            _pickups = Math.Max(0, EditorGUILayout.IntField("Coin pickups", _pickups));
            _stickers = Math.Clamp(EditorGUILayout.IntField("New stickers", _stickers), 0, Math.Max(0, rewards.StickerSlots));
            EditorGUILayout.LabelField("Preview inputs are not saved. Eligibility and approval are still checked by Cloud Code.", EditorStyles.wordWrappedMiniLabel);
            try
            {
                int maxCoins = Math.Max(1, rewards.CoinsFor(3, _pickups));
                int maxXp = Math.Max(1, rewards.XpFor(3, true, _stickers));
                var header = EditorGUILayout.GetControlRect(false, 20);
                float width = (header.width - 70) / 3;
                GUI.Label(new Rect(header.x + 70, header.y, width, 20), "Coins", EditorStyles.miniBoldLabel);
                GUI.Label(new Rect(header.x + 70 + width, header.y, width, 20), "First clear XP", EditorStyles.miniBoldLabel);
                GUI.Label(new Rect(header.x + 70 + width * 2, header.y, width, 20), "Replay XP", EditorStyles.miniBoldLabel);
                for (int stars = 1; stars <= 3; stars++)
                {
                    var row = EditorGUILayout.GetControlRect(false, 28);
                    GUI.Label(new Rect(row.x, row.y, 65, 28), stars + " stars", EditorStyles.boldLabel);
                    Bar(new Rect(row.x + 70, row.y, width - 5, 25), rewards.CoinsFor(stars, _pickups), maxCoins, Gold);
                    Bar(new Rect(row.x + 70 + width, row.y, width - 5, 25), rewards.XpFor(stars, true, _stickers), maxXp, Blue);
                    Bar(new Rect(row.x + 70 + width * 2, row.y, width - 5, 25), rewards.XpFor(stars, false, _stickers), maxXp, Green);
                }
            }
            catch (Exception error) when (error is ArgumentException or OverflowException)
            { EditorGUILayout.HelpBox(error.Message, MessageType.Warning); }
        }

        private void DrawClub(ClubDefinition club)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Metric("All upgrades", _totalCoins.ToString("N0") + " Coins", Gold);
                Metric("Portal / wind / gold tiers", club.PortalTier + " / " + club.WindFieldTier + " / " + club.GoldTier, Green);
            }
            EditorGUILayout.LabelField("Coins per tier (base tier is 0)", EditorStyles.boldLabel);
            DrawCurve(Gold);
        }

        private void DrawGifts(RewardDefinition[] gifts)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Metric("Full cycle / Coins", _totalCoins.ToString("N0"), Gold);
                Metric("Full cycle / Diamonds", _totalDiamonds.ToString("N0"), Blue);
            }
            if (gifts.Length == 0) return;
            int count = Math.Min(31, gifts.Length), max = 1;
            for (int i = 0; i < count; i++) max = Math.Max(max, gifts[i].Coins);
            var area = EditorGUILayout.GetControlRect(false, 100);
            float width = area.width / count;
            for (int i = 0; i < count; i++)
            {
                float height = 68f * gifts[i].Coins / max;
                var bar = new Rect(area.x + i * width + 3, area.y + 70 - height, width - 6, height);
                EditorGUI.DrawRect(bar, Gold * new Color(1, 1, 1, .55f));
                GUI.Label(new Rect(bar.x, area.y + 73, width - 6, 24), new GUIContent("Day " + (i + 1), gifts[i].Coins + " Coins / " + gifts[i].Diamonds + " Diamonds"), EditorStyles.centeredGreyMiniLabel);
            }
        }

        private void DrawCurve(Color color)
        {
            if (_curve == null) return;
            using (new EditorGUI.DisabledScope(true))
                EditorGUI.CurveField(EditorGUILayout.GetControlRect(false, 110), GUIContent.none, _curve, color, _curveBounds);
        }

        internal static void Metric(string label, string value, Color color)
        {
            _valueStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, wordWrap = true };
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.MinHeight(45));
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
            EditorGUILayout.LabelField(value, _valueStyle, GUILayout.MinHeight(22));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(card.rect.x, card.rect.y, card.rect.width, 3), color);
        }

        private static void Bar(Rect rect, int value, int max, Color color)
        {
            EditorGUI.DrawRect(rect, new Color(.5f, .5f, .5f, .1f));
            color.a = .35f;
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value / (float)max), rect.height), color);
            GUI.Label(rect, " " + value.ToString("N0"), EditorStyles.boldLabel);
        }
    }
}
