using System;
using System.Collections;
using System.Text;
using Museum.Live;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Museum.Guide
{
    /// <summary>
    /// The guide by text: <c>GET /api/guide</c> tells if it is on; a message is sent with the conversation to
    /// <c>POST /api/visits/:code/guide</c> and the streamed answer is added to the conversation as it comes.
    /// </summary>
    public class GuideChat : MonoBehaviour
    {
        public const string Busy = "Guide occupé, réessaie dans un instant";
        public const string Unavailable = "Guide indisponible";

        public VisitSession Session;
        public GuideConversation Conversation = new GuideConversation();

        /// <summary>The server has a guide (checked at start).</summary>
        public bool Available { get; private set; }
        /// <summary>An answer is coming.</summary>
        public bool Answering { get; private set; }
        /// <summary>Tests: called instead of the network.</summary>
        public Action<string> SendOverride;

        /// <summary>An answer that never ends is given up after this long (the server stops at 90 s).</summary>
        public const int TimeoutSeconds = 120;

        public static string MessageFor(long status) => status == 409 || status == 429 ? Busy : Unavailable;

        /// <summary>
        /// The French line to add when an answer's request ends without <c>done</c> or <c>error</c>; null for a clean end.
        /// A 200 cut mid-way (server stopped, link lost) says the connection was cut.
        /// </summary>
        public static string EndMessage(bool ended, long status, bool success) =>
            ended || (status == 200 && success) ? null : status == 200 ? VoiceMessages.Cut : MessageFor(status);

        void Start()
        {
            if (Application.isPlaying) StartCoroutine(CheckAvailable());
        }

        IEnumerator CheckAvailable()
        {
            while (true)
            {
                using (var r = UnityWebRequest.Get($"{Session.Url}/api/guide"))
                {
                    yield return r.SendWebRequest();
                    Available = r.result == UnityWebRequest.Result.Success && (bool?)Parse(r.downloadHandler.text)?["enabled"] == true;
                }
                yield return new WaitForSecondsRealtime(Available ? 60f : 10f);
            }
        }

        public void Send(string text)
        {
            if (Answering || string.IsNullOrWhiteSpace(text)) return;
            Conversation.AddUser(text);
            if (SendOverride != null) { SendOverride(text); return; }
            StartCoroutine(Ask());
        }

        IEnumerator Ask()
        {
            if (Session == null || Session.Code == null || !Available)
            {
                Conversation.Fail(Unavailable);
                yield break;
            }
            Answering = true;
            var ended = false;
            using (var r = new UnityWebRequest($"{Session.Url}/api/visits/{Session.Code}/guide", "POST"))
            {
                var handler = new SseDownloadHandler();
                r.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(Conversation.RequestJson()));
                r.downloadHandler = handler;
                r.SetRequestHeader("Content-Type", "application/json");
                r.timeout = TimeoutSeconds;
                r.SendWebRequest();
                while (!r.isDone)
                {
                    Drain(handler, ref ended);
                    yield return null;
                }
                Drain(handler, ref ended);
                if (!ended)
                {
                    var message = EndMessage(false, r.responseCode, r.result == UnityWebRequest.Result.Success);
                    if (message == null) Conversation.EndGuide();
                    else Conversation.Fail(message);
                    if (r.responseCode == 404) Session.RestartAfterNotFound();
                }
            }
            Answering = false;
        }

        void Drain(SseDownloadHandler handler, ref bool ended)
        {
            while (handler.Events.TryDequeue(out var e))
            {
                if (e.Name == "text") Conversation.AppendGuide((string)Parse(e.Data)?["text"] ?? "");
                else if (e.Name == "done") { Conversation.EndGuide(); ended = true; }
                else if (e.Name == "error") { Conversation.Fail((string)Parse(e.Data)?["message"] ?? Unavailable); ended = true; }
            }
        }

        static JObject Parse(string json)
        {
            try { return JObject.Parse(json); }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }
    }
}
