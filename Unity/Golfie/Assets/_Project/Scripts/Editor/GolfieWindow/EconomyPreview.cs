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
        private GUIStyle _valueStyle;
        private ProgressionDefinition _progression;
        private AnimationCurve _curve;
        private Rect _curveBounds;
        private string _error;
        private long _totalCoins, _totalDiamonds;
        private int _approved, _availableStickers, _duplicateStickers;
        private int _xp, _pickups, _stickers;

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
                    progression.RebuildRankIndex();
                    _progression = progression;
                    int levels = Math.Clamp(progression.Ranks[^1].MinimumLevel + 5, 20, 100);
                    int start = progression.InitialRequirement;
                    int cap = progression.MaximumRequirement;
                    float atCap = 1f + (cap - start) / (float)progression.Growth;
                    if (atCap <= 1) _curve = AnimationCurve.Constant(1, levels, cap);
                    else
                    {
                        _curve = AnimationCurve.Linear(1, start, atCap, cap);
                        if (atCap < levels) _curve.AddKey(new Keyframe(levels, cap));
                    }
                    _curveBounds = new Rect(1, 0, levels - 1, progression.MaximumRequirement * 1.1f);
                }
                else if (value is CourseCatalogDefinition area)
                {
                    _approved = _availableStickers = _duplicateStickers = 0;
                    int assigned = 0;
                    foreach (var course in area.Courses)
                    {
                        if (course == null) continue;
                        _duplicateStickers |= assigned & course.StickerBits;
                        assigned |= course.StickerBits;
                        if (!course.Approved) continue;
                        ++_approved;
                        _availableStickers |= course.StickerBits;
                    }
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

        internal void Draw(object value)
        {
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

        private void DrawCourses(CourseCatalogDefinition catalog)
        {
            EditorGUILayout.LabelField("Leaderboard contributions from approved courses", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                Metric("Approved", $"{_approved} / {catalog.Courses.Length}", Blue);
                Metric("Best stars", (_approved * 3).ToString("N0"), Gold);
                Metric("Unique stickers", WinDefinition.StickerCount(_availableStickers).ToString("N0"), Green);
            }
            if (_duplicateStickers != 0)
                EditorGUILayout.HelpBox("Several courses claim the same sticker. Assign each slot to one course.", MessageType.Error);
            EditorGUILayout.LabelField("Row order sets the map. Keep each course ID and sticker slot stable across releases. Retiring a course preserves earned stars and stickers.", EditorStyles.wordWrappedMiniLabel);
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
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Lifetime XP leaderboard", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{definition.Ranks.Length} shared tiers. The XP column shows the first score in each tier. Save generates xp.lb and publication verifies it before activating progression.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.HelpBox("Change the level for a promotion here. To change how fast players earn XP, edit Win rewards and sticker album.", MessageType.Info);
        }

        private void DrawWins(WinDefinition rewards)
        {
            EditorGUILayout.LabelField("Only confirmed wins add XP. Replays improve the stars board by the difference from the previous best. Each sticker slot counts once.", EditorStyles.wordWrappedLabel);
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
                    GUI.Label(new Rect(row.x, row.y, 65, 28), stars == 1 ? "1 star" : stars + " stars", EditorStyles.boldLabel);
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

        private void Metric(string label, string value, Color color)
        {
            _valueStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, wordWrap = true };
            using var card = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.MinHeight(45), GUILayout.ExpandWidth(true));
            GUILayout.Label(label, EditorStyles.miniLabel);
            GUILayout.Label(value, _valueStyle, GUILayout.MinHeight(22));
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
