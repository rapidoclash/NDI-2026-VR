using System;
using System.Collections.Generic;
using System.Linq;
using Museum.Data;
using UnityEngine;

namespace Museum.Plan
{
    /// <summary>
    /// Positions the player has stood on, kept between sessions in <see cref="PlayerPrefs"/> (as the
    /// site keeps them in the browser). Ids no longer in the data are dropped on load.
    /// </summary>
    public class VisitedNodes
    {
        public const string Key = "museum.visitedNodes";

        readonly MuseumContent content;
        readonly HashSet<string> ids;

        public event Action<string> Added;
        public IReadOnlyCollection<string> All => ids;

        public VisitedNodes(MuseumContent content)
        {
            this.content = content;
            ids = new HashSet<string>(PlayerPrefs.GetString(Key, "")
                .Split(',')
                .Select(s => s.Trim())
                .Where(s => content.GetNode(s) != null));
        }

        public bool Contains(string nodeId) => nodeId != null && ids.Contains(nodeId);

        /// <summary>Marks a position visited and saves; true when it was not yet. Unknown ids are ignored.</summary>
        public bool Add(string nodeId)
        {
            if (content.GetNode(nodeId) == null || !ids.Add(nodeId)) return false;
            PlayerPrefs.SetString(Key, string.Join(",", ids));
            PlayerPrefs.Save();
            Added?.Invoke(nodeId);
            return true;
        }

        public static void Clear()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
    }
}
