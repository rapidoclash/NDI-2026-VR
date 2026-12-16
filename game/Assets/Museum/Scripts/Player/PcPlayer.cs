using Museum.Sheets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Museum.Player
{
    /// <summary>
    /// First-person player on PC: walk with WASD (ZQSD on AZERTY, the keys are physical) or the
    /// arrows, run with Shift, look with the mouse. The cursor is locked while playing; Escape
    /// frees it (or first closes an open sheet), a click locks it again.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before ExhibitInteractor, which closes the sheet on Escape
    [RequireComponent(typeof(CharacterController))]
    public class PcPlayer : MonoBehaviour
    {
        public const float Height = 1.75f;
        public const float EyeHeight = 1.6f;
        public const float Radius = 0.25f;
        public const float WalkSpeed = 1.6f;
        public const float RunSpeed = 3f;
        /// <summary>Side of the aiming dot in the middle of the screen, in pixels at 1080p.</summary>
        public const float CrosshairSize = 6f;
        const float Gravity = 9.81f;
        const float MaxPitch = 85f;

        public InputActionAsset Actions;
        public Camera Eye;
        /// <summary>Optional: Escape closes its open sheet before freeing the cursor.</summary>
        public ExhibitInteractor Exhibits;
        [Tooltip("Degrees per pixel of mouse movement")]
        public float LookSensitivity = 0.08f;
        /// <summary>The dot in the middle of the screen: what the player aims at (exhibits, lever).</summary>
        public GameObject Crosshair;
        /// <summary>No look, no walking, no cursor capture: something on screen (the plan) has the mouse.</summary>
        public bool Frozen;

        CharacterController body;
        InputAction move, look, run, free, capture;
        float pitch, fallSpeed;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            var map = Actions.FindActionMap("Player", true);
            move = map.FindAction("Move", true);
            look = map.FindAction("Look", true);
            run = map.FindAction("Run", true);
            free = map.FindAction("FreeCursor", true);
            capture = map.FindAction("CaptureCursor", true);
        }

        void OnEnable()
        {
            Actions.FindActionMap("Player", true).Enable();
            LockCursor(true);
        }

        void OnDisable()
        {
            Actions.FindActionMap("Player", true).Disable();
            LockCursor(false);
        }

        void Update()
        {
            if (Crosshair != null) Crosshair.SetActive(!Frozen);
            if (Frozen) return;
            var locked = Cursor.lockState == CursorLockMode.Locked;
            if (free.WasPressedThisFrame() && locked && !SheetOpen()) LockCursor(false);
            else if (capture.WasPressedThisFrame() && !locked) LockCursor(true);

            if (Cursor.lockState == CursorLockMode.Locked) Look(look.ReadValue<Vector2>());
            Walk(move.ReadValue<Vector2>(), run.IsPressed());
        }

        /// <summary>Puts the player at <paramref name="pose"/> (feet), level view; the body is moved, not walked.</summary>
        public void Teleport(Pose pose)
        {
            if (body == null) body = GetComponent<CharacterController>();
            var was = body.enabled;
            body.enabled = false;
            transform.SetPositionAndRotation(pose.position, Quaternion.Euler(0, pose.rotation.eulerAngles.y, 0));
            pitch = 0;
            fallSpeed = 0;
            if (Eye != null) Eye.transform.localRotation = Quaternion.identity;
            body.enabled = was;
        }

        bool SheetOpen() => Exhibits != null && Exhibits.Panel != null && Exhibits.Panel.ShownItemId != null;

        void Look(Vector2 delta)
        {
            transform.Rotate(0, delta.x * LookSensitivity, 0, Space.World);
            pitch = Mathf.Clamp(pitch - delta.y * LookSensitivity, -MaxPitch, MaxPitch);
            Eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
        }

        void Walk(Vector2 input, bool running)
        {
            var speed = running ? RunSpeed : WalkSpeed;
            var direction = transform.right * input.x + transform.forward * input.y;
            var velocity = Vector3.ClampMagnitude(direction, 1f) * speed;
            fallSpeed = body.isGrounded ? 1f : fallSpeed + Gravity * Time.deltaTime; // 1 m/s keeps it grounded
            velocity.y = -fallSpeed;
            body.Move(velocity * Time.deltaTime);
        }

        static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        /// <summary>Builds the player (body, camera at eye height), standing at <paramref name="pose"/>.</summary>
        public static PcPlayer Create(Pose pose, InputActionAsset actions)
        {
            var go = new GameObject("PcPlayer");
            go.SetActive(false); // Awake needs the fields set first
            go.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var body = go.AddComponent<CharacterController>();
            body.height = Height;
            body.radius = Radius;
            body.center = new Vector3(0, Height / 2, 0);
            body.stepOffset = 0.3f;
            body.skinWidth = 0.02f;

            var eye = new GameObject("Eye", typeof(Camera), typeof(AudioListener));
            eye.tag = "MainCamera";
            eye.transform.SetParent(go.transform, false);
            eye.transform.localPosition = new Vector3(0, EyeHeight, 0);
            var camera = eye.GetComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 70f;

            var player = go.AddComponent<PcPlayer>();
            player.Actions = actions;
            player.Eye = camera;
            player.Crosshair = CreateCrosshair(go.transform);
            go.SetActive(true);
            return player;
        }

        /// <summary>Screen overlay with a small white dot, outlined in black, in the middle of the view.</summary>
        static GameObject CreateCrosshair(Transform parent)
        {
            var go = new GameObject("Crosshair", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var dot = new GameObject("Dot", typeof(RectTransform)).AddComponent<Image>();
            dot.transform.SetParent(go.transform, false);
            dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            dot.rectTransform.sizeDelta = new Vector2(CrosshairSize, CrosshairSize);
            dot.color = new Color(1f, 1f, 1f, 0.9f);
            dot.raycastTarget = false;
            var outline = dot.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.7f);
            outline.effectDistance = new Vector2(1.5f, 1.5f);
            return go;
        }
    }
}
