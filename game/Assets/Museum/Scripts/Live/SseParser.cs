using System.Collections.Generic;
using System.Text;

namespace Museum.Live
{
    /// <summary>One Server-Sent Event: its name (<c>message</c> by default) and its data lines joined by '\n'.</summary>
    public readonly struct SseEvent
    {
        public readonly string Name;
        public readonly string Data;

        public SseEvent(string name, string data)
        {
            Name = name;
            Data = data;
        }
    }

    /// <summary>
    /// Server-Sent Events read from chunks cut anywhere (inside a line, between '\r' and '\n').
    /// Comments (lines starting with ':') and fields other than <c>event</c> and <c>data</c> are skipped.
    /// </summary>
    public class SseParser
    {
        readonly StringBuilder line = new StringBuilder();
        readonly StringBuilder data = new StringBuilder();
        string name;
        bool hasData;
        bool skipLf;

        public IEnumerable<SseEvent> Feed(string chunk)
        {
            var events = new List<SseEvent>();
            foreach (var c in chunk)
            {
                if (skipLf)
                {
                    skipLf = false;
                    if (c == '\n') continue;
                }
                if (c == '\r' || c == '\n')
                {
                    skipLf = c == '\r';
                    EndLine(events);
                }
                else
                {
                    line.Append(c);
                }
            }
            return events;
        }

        void EndLine(List<SseEvent> events)
        {
            var text = line.ToString();
            line.Clear();
            if (text.Length == 0)
            {
                if (hasData) events.Add(new SseEvent(name ?? "message", data.ToString()));
                data.Clear();
                hasData = false;
                name = null;
                return;
            }
            if (text[0] == ':') return;
            var colon = text.IndexOf(':');
            var field = colon < 0 ? text : text.Substring(0, colon);
            var value = colon < 0 ? "" : text.Substring(colon + 1);
            if (value.StartsWith(" ")) value = value.Substring(1);
            if (field == "event") name = value;
            else if (field == "data")
            {
                if (hasData) data.Append('\n');
                data.Append(value);
                hasData = true;
            }
        }
    }
}
