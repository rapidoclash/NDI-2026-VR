using System.Linq;
using Museum.Guide;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Museum.Tests
{
    /// <summary>The conversation with the guide shared by the chat and the voice, and the request it sends.</summary>
    public class GuideConversationTests
    {
        [Test]
        public void RequestHoldsTheLast20()
        {
            var c = new GuideConversation();
            for (var i = 0; i < 15; i++)
            {
                c.AddUser("q" + i);
                c.AppendGuide("r" + i);
                c.EndGuide();
            }
            c.AddUser("dernière");
            var msgs = JObject.Parse(c.RequestJson())["messages"];
            Assert.AreEqual(20, msgs.Count());
            Assert.AreEqual(("user", "dernière"), ((string)msgs.Last["role"], (string)msgs.Last["content"]));
        }

        [Test]
        public void UserTextIsTrimmedAndCutAt1000()
        {
            var c = new GuideConversation();
            c.AddUser("  " + new string('a', 1500) + " ");
            Assert.AreEqual(1000, c.Lines[0].Text.Length);
            Assert.IsTrue(c.Lines[0].FromUser);
        }

        [Test]
        public void GuidePiecesJoinIntoOneLine()
        {
            var c = new GuideConversation();
            var changes = 0;
            c.Changed += () => changes++;
            c.AddUser("q");
            c.AppendGuide("Bon");
            c.AppendGuide("jour");
            c.EndGuide();
            Assert.AreEqual(2, c.Lines.Count);
            Assert.AreEqual("Bonjour", c.Lines[1].Text);
            Assert.AreEqual(4, changes);
        }

        [Test]
        public void ErrorKeepsPartialAnswer()
        {
            var c = new GuideConversation();
            c.AddUser("q");
            c.AppendGuide("Début de ré");
            c.Fail("Guide indisponible");
            Assert.AreEqual("Début de ré", c.Lines[1].Text);
            Assert.IsTrue(c.Lines[2].Error);
            StringAssert.DoesNotContain("Guide indisponible", c.RequestJson());
        }

        [Test]
        public void ErrorStatusesSayBusyOrUnavailable()
        {
            Assert.AreEqual(GuideChat.Busy, GuideChat.MessageFor(409));
            Assert.AreEqual(GuideChat.Busy, GuideChat.MessageFor(429));
            Assert.AreEqual(GuideChat.Unavailable, GuideChat.MessageFor(503));
            Assert.AreEqual(GuideChat.Unavailable, GuideChat.MessageFor(0));
            Assert.AreEqual("Guide occupé, réessaie dans un instant", GuideChat.Busy);
            Assert.AreEqual("Guide indisponible", GuideChat.Unavailable);
        }
    }
}
