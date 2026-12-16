using System.Linq;
using Museum.Editor;
using Museum.Guide;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace Museum.Tests
{
    /// <summary>The push-to-talk voice link: its URL, its failure without a microphone, and its wiring in the scene.</summary>
    public class VoiceLinkTests
    {
        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [Test]
        public void NoMicrophoneSaysSo()
        {
            var v = new GameObject().AddComponent<VoiceLink>();
            v.Devices = () => new string[0];
            v.PressTalk();
            Assert.AreEqual("Micro introuvable", v.StatusText);
            Assert.AreEqual(VoiceLink.State.Idle, v.Current);
            Object.DestroyImmediate(v.gameObject);
        }

        [Test]
        public void NoVisitSaysUnavailable()
        {
            var v = new GameObject().AddComponent<VoiceLink>();
            v.Devices = () => new[] { "mic" };
            v.PressTalk();
            Assert.AreEqual("Guide indisponible", v.StatusText);
            Assert.AreEqual(VoiceLink.State.Idle, v.Current);
            Object.DestroyImmediate(v.gameObject);
        }

        [Test]
        public void VoiceUrlFromServerUrl()
        {
            Assert.AreEqual("ws://localhost:3000/api/visits/MUSE-AAAA-BBBB/voice", VoiceLink.SocketUrl("http://localhost:3000", "MUSE-AAAA-BBBB"));
            Assert.AreEqual("wss://musee.example/api/visits/C/voice", VoiceLink.SocketUrl("https://musee.example", "C"));
        }

        [Test]
        public void SceneWiresTalkOnBothPlayers()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            var talk = All<TalkButton>().Single();
            var voice = All<VoiceLink>().Single();
            var chat = All<GuideChat>().Single();
            Assert.AreSame(voice, talk.Voice);
            Assert.AreSame(chat.Session, voice.Session);
            Assert.AreEqual("<Keyboard>/v", talk.PcTalk.action.bindings[0].path);
            Assert.AreEqual("<XRController>{RightHand}/secondaryButton", TalkButton.XrBinding);
            var panel = All<XrGuidePanel>().Single();
            Assert.AreEqual("Right Controller", panel.Label.transform.parent.GetComponent<ControllerInputActionManager>().name);
            Assert.IsFalse(panel.Label.gameObject.activeSelf);
            Assert.AreSame(voice, panel.Voice);
            Assert.AreSame(voice, All<ChatPanel>().Single().Voice);
        }

        [Test]
        public void XrPanelShowsTheLastExchange()
        {
            var c = new GuideConversation();
            c.AddUser("Où suis-je ?");
            c.AppendGuide("Dans le hall.");
            var text = XrGuidePanel.Format(c.Lines);
            StringAssert.Contains("Où suis-je ?", text);
            StringAssert.Contains("Dans le hall.", text);
        }
    }
}
