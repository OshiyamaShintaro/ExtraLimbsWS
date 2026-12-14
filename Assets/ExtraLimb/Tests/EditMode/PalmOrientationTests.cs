using ExtraLimb.Limb;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>追加肢の手のひらの向き（2026-12-13）：手のひらの向きの求め方と、前腕をひねる角度。</summary>
    public class PalmOrientationTests
    {
        [Test]
        public void Normal_PalmDown_BothSides()
        {
            // 指は前（+z）、手のひらは下。右手は親指（人差し指）が左（−x）、左手は右（+x）
            var right = PalmOrientation.Normal(Vector3.zero, new Vector3(0f, 0f, 0.1f), new Vector3(-0.03f, 0f, 0.09f), new Vector3(0.03f, 0f, 0.08f), false);
            var left = PalmOrientation.Normal(Vector3.zero, new Vector3(0f, 0f, 0.1f), new Vector3(0.03f, 0f, 0.09f), new Vector3(-0.03f, 0f, 0.08f), true);
            TestMath.AreClose(Vector3.down, right, 1e-4f, "右手");
            TestMath.AreClose(Vector3.down, left, 1e-4f, "左手");
        }

        [Test]
        public void DesiredLocal_ZeroIsDown_NinetyIsInward()
        {
            TestMath.AreClose(Vector3.down, PalmOrientation.DesiredLocal(0f), 1e-5f, "0°＝下");
            TestMath.AreClose(Vector3.left, PalmOrientation.DesiredLocal(90f), 1e-5f, "90°＝内側（外向き正の x の負）");
            TestMath.AreClose(Vector3.right, PalmOrientation.DesiredLocal(-90f), 1e-5f, "−90°＝外側");
        }

        [Test]
        public void TwistAngle_TurnsPalmToDesired()
        {
            // 前腕が前（+z）、手のひらが外（+x）→ 下へは −90°
            float angle = PalmOrientation.TwistAngle(Vector3.forward, Vector3.right, Vector3.down, Vector3.left);
            Assert.That(angle, Is.EqualTo(-90f).Within(0.01f));
            var turned = Quaternion.AngleAxis(angle, Vector3.forward) * Vector3.right;
            TestMath.AreClose(Vector3.down, turned, 1e-4f, "回した後の手のひら");
        }

        [Test]
        public void TwistAngle_UsesFallback_WhenDesiredIsAlongForearm()
        {
            // 前腕が真下：下向きは決められないので、代わりの向き（内側＝−x）へ
            float angle = PalmOrientation.TwistAngle(Vector3.down, Vector3.forward, Vector3.down, Vector3.left);
            var turned = Quaternion.AngleAxis(angle, Vector3.down) * Vector3.forward;
            TestMath.AreClose(Vector3.left, turned, 1e-4f, "代わりの向き");
        }

        [Test]
        public void TwistAngle_ZeroWhenPalmAlongForearm()
        {
            Assert.That(PalmOrientation.TwistAngle(Vector3.forward, Vector3.forward, Vector3.down, Vector3.left), Is.EqualTo(0f));
        }
    }
}
