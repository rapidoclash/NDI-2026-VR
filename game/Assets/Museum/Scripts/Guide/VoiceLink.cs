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
        const float FrameSeconds = 0.02f;
        const float ErrorSeconds = 4f;

        public VisitSession Session;
        public GuideConversation Conversation = new GuideConversation();
        /// <summary>Tests replace the microphone list.</summary>
        public Func<string[]> Devices = () => Microphone.devices;

        public State Current => turn.State;
        /// <summary>What to show the visitor now (empty when there is nothing to say).</summary>
        public string StatusText { get; private set; } = "";
        public event Action<State> StateChanged;

        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly PcmQueue playback = new PcmQueue();
        readonly VoiceTurn turn = new VoiceTurn();
        SendQueue sends;
        ClientWebSocket socket;
        CancellationTokenSource cancel;
        string device;
        AudioClip mic;
        int micRate, micRead;
        float pressedAt, statusUntil;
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
            sends?.Dispose();
            socket?.Dispose();
        }

        public void PressTalk()
        {
            if (turn.State != State.Idle) return;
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
            turn.Press();
            Changed();
        }

        public void ReleaseTalk()
        {
            if (Current != State.Listening) return;
            PumpMicrophone();
            Microphone.End(device);
            mic = null;
            SendText(VoiceMessages.Stop);
            turn.Release(Time.unscaledTime);
            Changed();
        }

        void Update()
        {
            while (mainThread.TryDequeue(out var action)) action();
            if (Current == State.Listening)
            {
                PumpMicrophone();
                if (Time.unscaledTime - pressedAt > MaxPressSeconds) ReleaseTalk();
            }
            else if (turn.Tick(Time.unscaledTime) is string late)
            {
                Conversation.Fail(late);
                Changed();
                Say(late, ErrorSeconds);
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

        void Changed()
        {
            var state = turn.State;
            Say(state == State.Listening ? Listening : state == State.Answering ? Answering : "", 0);
            StateChanged?.Invoke(state);
        }

        void EndTurn()
        {
            turn.End();
            Changed();
        }

        void Say(string text, float seconds)
        {
            StatusText = text;
            statusUntil = seconds > 0 ? Time.unscaledTime + seconds : 0;
        }

        void EnsureSocket()
        {
            if (socket != null && (socket.State == WebSocketState.Open || socket.State == WebSocketState.Connecting)) return;
            sends?.Dispose();
            socket?.Dispose();
            cancel = new CancellationTokenSource();
            var s = socket = new ClientWebSocket();
            var token = cancel.Token;
            var connect = s.ConnectAsync(new Uri(SocketUrl(Session.Url, Session.Code)), token);
            sends = new SendQueue(async (data, text) =>
            {
                await connect;
                if (s.State == WebSocketState.Open)
                    await s.SendAsync(new ArraySegment<byte>(data), text ? WebSocketMessageType.Text : WebSocketMessageType.Binary, true, token);
            });
            Task.Run(() => Receive(s, connect, token));
        }

        void SendText(string json) => sends.Enqueue(Encoding.UTF8.GetBytes(json), true);

        void SendBinary(byte[] pcm) => sends.Enqueue(pcm, false);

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
                        // Answer the close so the server frees the visit's voice slot at once (else 4409 on the next press).
                        try { await s.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); }
                        catch (Exception) { }
                        mainThread.Enqueue(() => Closed(s, code));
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
                mainThread.Enqueue(() => Closed(s, code));
            }
            catch (Exception)
            {
                // closing on purpose
            }
        }

        void Handle(VoiceEvent e)
        {
            if (!turn.Accepts(e.Type)) return;   // a late event of a turn already given up
            switch (e.Type)
            {
                case "transcript" when e.Final && !string.IsNullOrWhiteSpace(e.Text):
                    Conversation.AddUser(e.Text);
                    turn.Heard(Time.unscaledTime);
                    break;
                case "guide_text":
                    Conversation.AppendGuide(e.Text ?? "");
                    break;
                case "interrupted":
                    playback.Clear();
                    break;
                case "done":
                    Conversation.EndGuide();
                    EndTurn();
                    break;
                case "error":
                    Conversation.Fail(e.Message ?? GuideChat.Unavailable);
                    EndTurn();
                    Say(e.Message ?? GuideChat.Unavailable, ErrorSeconds);
                    break;
            }
        }

        void Closed(ClientWebSocket closed, int code)
        {
            closed.Dispose();
            if (closed != socket) return;   // an older socket: the current one is not concerned
            socket = null;
            if (Current == State.Idle) return;   // idle timeout or server restart between two presses: the next press reconnects
            var message = VoiceMessages.CloseMessage(code);
            if (Current != State.Idle) Conversation.Fail(message);
            if (mic != null)
            {
                Microphone.End(device);
                mic = null;
            }
            EndTurn();
            Say(message, ErrorSeconds);
            if (code == 4404) Session.RestartAfterNotFound();
        }
    }
}
