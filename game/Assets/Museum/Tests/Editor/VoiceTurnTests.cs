using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Museum.Guide;
using NUnit.Framework;

namespace Museum.Tests
{
    /// <summary>Review fixes: a voice turn never locks the button, late events are dropped, sends never block, cut answers say so.</summary>
    public class VoiceTurnTests
    {
        [Test]
        public void SilentPressFreesTheButtonAfter20s()
        {
            var t = new VoiceTurn();
            Assert.IsTrue(t.Press());
            t.Release(0f);
            Assert.IsNull(t.Tick(19f));
            Assert.AreEqual(VoiceLink.State.Answering, t.State);
            Assert.AreEqual("Je n'ai rien entendu", t.Tick(21f));
            Assert.AreEqual(VoiceLink.State.Idle, t.State);
            Assert.IsTrue(t.Press());
        }

        [Test]
        public void AnswerTimeoutCountsFromTheTranscript()
        {
            var t = new VoiceTurn();
            t.Press();
            t.Release(0f);
            t.Heard(10f);
            Assert.IsNull(t.Tick(125f));
            Assert.AreEqual(VoiceMessages.Cut, t.Tick(131f));
            Assert.AreEqual(VoiceLink.State.Idle, t.State);
        }

        [Test]
        public void LateEventsAreIgnoredOutsideAnAnswer()
        {
            var t = new VoiceTurn();
            foreach (var type in new[] { "done", "error", "guide_text", "transcript" }) Assert.IsFalse(t.Accepts(type), type);
            t.Press();
            Assert.IsFalse(t.Accepts("done"), "a late done must not end a new press");
            t.Release(0f);
            foreach (var type in new[] { "done", "error", "guide_text", "transcript" }) Assert.IsTrue(t.Accepts(type), type);
        }

        [Test]
        public void SendsNeverBlockAndKeepTheirOrder()
        {
            var gate = new TaskCompletionSource<bool>();
            var sent = new List<int>();
            var queue = new SendQueue(async (data, text) =>
            {
                await gate.Task;
                lock (sent) sent.Add(data[0]);
            });
            var clock = Stopwatch.StartNew();
            for (byte i = 0; i < 5; i++) queue.Enqueue(new[] { i }, false);
            Assert.Less(clock.ElapsedMilliseconds, 200, "Enqueue waits for nothing");
            gate.SetResult(true);
            Assert.IsTrue(queue.Drained(2000));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, sent);
            queue.Dispose();
        }

        [Test]
        public void CutTextAnswerSaysSo()
        {
            Assert.IsNull(GuideChat.EndMessage(true, 200, false), "done or error already arrived");
            Assert.IsNull(GuideChat.EndMessage(false, 200, true), "stream closed cleanly");
            Assert.AreEqual(VoiceMessages.Cut, GuideChat.EndMessage(false, 200, false));
            Assert.AreEqual(GuideChat.Busy, GuideChat.EndMessage(false, 409, false));
            Assert.AreEqual(GuideChat.Unavailable, GuideChat.EndMessage(false, 0, false));
            Assert.Greater(GuideChat.TimeoutSeconds, 90);
        }
    }
}
