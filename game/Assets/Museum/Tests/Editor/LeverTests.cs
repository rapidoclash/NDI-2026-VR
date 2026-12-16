using Museum.Slot;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class LeverTests
    {
        #region LeverDrag Tests

        [Test]
        public void Travel_RestPosition_ReturnsZero()
        {
            var hinge = Vector3.zero;
            var axis = Vector3.right;
            var restDir = Vector3.forward; // +Z
            var hand = hinge + restDir; // at rest position

            float travel = LeverDrag.Travel(hinge, axis, restDir, hand);
            Assert.AreEqual(0f, travel, 1e-3f);
        }

        [Test]
        public void Travel_Rotated60DegreesTowardsTravel_Returns0_6()
        {
            var hinge = Vector3.zero;
            var axis = Vector3.right;
            var restDir = Vector3.forward; // +Z
            // Rotate 60 degrees around +X (down towards -Y)
            var handDir = Quaternion.AngleAxis(60f, axis) * restDir;
            var hand = hinge + handDir;

            float travel = LeverDrag.Travel(hinge, axis, restDir, hand);
            Assert.AreEqual(0.6f, travel, 1e-3f);
        }

        [Test]
        public void Travel_0_59OfTravel_PlaysFalse()
        {
            float travel = 0.59f * LeverDrag.TravelDegrees / LeverDrag.TravelDegrees; // 0.59
            Assert.IsFalse(LeverDrag.Plays(travel));
        }

        [Test]
        public void Travel_0_61OfTravel_PlaysTrue()
        {
            float travel = 0.61f * LeverDrag.TravelDegrees / LeverDrag.TravelDegrees; // 0.61
            Assert.IsTrue(LeverDrag.Plays(travel));
        }

        [Test]
        public void Travel_Beyond100Degrees_ClampedTo1()
        {
            var hinge = Vector3.zero;
            var axis = Vector3.right;
            var restDir = Vector3.forward;
            // Rotate 120 degrees (beyond 100)
            var handDir = Quaternion.AngleAxis(120f, axis) * restDir;
            var hand = hinge + handDir;

            float travel = LeverDrag.Travel(hinge, axis, restDir, hand);
            Assert.AreEqual(1f, travel, 1e-3f);
        }

        [Test]
        public void Travel_Backwards_ClampedTo0()
        {
            var hinge = Vector3.zero;
            var axis = Vector3.right;
            var restDir = Vector3.forward;
            // Rotate -30 degrees (backwards)
            var handDir = Quaternion.AngleAxis(-30f, axis) * restDir;
            var hand = hinge + handDir;

            float travel = LeverDrag.Travel(hinge, axis, restDir, hand);
            Assert.AreEqual(0f, travel, 1e-3f);
        }

        [Test]
        public void Pose_RestAndSign_ReturnsRestRotation()
        {
            var rest = Quaternion.identity;
            var localAxis = Vector3.right;
            var pose = LeverDrag.Pose(rest, localAxis, 0f, 1f);
            Assert.AreEqual(rest, pose);
        }

        [Test]
        public void Pose_FullTravelPositiveSign_RotatesByTravelDegrees()
        {
            var rest = Quaternion.identity;
            var localAxis = Vector3.right;
            var pose = LeverDrag.Pose(rest, localAxis, 1f, 1f);
            var expected = Quaternion.AngleAxis(LeverDrag.TravelDegrees, localAxis);
            Assert.AreEqual(expected, pose);
        }

        [Test]
        public void Pose_FullTravelNegativeSign_RotatesByNegativeTravelDegrees()
        {
            var rest = Quaternion.identity;
            var localAxis = Vector3.right;
            var pose = LeverDrag.Pose(rest, localAxis, 1f, -1f);
            var expected = Quaternion.AngleAxis(-LeverDrag.TravelDegrees, localAxis);
            Assert.AreEqual(expected, pose);
        }

        #endregion

        #region LeverMotion Tests

        [Test]
        public void Down_AtZero_ReturnsZero()
        {
            Assert.AreEqual(0f, LeverMotion.Down(0f), 1e-3f);
        }

        [Test]
        public void Down_AtDownSeconds_ReturnsOne()
        {
            Assert.AreEqual(1f, LeverMotion.Down(LeverMotion.DownSeconds), 1e-3f);
        }

        [Test]
        public void Down_AtHalfTime_ReturnsQuarter() // ease-in: t^2
        {
            float t = LeverMotion.DownSeconds * 0.5f;
            Assert.AreEqual(0.25f, LeverMotion.Down(t), 1e-3f);
        }

        [Test]
        public void Back_AtZero_ReturnsOneWithinEpsilon()
        {
            Assert.AreEqual(1f, LeverMotion.Back(0f), 1e-3f);
        }

        [Test]
        public void Back_AtBackSeconds_ReturnsZero()
        {
            Assert.AreEqual(0f, LeverMotion.Back(LeverMotion.BackSeconds), 1e-3f);
        }

        [Test]
        public void Back_AfterBackSeconds_ReturnsZero()
        {
            Assert.AreEqual(0f, LeverMotion.Back(LeverMotion.BackSeconds + 0.1f), 1e-3f);
        }

        [Test]
        public void Back_OvershootsBelowZeroAtLeastOnce()
        {
            // elastic.out(1, 0.45) should overshoot below 0 at least once
            bool overshot = false;
            for (int i = 1; i < 100; i++)
            {
                float t = LeverMotion.BackSeconds * i / 100f;
                if (LeverMotion.Back(t) < -1e-3f)
                {
                    overshot = true;
                    break;
                }
            }
            Assert.IsTrue(overshot, "Back animation should overshoot below 0 (elastic)");
        }

        #endregion
    }
}
