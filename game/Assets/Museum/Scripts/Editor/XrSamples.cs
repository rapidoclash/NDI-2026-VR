using System.Linq;
using UnityEditor.PackageManager.UI;
using UnityEngine;

namespace Museum.Editor
{
    /// <summary>Imports the XR Interaction Toolkit Starter Assets (XR rig, input actions) into Assets/Samples.</summary>
    public static class XrSamples
    {
        public const string Package = "com.unity.xr.interaction.toolkit";

        public static void ImportStarterAssets()
        {
            var sample = Sample.FindByPackage(Package, null).First(s => s.displayName == "Starter Assets");
            if (!sample.isImported) sample.Import(Sample.ImportOptions.HideImportWindow);
            Debug.Log($"[museum] starter assets at {sample.importPath}");
        }
    }
}
