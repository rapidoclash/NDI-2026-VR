using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Museum.Guide
{
    /// <summary>A text frame of the voice socket (docs/voice.md, "Voice protocol").</summary>
    public class VoiceEvent
    {
        public string Type;
        /// <summary><c>transcript</c> / <c>guide_text</c> text, or the <c>thinking</c> phrase.</summary>
        public string Text;
        public bool Final;
        public bool Speaking;
        public string Message;
    }

    public static class VoiceMessages
    {
        public const string Start = "{\"type\":\"start\"}";
        public const string Stop = "{\"type\":\"stop\"}";
        public const string Cut = "La connexion au guide a été coupée";

        /// <summary>The event of a text frame; null for malformed JSON.</summary>
        public static VoiceEvent Parse(string json)
        {
            JObject o;
            try { o = JObject.Parse(json); }
            catch (JsonException) { return null; }
            return new VoiceEvent
            {
                Type = (string)o["type"],
                Text = (string)o["text"] ?? (string)o["phrase"],
                Final = (bool?)o["final"] ?? false,
                Speaking = (bool?)o["speaking"] ?? false,
                Message = (string)o["message"],
            };
        }

        /// <summary>What to tell the visitor when the server closes the socket with <paramref name="code"/>.</summary>
        public static string CloseMessage(int code) => code switch
        {
            4403 or 4404 => GuideChat.Unavailable,
            4409 or 4429 => GuideChat.Busy,
            _ => Cut,
        };
    }
}
