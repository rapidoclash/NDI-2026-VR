using System.Linq;
using Museum.Editor;
using Museum.Guide;
using Museum.Player;
using Museum.Sheets;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>The PC chat panel of the built scene: hidden at start, typing freezes the player, Enter sends.</summary>
    public class ChatPanelTests
    {
        ChatPanel panel;

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include);

        [SetUp]
        public void Open()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            panel = All<ChatPanel>().Single();
        }

        [Test]
        public void PanelStartsHidden()
        {
            Assert.IsFalse(panel.IsOpen);
            Assert.IsFalse(panel.Root.activeSelf);
            Assert.IsNotNull(panel.Chat);
            Assert.AreSame(All<PcPlayer>().Single(), panel.Pc);
            Assert.AreSame(All<ExhibitInteractor>().Single(), panel.Exhibits);
            Assert.IsNotNull(panel.Field);
            Assert.IsNotNull(panel.ChatAction);
            Assert.AreEqual("<Keyboard>/g", panel.ChatAction.action.bindings[0].path);
        }

        [Test]
        public void TypingSuspendsThePlayer()
        {
            panel.Open();
            Assert.IsTrue(panel.IsOpen);
            Assert.IsTrue(ChatPanel.Typing);
            Assert.IsTrue(panel.Root.activeSelf);
            Assert.IsTrue(panel.Pc.Frozen);
            Assert.IsTrue(panel.Exhibits.Suspended);
            panel.Close();
            Assert.IsFalse(ChatPanel.Typing);
            Assert.IsFalse(panel.Pc.Frozen);
            Assert.IsFalse(panel.Exhibits.Suspended);
        }

        [Test]
        public void OpenIsRefusedWhileThePlanHoldsThePlayer()
        {
            panel.Pc.Frozen = true;
            panel.Open();
            Assert.IsFalse(panel.IsOpen);
            panel.Pc.Frozen = false;
        }

        [Test]
        public void SubmitSendsAndClears()
        {
            string sent = null;
            panel.Chat.SendOverride = t => sent = t;
            panel.Open();
            panel.Field.text = "Bonjour";
            panel.Submit();
            Assert.AreEqual("Bonjour", sent);
            Assert.AreEqual("Bonjour", panel.Chat.Conversation.Lines[0].Text);
            Assert.AreEqual("", panel.Field.text);
            StringAssert.Contains("Bonjour", panel.Transcript.text);
            panel.Close();
        }

        [Test]
        public void TranscriptShowsTheLastLines()
        {
            var c = new GuideConversation();
            for (var i = 0; i < 30; i++) c.AddUser("q" + i);
            var text = ChatPanel.Format(c.Lines);
            StringAssert.Contains("q29", text);
            StringAssert.DoesNotContain("q5<", text);
        }
    }
}
