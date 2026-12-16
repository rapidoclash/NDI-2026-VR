using System.Linq;
using Museum.Guide;
using NUnit.Framework;

namespace Museum.Tests
{
    /// <summary>PCM conversion, the playback queue and the voice protocol's messages.</summary>
    public class VoiceAudioTests
    {
        [Test]
        public void ResamplesTo24k()
        {
            var half = Enumerable.Repeat(0.5f, 48000).ToArray();
            var bytes = Pcm.Encode(half, half.Length, 48000);
            Assert.AreEqual(24000 * 2, bytes.Length);
            Assert.AreEqual(0.5f, Pcm.Decode(bytes, bytes.Length)[100], 0.001f);
            Assert.AreEqual(Pcm.Rate * 2 / 100, Pcm.Encode(new float[441], 441, 44100).Length, 2, "10 ms at 44.1 kHz");
        }

        [Test]
        public void EncodeClampsAndIsLittleEndian()
        {
            var b = Pcm.Encode(new[] { 2f, -2f }, 2, 24000);
            CollectionAssert.AreEqual(new byte[] { 0xFF, 0x7F, 0x01, 0x80 }, b);
        }

        [Test]
        public void DecodeIgnoresAnOddLastByte()
        {
            Assert.AreEqual(1, Pcm.Decode(new byte[] { 0x00, 0x40, 0x12 }, 3).Length);
            Assert.AreEqual(0.5f, Pcm.Decode(new byte[] { 0x00, 0x40 }, 2)[0], 0.001f);
        }

        [Test]
        public void QueueUnderflowPadsWithSilence()
        {
            var q = new PcmQueue();
            q.Write(new[] { 1f, 1f });
            var buf = new float[4];
            Assert.AreEqual(2, q.Read(buf));
            CollectionAssert.AreEqual(new[] { 1f, 1f, 0f, 0f }, buf);
            q.Write(new[] { 3f });
            q.Clear();
            Assert.AreEqual(0, q.Count);
        }

        [Test]
        public void ParsesVoiceEvents()
        {
            var e = VoiceMessages.Parse("{\"type\":\"transcript\",\"final\":true,\"text\":\"Où suis-je ?\"}");
            Assert.AreEqual(("transcript", "Où suis-je ?", true), (e.Type, e.Text, e.Final));
            Assert.IsFalse(VoiceMessages.Parse("{\"type\":\"speaking\",\"speaking\":false}").Speaking);
            Assert.IsTrue(VoiceMessages.Parse("{\"type\":\"speaking\",\"speaking\":true}").Speaking);
            Assert.AreEqual("Je vérifie !", VoiceMessages.Parse("{\"type\":\"thinking\",\"phrase\":\"Je vérifie !\"}").Text);
            Assert.AreEqual("Oups", VoiceMessages.Parse("{\"type\":\"error\",\"message\":\"Oups\"}").Message);
            Assert.IsNull(VoiceMessages.Parse("nope"));
        }

        [Test]
        public void CloseCodesSayWhy()
        {
            Assert.AreEqual("Guide indisponible", VoiceMessages.CloseMessage(4403));
            Assert.AreEqual("Guide indisponible", VoiceMessages.CloseMessage(4404));
            Assert.AreEqual("Guide occupé, réessaie dans un instant", VoiceMessages.CloseMessage(4409));
            Assert.AreEqual("Guide occupé, réessaie dans un instant", VoiceMessages.CloseMessage(4429));
            Assert.AreEqual("La connexion au guide a été coupée", VoiceMessages.CloseMessage(1011));
            Assert.AreEqual("{\"type\":\"start\"}", VoiceMessages.Start);
            Assert.AreEqual("{\"type\":\"stop\"}", VoiceMessages.Stop);
        }
    }
}
