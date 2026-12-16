using System.Collections.Generic;
using Museum.Live;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    /// <summary>Retry delays and the visit restart of the live visit link.</summary>
    public class VisitSessionTests
    {
        [Test]
        public void BackoffDoublesUpTo30s()
        {
            var d = 0f;
            var seen = new List<float>();
            for (var i = 0; i < 7; i++) seen.Add(d = Backoff.Next(d));
            CollectionAssert.AreEqual(new[] { 2f, 4f, 8f, 16f, 30f, 30f, 30f }, seen);
        }

        [Test]
        public void NotFoundRestartsTheSession()
        {
            PlayerPrefs.SetString(VisitSession.CodeKey, "MUSE-OLD0-CODE");
            var s = new GameObject().AddComponent<VisitSession>();
            s.RestartAfterNotFound();
            Assert.IsFalse(PlayerPrefs.HasKey(VisitSession.CodeKey));
            Assert.IsNull(s.Code);
            Assert.IsFalse(s.Online);
            Object.DestroyImmediate(s.gameObject);
        }

        [Test]
        public void ViewChangesOnlyWhenSomethingMoved()
        {
            Assert.IsTrue(ViewReporter.Differs(null, "{\"node\":\"a\"}"));
            Assert.IsFalse(ViewReporter.Differs("{\"node\":\"a\"}", "{\"node\":\"a\"}"));
            Assert.IsTrue(ViewReporter.Differs("{\"node\":\"a\"}", "{\"node\":\"b\"}"));
        }
    }
}
