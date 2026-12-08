using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Museum.Plan
{
    /// <summary>
    /// One position on the plan: hollow when not visited, filled when visited, larger with a halo where
    /// the player stands. Hover or select names it under the plan; a click chooses it.
    /// </summary>
    public class PlanDotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public const float Radius = 2f, CurrentRadius = 2.8f, HitRadius = 4.5f; // plan units, as on the site

        public string NodeId;
        [SerializeField] Image ring, fill, halo;
        [SerializeField] PlanPanel panel;
        bool visited, current;

        public bool Visited { get => visited; set { visited = value; Refresh(); } }
        public bool Current { get => current; set { current = value; Refresh(); } }

        internal void Setup(string nodeId, PlanPanel owner, Image ringImage, Image fillImage, Image haloImage)
        {
            (NodeId, panel, ring, fill, halo) = (nodeId, owner, ringImage, fillImage, haloImage);
            Refresh();
        }

        void Refresh()
        {
            if (fill == null) return;
            fill.enabled = visited || current;
            halo.enabled = current;
            var size = (current ? CurrentRadius : Radius) * 2 * PlanPanel.UnitsPerPlanUnit;
            ((RectTransform)ring.transform).sizeDelta = Vector2.one * size;
            ((RectTransform)fill.transform).sizeDelta = Vector2.one * size;
        }

        public void OnPointerEnter(PointerEventData eventData) => panel.Hover(NodeId);
        public void OnPointerExit(PointerEventData eventData) => panel.Unhover(NodeId);
        public void OnSelect(BaseEventData eventData) => panel.Hover(NodeId);
        public void OnDeselect(BaseEventData eventData) => panel.Unhover(NodeId);
    }
}
