using System.Collections.Concurrent;
using System.Text;
using UnityEngine.Networking;

namespace Museum.Live
{
    /// <summary>A streamed download read as Server-Sent Events; events are queued for the main thread.</summary>
    public class SseDownloadHandler : DownloadHandlerScript
    {
        readonly SseParser parser = new SseParser();
        readonly Decoder utf8 = Encoding.UTF8.GetDecoder();
        public readonly ConcurrentQueue<SseEvent> Events = new ConcurrentQueue<SseEvent>();

        public SseDownloadHandler() : base(new byte[4096]) { }

        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            if (data == null || dataLength <= 0) return true;
            var chars = new char[utf8.GetCharCount(data, 0, dataLength)];
            utf8.GetChars(data, 0, dataLength, chars, 0);
            foreach (var e in parser.Feed(new string(chars))) Events.Enqueue(e);
            return true;
        }
    }
}
