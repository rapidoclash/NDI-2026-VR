using Museum.Plan;
using Museum.World;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class NodeLocatorTests
    {
        NodeAnchor a, b;

        static NodeAnchor Anchor(string id, Vector3 at)
        {
            var go = new GameObject(id);
            go.transform.position = at;
            var anchor = go.AddComponent<NodeAnchor>();
            anchor.NodeId = id;
            return anchor;
        }

        [SetUp]
        public void Make()
        {
            a = Anchor("a", Vector3.zero);
            b = Anchor("b", new Vector3(6.9f, 0, 0));
        }

        [TearDown]
        public void Destroy()
        {
            Object.DestroyImmediate(a.gameObject);
            Object.DestroyImmediate(b.gameObject);
        }

        [Test]
        public void NearestWithinTheRadius() =>
            Assert.AreEqual("a", NodeLocator.Current(new Vector3(1, 0, 0), new[] { a, b }));

        [Test]
        public void TheNearerOfTwoInRange() =>
            Assert.AreEqual("a", NodeLocator.Current(new Vector3(2.9f, 0, 0), new[] { a, b }));

        [Test]
        public void NoneBetweenPositions() =>
            Assert.IsNull(NodeLocator.Current(new Vector3(3.45f, 0, 0), new[] { a, b }));

        [Test]
        public void HeightIsIgnored() =>
            Assert.AreEqual("a", NodeLocator.Current(new Vector3(0, 2, 0), new[] { a, b }));

        [Test]
        public void NoAnchorsNoNode() =>
            Assert.IsNull(NodeLocator.Current(Vector3.zero, new NodeAnchor[0]));
    }
}
