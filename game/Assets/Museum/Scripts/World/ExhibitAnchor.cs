using UnityEngine;

namespace Museum.World
{
    /// <summary>Top of the plinth of an exhibit (anchor item:&lt;id&gt; of the room GLB).</summary>
    public class ExhibitAnchor : MonoBehaviour
    {
        public string ItemId;
        /// <summary>Horizontal direction from the exhibit towards the visitor.</summary>
        public Vector3 Facing;
    }
}
