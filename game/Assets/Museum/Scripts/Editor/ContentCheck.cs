using Museum.Data;
using UnityEditor;
using UnityEngine;

namespace Museum.Editor
{
    /// <summary>Menu Museum/Check content: compares the exported room anchors with the museum data.</summary>
    public static class ContentCheck
    {
        [MenuItem("Museum/Check content")]
        public static void Run()
        {
            var problems = AnchorCheck.Problems(MuseumLoader.LoadFromResources(), AnchorsFile.LoadFromAssets());
            foreach (var problem in problems)
                Debug.LogError("[museum] " + problem);
            if (problems.Count == 0)
                Debug.Log("[museum] content ok: every item and node has its anchor");
        }
    }
}
