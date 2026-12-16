using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Museum.Live
{
    /// <summary>
    /// The game's visit on the museum server, kept as the site does (docs/server.md, "Visit lifecycle"): the saved code is
    /// checked, else a visit is created; then its event channel is read and its commands are passed on. Network errors
    /// are retried after <see cref="Backoff"/>; a 404 (server restarted, visit expired) starts a new visit.
    /// </summary>
    public class VisitSession : MonoBehaviour
    {
        public const string CodeKey = "museum.visitCode";

        /// <summary>Base URL of the server; <see cref="ServerSettings.Current"/> when empty.</summary>
        public string BaseUrl;

        public string Code { get; private set; }
        /// <summary>True while the event channel is open.</summary>
        public bool Online { get; private set; }

        /// <summary>A guide order from the channel (main thread).</summary>
        public event Action<GuideCommand> Command;
        /// <summary>The channel opened (or reopened): views should be sent again.</summary>
        public event Action Connected;
        /// <summary>The visit code changed (null when forgotten).</summary>
        public event Action<string> CodeChanged;

        UnityWebRequest stream;

        public string Url => string.IsNullOrEmpty(BaseUrl) ? ServerSettings.Current : BaseUrl.TrimEnd('/');

        void Start()
        {
            if (Application.isPlaying) StartCoroutine(Run());
        }

        void OnDestroy() => stream?.Abort();

        /// <summary>The server does not know the visit any more: forget it, a new one is created.</summary>
        public void RestartAfterNotFound()
        {
            PlayerPrefs.DeleteKey(CodeKey);
            Code = null;
            Online = false;
            stream?.Abort();
            CodeChanged?.Invoke(null);
        }

        IEnumerator Run()
        {
            var delay = 0f;
            while (true)
            {
                if (Code == null) yield return GetOrCreate();
                if (Code == null)
                {
                    delay = Backoff.Next(delay);
                    yield return new WaitForSecondsRealtime(delay);
                    continue;
                }
                var code = Code;
                using (stream = UnityWebRequest.Get($"{Url}/api/visits/{code}/events"))
                {
                    var handler = new SseDownloadHandler();
                    stream.downloadHandler = handler;
                    stream.SetRequestHeader("Accept", "text/event-stream");
                    stream.SendWebRequest();
                    while (!stream.isDone)
                    {
                        Drain(handler, ref delay);
                        yield return null;
                    }
                    Drain(handler, ref delay);
                    Online = false;
                    if (stream.responseCode == 404 && Code == code) RestartAfterNotFound();
                }
                stream = null;
                delay = Backoff.Next(delay);
                Debug.Log($"[museum] visit channel closed, retry in {delay} s");
                yield return new WaitForSecondsRealtime(delay);
            }
        }

        void Drain(SseDownloadHandler handler, ref float delay)
        {
            while (handler.Events.TryDequeue(out var e))
            {
                if (e.Name == "ready")
                {
                    Online = true;
                    delay = 0f;
                    Connected?.Invoke();
                }
                else if (e.Name == "command")
                {
                    var command = LiveMessages.ParseCommand(e.Data);
                    if (command != null) Command?.Invoke(command);
                    else Debug.LogWarning($"[museum] unknown command: {e.Data}");
                }
            }
        }

        IEnumerator GetOrCreate()
        {
            var saved = PlayerPrefs.GetString(CodeKey, null);
            if (!string.IsNullOrEmpty(saved))
            {
                using (var check = UnityWebRequest.Get($"{Url}/api/visits/{saved}"))
                {
                    yield return check.SendWebRequest();
                    if (check.result == UnityWebRequest.Result.Success) { SetCode(saved); yield break; }
                    if (check.responseCode != 404) yield break;   // server unreachable: keep the code, retry later
                    PlayerPrefs.DeleteKey(CodeKey);
                }
            }
            using (var create = new UnityWebRequest($"{Url}/api/visits", "POST"))
            {
                create.downloadHandler = new DownloadHandlerBuffer();
                yield return create.SendWebRequest();
                if (create.result != UnityWebRequest.Result.Success) yield break;
                var code = LiveMessages.CreatedCode(create.downloadHandler.text);
                if (code != null) SetCode(code);
            }
        }

        void SetCode(string code)
        {
            Code = code;
            PlayerPrefs.SetString(CodeKey, code);
            PlayerPrefs.Save();
            Debug.Log($"[museum] visit {code}");
            CodeChanged?.Invoke(code);
        }

        /// <summary>Sends <paramref name="json"/> with <paramref name="method"/> to a path of the visit; calls back with the HTTP status (0: no answer).</summary>
        public IEnumerator Send(string method, string path, string json, Action<long> done)
        {
            using (var request = new UnityWebRequest($"{Url}/api/visits/{Code}{path}", method))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                yield return request.SendWebRequest();
                done?.Invoke(request.responseCode);
            }
        }
    }
}
