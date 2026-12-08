using Museum.Sheets;
using NUnit.Framework;
using UnityEngine;

namespace Museum.Tests
{
    public class ExhibitPickerTests
    {
        static readonly Vector3 Eye = new Vector3(0, 1.6f, 0);

        static readonly (string, Vector3)[] TwoClose =
        {
            ("first", new Vector3(-0.75f, 1.3f, 1.8f)),
            ("second", new Vector3(0.75f, 1.3f, 1.8f)),
        };

        static Vector3 Towards(Vector3 target) => (target - Eye).normalized;

        [Test]
        public void PicksTheExhibitLookedAt()
        {
            Assert.AreEqual("second", ExhibitPicker.Pick(Eye, Towards(TwoClose[1].Item2), TwoClose));
            Assert.AreEqual("first", ExhibitPicker.Pick(Eye, Towards(TwoClose[0].Item2), TwoClose));
        }

        [Test]
        public void NothingBehindThePlayer()
        {
            Assert.IsNull(ExhibitPicker.Pick(Eye, Vector3.back, TwoClose));
        }

        [Test]
        public void NothingBeyondTheMaximumDistance()
        {
            var far = new[] { ("far", new Vector3(0, 1.3f, 2.6f)) };
            Assert.IsNull(ExhibitPicker.Pick(Eye, Towards(far[0].Item2), far));
        }

        [Test]
        public void NothingOutsideTheMaximumAngle()
        {
            var side = new[] { ("side", new Vector3(1.5f, 1.6f, 1.5f)) };   // 45 degrees
            Assert.IsNull(ExhibitPicker.Pick(Eye, Vector3.forward, side));
        }

        [Test]
        public void EqualAnglesPickTheNearer()
        {
            var aligned = new[] { ("far", new Vector3(0, 1.6f, 2.2f)), ("near", new Vector3(0, 1.6f, 1.2f)) };
            Assert.AreEqual("near", ExhibitPicker.Pick(Eye, Vector3.forward, aligned));
        }

        [Test]
        public void SwitchesWhenTheGazeMoves()
        {
            var forward = Towards(TwoClose[0].Item2);
            Assert.AreEqual("first", ExhibitPicker.Pick(Eye, forward, TwoClose));
            forward = Vector3.Slerp(forward, Towards(TwoClose[1].Item2), 0.8f);
            Assert.AreEqual("second", ExhibitPicker.Pick(Eye, forward, TwoClose));
        }
    }
}
