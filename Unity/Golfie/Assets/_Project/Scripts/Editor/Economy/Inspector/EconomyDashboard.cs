using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	public sealed class EconomyDashboard : OdinEditorWindow
	{
		[SerializeField] private EconomyConfig config;

		[MenuItem("Window/Golfie/Economy")]
		private static void Open() => Open(Selection.activeObject as EconomyConfig);

		[UnityEditor.Callbacks.OnOpenAsset]
		private static bool OpenAsset(EntityId id, int line)
		{
			if (EditorUtility.EntityIdToObject(id) is not EconomyConfig asset) return false;
			Open(asset);
			return true;
		}

		private static void Open(EconomyConfig asset)
		{
			var window = GetWindow<EconomyDashboard>("Economy");
			if (asset) window.config = asset;
			if (!window.config)
				window.config = EconomyExport.DefaultConfig;
		}

		protected override object GetTarget() => config;

		protected override void OnImGUI()
		{
			config = Toolbar(config, true);
			DefaultLabelWidth = Mathf.Clamp(position.width * .4f, 130, 230);
			if (config) base.OnImGUI();
		}

		internal static EconomyConfig Toolbar(EconomyConfig asset, bool window)
		{
			using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
			{
				if (window)
					asset = (EconomyConfig)EditorGUILayout.ObjectField(asset, typeof(EconomyConfig), false);
				else
				{
					GUILayout.Label("Economy dashboard", EditorStyles.boldLabel);
					GUILayout.FlexibleSpace();
					if (GUILayout.Button("Open window", EditorStyles.toolbarButton))
						Open(asset);
				}

				bool dirty = EditableAssets(asset).Any(target => target && EditorUtility.IsDirty(target));
				using (new EditorGUI.DisabledScope(!dirty))
					if (GUILayout.Button(dirty ? "Save changes" : "Saved", EditorStyles.toolbarButton, GUILayout.Width(88)))
					{
						foreach (var target in EditableAssets(asset))
							if (target) AssetDatabase.SaveAssetIfDirty(target);
					}
			}
			return asset;
		}

		private static IEnumerable<ScriptableObject> EditableAssets(EconomyConfig asset)
		{
			if (!asset) yield break;
			yield return asset;
			var rules = asset.Economy;
			if (rules == null) yield break;
			yield return rules.Undo;
			yield return rules.HoleMagnet;
			yield return rules.Continues;
			yield return rules.Club;
			foreach (var catalog in rules.Shop?.Catalogs ?? Array.Empty<ShopCatalog>())
				yield return catalog;
		}
	}

	[CustomEditor(typeof(EconomyConfig))]
	public sealed class EconomyInspector : OdinEditor
	{
		public override void OnInspectorGUI()
		{
			if (GUIHelper.CurrentWindow is not EconomyDashboard)
				EconomyDashboard.Toolbar((EconomyConfig)target, false);
			Tree.DrawMonoScriptObjectField = false;
			using var layout = new EconomyLayoutScope(Event.current.type);
			Tree.Draw(true);
		}
	}

	internal readonly struct EconomyLayoutScope : IDisposable
	{
		// Odin 4.1's public shake setter writes EditorPrefs. Override only the in-memory
		// duration during repaint so other inspectors keep the user's animation settings.
		private static readonly FieldInfo Shake = typeof(SirenixEditorGUI)
			.GetField("shakingAnimationDuration", BindingFlags.NonPublic | BindingFlags.Static);

		private readonly bool _suppress;
		private readonly object _previous;

		internal EconomyLayoutScope(EventType type)
		{
			_suppress = type == EventType.Repaint && Shake?.FieldType == typeof(float?);
			_previous = _suppress ? Shake.GetValue(null) : null;
			if (_suppress) Shake.SetValue(null, 0f);
			GUIHelper.PushFadeGroupDuration(0f);
			GUIHelper.PushTabPageSlideAnimationDuration(0f);
		}

		public void Dispose()
		{
			GUIHelper.PopTabPageSlideAnimationDuration();
			GUIHelper.PopFadeGroupDuration();
			if (_suppress) Shake.SetValue(null, _previous);
		}
	}
}
