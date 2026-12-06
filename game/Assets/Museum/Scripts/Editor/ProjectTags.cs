using UnityEditor;
using UnityEngine;

namespace Museum.Editor
{
    /// <summary>Adds the layers and tags the museum needs to ProjectSettings/TagManager.asset.</summary>
    public static class ProjectTags
    {
        const string TagManagerPath = "ProjectSettings/TagManager.asset";

        public static int EnsureLayer(string name)
        {
            var existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(TagManagerPath)[0]);
            var layers = manager.FindProperty("layers");
            for (var i = 6; i < layers.arraySize; i++)
            {
                var layer = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(layer.stringValue)) continue;
                layer.stringValue = name;
                manager.ApplyModifiedPropertiesWithoutUndo();
                return i;
            }
            throw new System.InvalidOperationException($"no free layer for \"{name}\"");
        }

        public static void EnsureTag(string name)
        {
            var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(TagManagerPath)[0]);
            var tags = manager.FindProperty("tags");
            for (var i = 0; i < tags.arraySize; i++)
                if (tags.GetArrayElementAtIndex(i).stringValue == name) return;
            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = name;
            manager.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
