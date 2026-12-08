using UnityEngine;

namespace Museum.Plan
{
    /// <summary>
    /// A black quad just in front of a camera, so the fade shows in a headset as on a screen.
    /// Hidden at <see cref="Alpha"/> 0.
    /// </summary>
    public class ScreenFade : MonoBehaviour
    {
        const float Distance = 0.05f;
        Material material;
        MeshRenderer quad;
        float alpha;

        public float Alpha
        {
            get => alpha;
            set
            {
                alpha = Mathf.Clamp01(value);
                material.color = new Color(0, 0, 0, alpha);
                quad.enabled = alpha > 0;
            }
        }

        public static ScreenFade Create(Camera camera)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Fade";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(camera.transform, false);
            go.transform.localPosition = new Vector3(0, 0, Mathf.Max(Distance, camera.nearClipPlane * 1.5f));
            go.transform.localScale = Vector3.one; // 1 m wide at 5 cm: covers any field of view
            var fade = go.AddComponent<ScreenFade>();
            fade.quad = go.GetComponent<MeshRenderer>();
            fade.quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fade.quad.receiveShadows = false;
            fade.Awake();
            return fade;
        }

        // The material is made at run time: one made in the editor would not be saved with the scene.
        void Awake()
        {
            if (material != null) return;
            quad = GetComponent<MeshRenderer>();
            material = new Material(Shader.Find("Sprites/Default")) { name = "Fade", renderQueue = 5000, hideFlags = HideFlags.DontSave };
            quad.sharedMaterial = material;
            Alpha = 0;
        }
    }
}
