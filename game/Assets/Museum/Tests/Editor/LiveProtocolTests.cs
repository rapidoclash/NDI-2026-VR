using System.Linq;
using Museum.Live;
using NUnit.Framework;

namespace Museum.Tests
{
    /// <summary>Server URL setting, SSE parsing and the live visit's messages.</summary>
    public class LiveProtocolTests
    {
        [Test]
        public void ServerUrlFromArgs()
        {
            Assert.AreEqual("http://localhost:3000", ServerSettings.Url(new string[0]));
            Assert.AreEqual("http://10.0.0.5:3000", ServerSettings.Url(new[] { "-museum-server=http://10.0.0.5:3000/" }));
        }

        [Test]
        public void SseSplitAnywhere()
        {
            var p = new SseParser();
            var all = p.Feed("event: comm")
                .Concat(p.Feed("and\r\ndata: {\"type\":\"move\","))
                .Concat(p.Feed("\"node\":\"n1\",\"lookAt\":null}\r\n\r\n: ping\n\n"))
                .ToList();
            Assert.AreEqual(1, all.Count);
            Assert.AreEqual("command", all[0].Name);
            Assert.AreEqual("{\"type\":\"move\",\"node\":\"n1\",\"lookAt\":null}", all[0].Data);
        }

        [Test]
        public void SseSplitBetweenCrAndLf()
        {
            var p = new SseParser();
            var all = p.Feed("data: x\r").Concat(p.Feed("\n\r")).Concat(p.Feed("\n")).ToList();
            Assert.AreEqual(1, all.Count);
            Assert.AreEqual("x", all[0].Data);
        }

        [Test]
        public void SseMultiLineData()
        {
            var e = new SseParser().Feed("data: a\ndata: b\n\n").Single();
            Assert.AreEqual("message", e.Name);
            Assert.AreEqual("a\nb", e.Data);
        }

        [Test]
        public void ParsesTheThreeCommands()
        {
            var m = LiveMessages.ParseCommand("{\"type\":\"move\",\"node\":\"n\",\"lookAt\":{\"yaw\":120,\"pitch\":2}}");
            Assert.AreEqual(("move", "n", 120f), (m.Type, m.Node, m.LookYaw.Value));
            Assert.IsNull(LiveMessages.ParseCommand("{\"type\":\"move\",\"node\":\"n\",\"lookAt\":null}").LookYaw);
            Assert.AreEqual("i", LiveMessages.ParseCommand("{\"type\":\"open\",\"item\":\"i\",\"node\":\"n\",\"lookAt\":{\"yaw\":0,\"pitch\":0}}").Item);
            Assert.AreEqual("espace", LiveMessages.ParseCommand("{\"type\":\"slot\",\"node\":\"hall\",\"lookAt\":{\"yaw\":5,\"pitch\":0},\"room\":\"espace\"}").Room);
            Assert.IsNull(LiveMessages.ParseCommand("{\"type\":\"dance\"}"));
            Assert.IsNull(LiveMessages.ParseCommand("not json"));
        }

        [Test]
        public void ViewJsonClampsYaw()
        {
            Assert.AreEqual("{\"node\":\"n\",\"item\":null,\"yaw\":180.0}", LiveMessages.ViewJson("n", null, 200f));
            Assert.AreEqual("{\"node\":\"n\",\"item\":\"i\",\"yaw\":null}", LiveMessages.ViewJson("n", "i", null));
            Assert.AreEqual("{\"node\":\"n\",\"item\":null,\"yaw\":-12.3}", LiveMessages.ViewJson("n", null, -12.34f));
        }

        [Test]
        public void CreatedCodeReadsTheVisit()
        {
            Assert.AreEqual("MUSE-AAAA-BBBB",
                LiveMessages.CreatedCode("{\"code\":\"MUSE-AAAA-BBBB\",\"ttlMinutes\":120,\"view\":{\"node\":\"hall\",\"item\":null,\"yaw\":null}}"));
            Assert.IsNull(LiveMessages.CreatedCode("{}"));
        }
    }
}
