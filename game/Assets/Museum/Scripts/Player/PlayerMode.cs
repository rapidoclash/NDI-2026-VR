using System.Collections.Generic;
using Museum.Sheets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace Museum.Player
{
    /// <summary>
    /// Picks the player at start: the XR rig when an XR loader started (headset or simulator),
    /// the PC player otherwise. Both are saved inactive in the scene.
    /// XR management initializes the loader before the scene loads but starts the display only
    /// after it (in the editor, a few frames later): the loader is what tells at Awake.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PlayerMode : MonoBehaviour
    {
        public enum Mode { Pc, Xr }

        public static Mode Current { get; private set; }

        public PcPlayer Pc;
        public GameObject Xr;
        public Camera XrEye;
        /// <summary>The hand that points at exhibits in XR.</summary>
        public Transform XrPointer;
        /// <summary>The trigger of that hand: opens the sheet pointed at.</summary>
        public InputActionReference XrActivate;
        /// <summary>The other hand, which holds the open sheet in XR.</summary>
        public Transform XrSheetHand;
        public ExhibitInteractor Exhibits;

        void Awake()
        {
            Current = XrStarted() ? Mode.Xr : Mode.Pc;
            var xr = Current == Mode.Xr;
            Xr.SetActive(xr);
            Pc.gameObject.SetActive(!xr);
            Exhibits.Eye = xr ? XrEye : Pc.Eye;
            Exhibits.Pointer = xr ? XrPointer : null;
            Exhibits.XrActivate = xr ? XrActivate : null;
            Exhibits.SheetHand = xr ? XrSheetHand : null;
            Debug.Log($"[museum] player mode: {Current}");
        }

        static bool XrStarted()
        {
            var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                ? XRGeneralSettings.Instance.Manager.activeLoader
                : null;
            if (loader != null && loader.GetLoadedSubsystem<XRDisplaySubsystem>() != null) return true;
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            return displays.Exists(d => d.running);
        }
    }
}
