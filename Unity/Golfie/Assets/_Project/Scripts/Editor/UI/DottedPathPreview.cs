using UnityEditor;
using UnityEngine;

namespace Golfie.UI.Editor
{
    /// <summary>
    /// Refreshes map paths when a designer moves a point or edits its source prefab.
    /// The graphic already handles changes to its own serialized properties.
    /// </summary>
    internal static class DottedPathPreview
    {
        [InitializeOnLoadMethod]
        private static void Register() => ObjectChangeEvents.changesPublished += OnChanges;

        private static void OnChanges(ref ObjectChangeEventStream changes)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < changes.length; i++)
            {
                switch (changes.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        changes.GetChangeGameObjectOrComponentPropertiesEvent(i, out var edit);
                        if (EditorUtility.EntityIdToObject(edit.entityId) is RectTransform rect)
                            Refresh(rect);
                        break;
                    case ObjectChangeKind.UpdatePrefabInstances:
                        changes.GetUpdatePrefabInstancesEvent(i, out var update);
                        foreach (var id in update.entityIds)
                            if (EditorUtility.EntityIdToObject(id) is GameObject instance)
                                Refresh(instance.transform);
                        break;
                }
            }
        }

        private static void Refresh(Transform changed)
        {
            var map = changed.GetComponentInParent<CourseMap>();
            if (!map) return;
            foreach (var path in map.GetComponentsInChildren<DottedPath>())
                if (DependsOn(path, changed)) path.SetVerticesDirty();
        }

        private static bool DependsOn(DottedPath path, Transform changed)
        {
            if (path.transform.IsChildOf(changed)) return true;
            using var serialized = new SerializedObject(path);
            // Include the start and all arc endpoints without mirroring the path's serialized layout.
            using var property = serialized.GetIterator();
            while (property.NextVisible(true))
                if (property.propertyType == SerializedPropertyType.ObjectReference &&
                    property.objectReferenceValue is RectTransform point && point.IsChildOf(changed)) return true;
            return false;
        }
    }
}
