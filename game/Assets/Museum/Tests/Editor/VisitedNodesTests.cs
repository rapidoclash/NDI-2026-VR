using System.Collections.Generic;
using Museum.Data;
using Museum.Plan;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class VisitedNodesTests
    {
        static MuseumContent Content() => MuseumLoader.LoadFromResources();

        [SetUp, TearDown]
        public void Clean() => VisitedNodes.Clear();

        [Test]
        public void AddIsTrueOnlyTheFirstTime()
        {
            var visited = new VisitedNodes(Content());
            Assert.IsTrue(visited.Add("hall"));
            Assert.IsFalse(visited.Add("hall"));
            Assert.IsTrue(visited.Contains("hall"));
        }

        [Test]
        public void SurvivesANewInstance()
        {
            new VisitedNodes(Content()).Add("hall");
            Assert.IsTrue(new VisitedNodes(Content()).Contains("hall"));
        }

        [Test]
        public void IgnoresSavedIdsThatAreNoLongerInTheData()
        {
            PlayerPrefs.SetString(VisitedNodes.Key, "hall,gone-room");
            var visited = new VisitedNodes(Content());
            CollectionAssert.AreEquivalent(new[] { "hall" }, visited.All);
            Assert.IsFalse(visited.Contains("gone-room"));
        }

        [Test]
        public void IgnoresAGarbledSave()
        {
            PlayerPrefs.SetString(VisitedNodes.Key, ",,  ,hall,,");
            CollectionAssert.AreEquivalent(new[] { "hall" }, new VisitedNodes(Content()).All);
        }

        [Test]
        public void UnknownIdsAreNotAdded()
        {
            var visited = new VisitedNodes(Content());
            Assert.IsFalse(visited.Add("nope"));
            Assert.IsFalse(visited.Add(null));
            Assert.AreEqual("", PlayerPrefs.GetString(VisitedNodes.Key, ""));
        }

        [Test]
        public void AddedFiresOncePerNewId()
        {
            var visited = new VisitedNodes(Content());
            var fired = new List<string>();
            visited.Added += fired.Add;
            visited.Add("hall");
            visited.Add("hall");
            visited.Add("ia-entree");
            CollectionAssert.AreEqual(new[] { "hall", "ia-entree" }, fired);
        }
    }
}
