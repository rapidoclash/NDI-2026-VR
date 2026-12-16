using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Museum.Live;
using UnityEngine;

namespace Museum.Guide
{
    /// <summary>
    /// The spoken guide, push-to-talk (Light tier, docs/voice.md): the socket <c>/api/visits/:code/voice</c> opens on the
    /// first press; a press sends <c>start</c> and the microphone resampled to 24 kHz, the release sends <c>stop</c>.
    /// The transcript and the guide's text go to the shared <see cref="Conversation"/>; its voice is played as it comes.
    /// Socket I/O runs on background tasks; everything else happens on the main thread.
    /// </summary>
    public class VoiceLink : MonoBehaviour
    {
        public enum State { Idle, Listening, Answering }

        public const string NoMicrophone = "Micro introuvable";
        public const string Listening = "À l'écoute…";
        public const string Answering = "Le guide répond…";
        /// <summary>A press keeps at most this much audio (the server's limit).</summary>
        public const float MaxPressSeconds = 30f;
        /// <summary>An answer that never ends frees the button after this long (the server stops at 90 s).</summary>
        public const float AnswerTimeoutSeconds = 95f;
        const float FrameSeconds = 0.02f;
        const float ErrorSeconds = 4f;

        public VisitSession Session;
        public GuideConversation Conversation = new GuideConversation();
        /// <summary>Tests replace the microphone list.</summary>
        public Func<string[]> Devices = () => Microphone.devices;

        public State Current { get; private set; }
        /// <summary>What to show the visitor now (empty when there is nothing to say).</summary>
        public string StatusText { get; private set; } = "";
        public event Action<State> StateChanged;

        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly PcmQueue playback = new PcmQueue();
        readonly object sendLock = new object();
        Task sendChain = Task.CompletedTask;
        ClientWebSocket socket;
        CancellationTokenSource cancel;
        string device;
        AudioClip mic;
        int micRate, micRead;
        float pressedAt, answerSince, statusUntil;
        AudioSource speaker;

        public static string SocketUrl(string serverUrl, string code)
        {
            var ws = serverUrl.StartsWith("https://") ? "wss://" + serverUrl.Substring(8)
                : serverUrl.StartsWith("http://") ? "ws://" + serverUrl.Substring(7) : serverUrl;
            return $"{ws.TrimEnd('/')}/api/visits/{code}/voice";
        }

        void Start()
        {
            if (!Application.isPlaying) return;
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.clip = AudioClip.Create("GuideVoice", Pcm.Rate, 1, Pcm.Rate, true, data => playback.Read(data));
            speaker.loop = true;
            speaker.spatialBlend = 0f;
            speaker.Play();
        }

        void OnDestroy()
        {
            if (mic != null) Microphone.End(device);
            cancel?.Cancel();
            socket?.Dispose();
        }

        public void PressTalk()
        {
            if (Current != State.Idle) return;
            var devices = Devices();
            if (devices == null || devices.Length == 0)
            {
                Say(NoMicrophone, ErrorSeconds);
                return;
            }
            if (Session == null || Session.Code == null)
            {
                Say(GuideChat.Unavailable, ErrorSeconds);
                return;
            }
            device = devices[0];
            Microphone.GetDeviceCaps(device, out var min, out var max);
            micRate = min == 0 && max == 0 ? 48000 : Mathf.Clamp(48000, min, max);
            mic = Microphone.Start(device, true, 2, micRate);
            micRead = 0;
            playback.Clear();
            EnsureSocket();
            SendText(VoiceMessages.Start);
            pressedAt = Time.unscaledTime;
            SetState(State.Listening);
        }

        public void ReleaseTalk()
        {
            if (Current != State.Listening) return;
            PumpMicrophone();
            Microphone.End(device);
            mic = null;
            SendText(VoiceMessages.Stop);
            answerSince = Time.unscaledTime;
            SetState(State.Answering);
        }

        void Update()
        {
            while (mainThread.TryDequeue(out var action)) action();
            if (Current == State.Listening)
            {
                PumpMicrophone();
                if (Time.unscaledTime - pressedAt > MaxPressSeconds) ReleaseTalk();
            }
            else if (Current == State.Answering && Time.unscaledTime - answerSince > AnswerTimeoutSeconds)
            {
                Conversation.Fail(VoiceMessages.Cut);
                SetState(State.Idle);
            }
            if (Current == State.Idle && statusUntil > 0 && Time.unscaledTime > statusUntil)
            {
                StatusText = "";
                statusUntil = 0;
            }
        }

        /// <summary>Sends the microphone's new samples, in 20 ms frames.</summary>
        void PumpMicrophone()
        {
            if (mic == null) return;
            var position = Microphone.GetPosition(device);
            var available = (position - micRead + mic.samples) % mic.samples;
            var frame = (int)(micRate * FrameSeconds);
            while (available >= frame)
            {
                var samples = new float[frame];
                mic.GetData(samples, micRead);
                SendBinary(Pcm.Encode(samples, frame, micRate));
                micRead = (micRead + frame) % mic.samples;
                available -= frame;
            }
        }

        void SetState(State state)
        {
            Current = state;
            Say(state == State.Listening ? Listening : state == State.Answering ? Answering : "", 0);
            StateChanged?.Invoke(state);
        }

        void Say(string text, float seconds)
        {
            StatusText = text;
            statusUntil = seconds > 0 ? Time.unscaledTime + seconds : 0;
        }

        void EnsureSocket()
        {
            if (socket != null && (socket.State == WebSocketState.Open || socket.State == WebSocketState.Connecting)) return;
            socket?.Dispose();
            cancel = new CancellationTokenSource();
            socket = new ClientWebSocket();
            var s = socket;
            var token = cancel.Token;
            var connect = s.ConnectAsync(new Uri(SocketUrl(Session.Url, Session.Code)), token);
            lock (sendLock) sendChain = connect;
            Task.Run(() => Receive(s, connect, token));
        }

        void SendText(string json) => Send(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text);

        void SendBinary(byte[] pcm) => Send(pcm, WebSocketMessageType.Binary);

        /// <summary>Sends in order after the connection (one send at a time, as ClientWebSocket requires).</summary>
        void Send(byte[] data, WebSocketMessageType type)
        {
            var s = socket;
            lock (sendLock)
                sendChain = sendChain.ContinueWith(t =>
                {
                    if (s.State == WebSocketState.Open)
                        s.SendAsync(new ArraySegment<byte>(data), type, true, CancellationToken.None).Wait();
                }, TaskContinuationOptions.ExecuteSynchronously);
        }

        async Task Receive(ClientWebSocket s, Task connect, CancellationToken token)
        {
            var buffer = new byte[64 * 1024];
            var connected = false;
            try
            {
                await connect;
                connected = true;
                while (s.State == WebSocketState.Open)
                {
                    using var message = new MemoryStream();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await s.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                        message.Write(buffer, 0, result.Count);
                    } while (!result.EndOfMessage);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        var code = (int)(s.CloseStatus ?? WebSocketCloseStatus.NormalClosure);
                        mainThread.Enqueue(() => Closed(code));
                        return;
                    }
                    var bytes = message.ToArray();
                    if (result.MessageType == WebSocketMessageType.Binary) playback.Write(Pcm.Decode(bytes, bytes.Length));
                    else
                    {
                        var e = VoiceMessages.Parse(Encoding.UTF8.GetString(bytes));
                        if (e != null) mainThread.Enqueue(() => Handle(e));
                    }
                }
            }
            catch (Exception e) when (!token.IsCancellationRequested)
            {
                Debug.LogWarning($"[museum] voice socket: {e.Message}");
                var code = connected ? 1011 : 4403;   // refused at connection: the voice is off or the server is down
                mainThread.Enqueue(() => Closed(code));
            }
            catch (Exception)
            {
                // closing on purpose
            }
        }

        void Handle(VoiceEvent e)
        {
            switch (e.Type)
            {
                case "transcript" when e.Final && !string.IsNullOrWhiteSpace(e.Text):
                    Conversation.AddUser(e.Text);
                    break;
                case "guide_text":
                    Conversation.AppendGuide(e.Text ?? "");
                    break;
                case "interrupted":
                    playback.Clear();
                    break;
                case "done":
                    Conversation.EndGuide();
                    SetState(State.Idle);
                    break;
                case "error":
                    Conversation.Fail(e.Message ?? GuideChat.Unavailable);
                    SetState(State.Idle);
                    Say(e.Message ?? GuideChat.Unavailable, ErrorSeconds);
                    break;
            }
        }

        void Closed(int code)
        {
            socket = null;
            if (Current == State.Idle) return;   // idle timeout or server restart between two presses: the next press reconnects
            var message = VoiceMessages.CloseMessage(code);
            if (Current != State.Idle) Conversation.Fail(message);
            if (mic != null)
            {
                Microphone.End(device);
                mic = null;
            }
            SetState(State.Idle);
            Say(message, ErrorSeconds);
            if (code == 4404) Session.RestartAfterNotFound();
        }
    }
}
