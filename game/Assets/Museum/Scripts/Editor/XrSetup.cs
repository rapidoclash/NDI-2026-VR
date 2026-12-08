using System.IO;
using Museum.Data;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace Museum.Editor
{
    /// <summary>
    /// Menu Museum/Setup/XR: OpenXR on PC and Android (Meta Quest feature group, Touch controllers),
    /// quality levels PC and Quest, Quest texture caps, lightmap UVs on the room GLBs. Idempotent.
    /// </summary>
    public static class XrSetup
    {
        public const string PcQuality = "PC";
        public const string QuestQuality = "Quest";
        public const int QuestTextureSize = 1024;
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string OpenXRLoader = "UnityEngine.XR.OpenXR.OpenXRLoader";

        [MenuItem("Museum/Setup/XR")]
        public static void Run()
        {
            Loaders(BuildTargetGroup.Standalone);
            Loaders(BuildTargetGroup.Android);
            Features(BuildTargetGroup.Standalone, quest: false);
            Features(BuildTargetGroup.Android, quest: true);
            PlayerSettings.runInBackground = true; // no head-locked view when the Quest menu takes focus
            TeleportLayer();
            QualityLevels();
            CapPictures();
            LightmapUvs();
            XrSamples.ImportStarterAssets();
            AssetDatabase.SaveAssets();
            Debug.Log("[museum] XR setup done");
        }

        static void Loaders(BuildTargetGroup group)
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(XrSettingsPath));
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, XrSettingsPath);
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasManagerSettingsForBuildTarget(group))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            var settings = perTarget.SettingsForBuildTarget(group);
            settings.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(settings.Manager, OpenXRLoader, group);
            EditorUtility.SetDirty(settings);
        }

        static void Features(BuildTargetGroup group, bool quest)
        {
            FeatureHelpers.RefreshFeatures(group);
            var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openxr == null)
            {
                Debug.LogWarning($"[museum] no OpenXR settings for {group}");
                return;
            }
            foreach (var feature in openxr.GetFeatures())
            {
                if (feature is OculusTouchControllerProfile) feature.enabled = true;
                if (quest && feature is MetaQuestFeature) feature.enabled = true;
            }
            if (!quest) openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            EditorUtility.SetDirty(openxr);
        }

        /// <summary>Names interaction layer 31 "Teleport", the one of the starter rig's teleport interactor.</summary>
        static void TeleportLayer()
        {
            const string path = "Assets/XRI/Settings/Resources/InteractionLayerSettings.asset";
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null)
            {
                Debug.LogWarning($"[museum] {path} missing: open the XR rig once so XRI creates it, then re-run");
                return;
            }
            var so = new SerializedObject(asset);
            var names = so.FindProperty("m_LayerNames");
            names.GetArrayElementAtIndex(31).stringValue = "Teleport";
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Levels PC and Quest; Quest halves the room textures (2048 to 1024 px).</summary>
        static void QualityLevels()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
            var so = new SerializedObject(asset);
            var levels = so.FindProperty("m_QualitySettings");
            for (var i = 0; i < levels.arraySize; i++)
            {
                var level = levels.GetArrayElementAtIndex(i);
                var name = level.FindPropertyRelative("name");
                if (name.stringValue == "Mobile") name.stringValue = QuestQuality;
                if (name.stringValue == QuestQuality)
                {
                    level.FindPropertyRelative("globalTextureMipmapLimit").intValue = 1;
                    level.FindPropertyRelative("antiAliasing").intValue = 4;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Item pictures: at most 1024 px on Android, and not halved again by the Quest level.</summary>
        static void CapPictures()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Museum/Resources/Images" }))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                var android = importer.GetPlatformTextureSettings("Android");
                if (android.overridden && android.maxTextureSize <= QuestTextureSize && importer.ignoreMipmapLimit) continue;
                android.overridden = true;
                android.maxTextureSize = QuestTextureSize;
                importer.SetPlatformTextureSettings(android);
                importer.ignoreMipmapLimit = true;
                importer.SaveAndReimport();
            }
        }

        /// <summary>Room GLBs carry one UV set (the baked textures): glTFast adds a lightmap one.</summary>
        static void LightmapUvs()
        {
            foreach (var guid in AssetDatabase.FindAssets("", new[] { SceneBuilder.RoomsFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".glb")) continue;
                var importer = AssetImporter.GetAtPath(path);
                var so = new SerializedObject(importer);
                var uv = so.FindProperty("editorImportSettings.generateSecondaryUVSet");
                if (uv == null) throw new MuseumDataException($"{path}: glTFast import setting generateSecondaryUVSet not found");
                if (uv.boolValue) continue;
                uv.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
            }
        }
    }
}
