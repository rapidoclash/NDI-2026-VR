using Museum.Slot;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class LeverAimTests
    {
        static readonly Vector3 Hinge = new Vector3(0f, 1f, 1f), Ball = new Vector3(0f, 1.4f, 1f);

        static Vector3 Towards(Vector3 target, float degreesRight) =>
            Quaternion.AngleAxis(degreesRight, Vector3.up) * (target - Vector3.up * 1.2f).normalized;

        [Test]
        public void AimingStraightAtTheRodCounts() =>
            Assert.IsTrue(LeverAim.Aims(Vector3.up * 1.2f, Towards(new Vector3(0f, 1.2f, 1f), 0f), Hinge, Ball, 2.5f));

        [Test]
        public void AimingAFewDegreesBesideTheRodCounts() =>
            Assert.IsTrue(LeverAim.Aims(Vector3.up * 1.2f, Towards(Ball, 8f), Hinge, Ball, 2.5f));

        [Test]
        public void AimingWellAwayDoesNotCount() =>
            Assert.IsFalse(LeverAim.Aims(Vector3.up * 1.2f, Towards(Ball, 20f), Hinge, Ball, 2.5f));

        [Test]
        public void TooFarDoesNotCount() =>
            Assert.IsFalse(LeverAim.Aims(new Vector3(0f, 1.2f, -3f), Vector3.forward, Hinge, Ball, 2.5f));
    }
}
