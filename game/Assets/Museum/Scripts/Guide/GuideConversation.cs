using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Museum.Guide
{
    /// <summary>A line of the conversation: the visitor's, the guide's, or an error shown to the visitor (never sent).</summary>
    public class GuideLine
    {
        public bool FromUser;
        public string Text;
        public bool Error;
    }

    /// <summary>
    /// The conversation with the guide, shared by the chat and the voice, kept for the session only. The request holds
    /// the last <see cref="MaxSent"/> lines as the site sends them; a visitor's message is cut at <see cref="MaxUserChars"/>.
    /// </summary>
    public class GuideConversation
    {
        public const int MaxSent = 20, MaxUserChars = 1000;

        readonly List<GuideLine> lines = new List<GuideLine>();
        GuideLine open;

        public IReadOnlyList<GuideLine> Lines => lines;
        public event Action Changed;

        public void AddUser(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length > MaxUserChars) text = text.Substring(0, MaxUserChars);
            open = null;
            lines.Add(new GuideLine { FromUser = true, Text = text });
            Changed?.Invoke();
        }

        /// <summary>Adds a piece of the guide's answer to its open line (opened if needed).</summary>
        public void AppendGuide(string piece)
        {
            if (open == null) lines.Add(open = new GuideLine { Text = "" });
            open.Text += piece;
            Changed?.Invoke();
        }

        public void EndGuide()
        {
            open = null;
            Changed?.Invoke();
        }

        public void Fail(string frenchMessage)
        {
            open = null;
            lines.Add(new GuideLine { Text = frenchMessage, Error = true });
            Changed?.Invoke();
        }

        /// <summary>Body of <c>POST /api/visits/:code/guide</c>.</summary>
        public string RequestJson()
        {
            var sent = lines.Where(l => !l.Error && l.Text.Length > 0).ToList();
            var last = sent.Skip(Math.Max(0, sent.Count - MaxSent))
                .Select(l => new { role = l.FromUser ? "user" : "assistant", content = l.Text });
            return JsonConvert.SerializeObject(new { messages = last });
        }
    }
}
