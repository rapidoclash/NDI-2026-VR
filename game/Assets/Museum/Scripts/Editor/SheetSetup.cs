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
    /// a font asset for each weight of Inter, filled with Latin-1, French typography and every
    /// character of the museum texts. The atlases are static: re-run it after adding characters
    /// to the content (SheetPanelTests reports any missing glyph).
    /// </summary>
    public static class SheetSetup
    {
        const string FontsFolder = "Assets/Museum/Fonts";
        const string TmpSettings = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        static readonly string[] Weights = { "Regular", "SemiBold", "Bold" };
        const string Typography = "’‘“”«»–—…œŒ€ ";

        [MenuItem("Museum/Setup/Sheet fonts")]
        public static void Run()
        {
            ImportTmpResources();
            var characters = CharacterSet();
            foreach (var weight in Weights)
            {
                var path = AssetPath(weight);
                if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) != null) AssetDatabase.DeleteAsset(path);
                var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontsFolder}/Inter-{weight}.ttf")
                           ?? throw new FileNotFoundException($"Inter-{weight}.ttf missing in {FontsFolder}");
                var asset = TMP_FontAsset.CreateFontAsset(font, 64, 6, GlyphRenderMode.SDFAA, 2048, 2048,
                                                          AtlasPopulationMode.Dynamic, false);
                asset.name = $"Inter-{weight} SDF";
                if (!asset.TryAddCharacters(characters, out var missing) && !string.IsNullOrEmpty(missing))
                    Debug.LogError($"[museum] Inter-{weight} has no glyph for: {missing}");
                // Dynamic additions are saved on a later editor frame, which batch mode never
                // reaches: freeze the atlas. Re-run this menu when the content gets new characters.
                asset.atlasPopulationMode = AtlasPopulationMode.Static;
                AssetDatabase.CreateAsset(asset, path);
                foreach (var texture in asset.atlasTextures)
                {
                    texture.name = $"Inter-{weight} Atlas";
                    AssetDatabase.AddObjectToAsset(texture, asset);
                }
                asset.material.name = $"Inter-{weight} Material";
                AssetDatabase.AddObjectToAsset(asset.material, asset);
                Debug.Log($"[museum] Inter-{weight}: {asset.characterTable.Count} characters, " +
                          $"{asset.atlasTextures.Length} atlas");
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[museum] sheet fonts ready ({characters.Length} characters)");
        }

        public static SheetFonts LoadFonts()
        {
            TMP_FontAsset Load(string weight) => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath(weight))
                ?? throw new FileNotFoundException($"{AssetPath(weight)} missing: run Museum/Setup/Sheet fonts");
            return new SheetFonts { Regular = Load("Regular"), SemiBold = Load("SemiBold"), Bold = Load("Bold") };
        }

        static string AssetPath(string weight) => $"{FontsFolder}/Inter-{weight} SDF.asset";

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
            return new string(latin1.Concat(Typography).Concat(texts.SelectMany(t => t)).Distinct().OrderBy(c => c).ToArray());
        }
    }
}
