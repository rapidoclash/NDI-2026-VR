using System.IO;
using System.Linq;
using Museum.Data;
using Museum.Sheets;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Museum.Editor
{
    /// <summary>
    /// Menu Museum/Setup/Sheet fonts: checks TextMeshPro's essential resources are there and makes
    /// a font asset for each IBM Plex face the game uses (<see cref="SheetFonts"/>), filled with Latin-1,
    /// French typography and every character of the museum texts, plus the shadowed material of the
    /// words over the scene. The atlases are static: re-run it after adding characters to the content
    /// (SheetPanelTests reports any missing glyph).
    /// </summary>
    public static class SheetSetup
    {
        const string FontsFolder = "Assets/Museum/Fonts";
        const string TmpSettings = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        static readonly string[] Faces =
        {
            "IBMPlexSerif-Regular", "IBMPlexSerif-Italic", "IBMPlexSerif-SemiBold",
            "IBMPlexSans-Regular", "IBMPlexSans-SemiBold",
        };
        const string OnSceneFace = "IBMPlexSans-SemiBold";
        const string Typography = "’‘“”«»–—…œŒ€ ";

        [MenuItem("Museum/Setup/Sheet fonts")]
        public static void Run()
        {
            ImportTmpResources();
            var characters = CharacterSet();
            foreach (var face in Faces)
            {
                var path = AssetPath(face);
                if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) != null) AssetDatabase.DeleteAsset(path);
                var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontsFolder}/{face}.ttf")
                           ?? throw new FileNotFoundException($"{face}.ttf missing in {FontsFolder}");
                var asset = TMP_FontAsset.CreateFontAsset(font, 64, 6, GlyphRenderMode.SDFAA, 2048, 2048,
                                                          AtlasPopulationMode.Dynamic, false);
                asset.name = $"{face} SDF";
                if (!asset.TryAddCharacters(characters, out var missing) && !string.IsNullOrEmpty(missing))
                    Debug.LogError($"[museum] {face} has no glyph for: {missing}");
                // Dynamic additions are saved on a later editor frame, which batch mode never
                // reaches: freeze the atlas. Re-run this menu when the content gets new characters.
                asset.atlasPopulationMode = AtlasPopulationMode.Static;
                AssetDatabase.CreateAsset(asset, path);
                foreach (var texture in asset.atlasTextures)
                {
                    texture.name = $"{face} Atlas";
                    AssetDatabase.AddObjectToAsset(texture, asset);
                }
                asset.material.name = $"{face} Material";
                AssetDatabase.AddObjectToAsset(asset.material, asset);
                Debug.Log($"[museum] {face}: {asset.characterTable.Count} characters, " +
                          $"{asset.atlasTextures.Length} atlas");
                EditorUtility.SetDirty(asset);
            }
            // <b> and <i> in rich text use the real faces, not faked ones.
            Link("IBMPlexSerif-Regular", italic: "IBMPlexSerif-Italic", bold: "IBMPlexSerif-SemiBold");
            Link("IBMPlexSans-Regular", italic: null, bold: "IBMPlexSans-SemiBold");
            AssetDatabase.SaveAssets();
            OnSceneMaterial();
            Debug.Log($"[museum] sheet fonts ready ({characters.Length} characters)");
        }

        static void Link(string regular, string italic, string bold)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(regular));
            var table = asset.fontWeightTable;
            if (italic != null) table[4].italicTypeface = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(italic));
            table[7].regularTypeface = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(bold));
            EditorUtility.SetDirty(asset);
        }

        /// <summary>The Sans SemiBold material with a soft underlay: a shadow that reads on any wall.</summary>
        static void OnSceneMaterial()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(OnSceneFace));
            var path = $"{FontsFolder}/{OnSceneFace} OnScene.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            var material = new Material(font.material) { name = $"{OnSceneFace} OnScene" };
            material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.06f, 0.05f, 0.04f, 0.85f));
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.4f);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.5f);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.35f);
            material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.6f);
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
        }

        public static SheetFonts LoadFonts()
        {
            TMP_FontAsset Load(string face) => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(face))
                ?? throw new FileNotFoundException($"{AssetPath(face)} missing: run Museum/Setup/Sheet fonts");
            var onScene = $"{FontsFolder}/{OnSceneFace} OnScene.mat";
            return new SheetFonts
            {
                Serif = Load("IBMPlexSerif-Regular"),
                SerifItalic = Load("IBMPlexSerif-Italic"),
                SerifBold = Load("IBMPlexSerif-SemiBold"),
                Sans = Load("IBMPlexSans-Regular"),
                SansBold = Load(OnSceneFace),
                SansBoldOnScene = AssetDatabase.LoadAssetAtPath<Material>(onScene)
                                  ?? throw new FileNotFoundException($"{onScene} missing: run Museum/Setup/Sheet fonts"),
            };
        }

        static string AssetPath(string face) => $"{FontsFolder}/{face} SDF.asset";

        /// <summary>
        /// TextMeshPro's essential resources (shaders, settings) are committed under
        /// Assets/TextMesh Pro, extracted from the ugui package's "TMP Essential Resources".
        /// </summary>
        static void ImportTmpResources()
        {
            if (!File.Exists(TmpSettings))
                throw new FileNotFoundException("Assets/TextMesh Pro missing: import Window > TextMeshPro > Import TMP Essential Resources");
        }

        /// <summary>Printable Latin-1, French typography and every character of the content.</summary>
        static string CharacterSet()
        {
            var latin1 = Enumerable.Range(0x20, 0x5F).Concat(Enumerable.Range(0xA0, 0x60)).Select(c => (char)c);
            var content = MuseumLoader.LoadFromResources();
            var texts = content.Rooms.SelectMany(r => new[] { r.Name }.Concat(r.Items.SelectMany(i =>
                new[] { i.Title, i.Authors, i.Summary, i.Anecdote, i.Year.ToString() })));
            texts = texts.Append(SheetModel.AnecdoteHeading).Append(ExhibitInteractor.HintText);
            var all = latin1.Concat(Typography).Concat(texts.SelectMany(t => t)).ToArray();
            // Labels are set in capitals: every letter's capital too.
            return new string(all.Concat(all.Select(char.ToUpperInvariant)).Distinct().OrderBy(c => c).ToArray());
        }
    }
}
