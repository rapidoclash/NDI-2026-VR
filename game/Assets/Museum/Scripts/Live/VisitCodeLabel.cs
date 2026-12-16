using TMPro;
using UnityEngine;

namespace Museum.Live
{
    /// <summary>
    /// A label that shows the visit code of <see cref="Session"/>: it follows the session (server down, then up; a new
    /// visit after a 404) and rewrites its text only when something changed.
    /// </summary>
    public class VisitCodeLabel : MonoBehaviour
    {
        public enum Style { Chip, Panel }

        public VisitSession Session;
        public TMP_Text Label;
        public Style Kind;
        /// <summary>Optional: the label turns to face it (a label on a controller, in XR).</summary>
        public Transform Head;

        bool shown, online;
        string code, url;

        void Update()
        {
            if (Session != null) Refresh(Session.Online, Session.Code, Session.Url);
        }

        void LateUpdate()
        {
            if (Head != null)
                transform.rotation = Quaternion.LookRotation(transform.position - Head.position, Vector3.up);
        }

        /// <summary>Shows the code for this state; returns whether the text was rewritten.</summary>
        public bool Refresh(bool isOnline, string visitCode, string serverUrl)
        {
            if (shown && isOnline == online && visitCode == code && serverUrl == url) return false;
            shown = true;
            online = isOnline;
            code = visitCode;
            url = serverUrl;
            Label.text = Kind == Style.Panel ? VisitCodeText.Panel(online, code, url) : VisitCodeText.Chip(online, code);
            return true;
        }
    }
}
