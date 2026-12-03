using ExtraLimb.Core;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>
    /// すねの振りで体の前の向きを求める（2026-12-03）。座った両脚を、腿の開き・膝の角度から作って確かめる。
    /// 膝のトラッカーは腿のお皿の上（関節の中心より 8 cm 腿の側、6 cm 上）、足首のトラッカーは足首。
    /// </summary>
    public class ShinSwingForwardTests
    {
        const float ThighLength = 0.45f, ShinLength = 0.45f;

        // 部屋の中の座る位置と体の向き（部屋の軸とは合っていない）
        static readonly Vector3 Seat = new Vector3(0.6f, 0f, -0.4f);
        static readonly Quaternion Heading = Quaternion.AngleAxis(120f, Vector3.up);
        static Vector3 BodyForward => Heading * Vector3.forward;

        /// <summary>
        /// 1本の脚の足首と膝のトラッカーの位置（部屋の座標）。side＝+1 右、−1 左。splay＝腿が外へ開いている角度、
        /// kneeExtend＝膝 90° から伸ばした角度、kneeShift＝膝ごと動いた量（体の軸）。
        /// </summary>
        static LegSample Leg(float side, float splay, float kneeExtend, Vector3 kneeShift = default, bool withKnee = true)
        {
            var right = Vector3.right;
            var hip = new Vector3(0.1f * side, 0.5f, 0f);
            var thigh = Quaternion.AngleAxis(splay * side, Vector3.up);
            var joint = hip + thigh * new Vector3(0f, 0f, ThighLength) + kneeShift;
            var tracker = hip + thigh * new Vector3(0f, 0.06f, ThighLength - 0.08f) + kneeShift;
            var ankle = joint + thigh * Quaternion.AngleAxis(-kneeExtend, right) * new Vector3(0f, -ShinLength, 0f);
            var ankleRoom = Seat + Heading * ankle;
            return withKnee ? LegSample.WithKnee(ankleRoom, Seat + Heading * tracker) : LegSample.AnkleOnly(ankleRoom);
        }

        [Test]
        public void BothLegs_AverageIsBodyForward()
        {
            // 座ると腿は外へ 15° 開く。それぞれの脚の正面は外へずれるが、平均は体の正面
            var right = ShinSwingForward.Leg(Leg(1f, 15f, 0f), Leg(1f, 15f, 70f), Vector3.up);
            var left = ShinSwingForward.Leg(Leg(-1f, 15f, 0f), Leg(-1f, 15f, 70f), Vector3.up);
            Assert.That(right.ok && left.ok, Is.True, right.problem + left.problem);
            Assert.That(right.usedKnee, Is.True);
            Assert.That(Vector3.Angle(right.forward, Heading * Quaternion.AngleAxis(15f, Vector3.up) * Vector3.forward), Is.LessThan(0.1f), "右脚の正面は外へ 15°");

            Assert.That(ShinSwingForward.Combine(right, left, out var forward, out float disagreement, out string problem), Is.True, problem);
            Assert.That(Vector3.Angle(forward, BodyForward), Is.LessThan(0.1f));
            Assert.That(disagreement, Is.EqualTo(30f).Within(0.1f));
            Assert.That(forward.y, Is.EqualTo(0f).Within(1e-5f), "水平");
        }

        [Test]
        public void KneeTracker_CancelsSmallKneeMovement()
        {
            // 伸ばすときに膝ごと 2 cm 横へずれても、すねの線（足首−膝）の差なら前の向きはずれない
            var shift = new Vector3(0.02f, 0f, 0f);
            var leg = ShinSwingForward.Leg(Leg(1f, 0f, 0f), Leg(1f, 0f, 70f, shift), Vector3.up);
            Assert.That(leg.ok, Is.True, leg.problem);
            Assert.That(Vector3.Angle(leg.forward, BodyForward), Is.LessThan(0.1f));
            Assert.That(leg.kneeMove, Is.EqualTo(0.02f).Within(1e-4f));

            // 腿が浮いて膝ごと 7 cm 動いても（3 cm より緩めた。2026-12-03）、測れて、前の向きもずれない
            var lifted = ShinSwingForward.Leg(Leg(1f, 0f, 0f), Leg(1f, 0f, 70f, new Vector3(0.03f, 0.04f, 0.05f)), Vector3.up);
            Assert.That(lifted.ok, Is.True, lifted.problem);
            Assert.That(Vector3.Angle(lifted.forward, BodyForward), Is.LessThan(0.1f));

            // 足首だけなら、ずれた分だけ向きがずれる
            var ankleOnly = ShinSwingForward.Leg(Leg(1f, 0f, 0f, withKnee: false), Leg(1f, 0f, 70f, shift, withKnee: false), Vector3.up);
            Assert.That(ankleOnly.ok, Is.True, ankleOnly.problem);
            Assert.That(ankleOnly.usedKnee, Is.False);
            Assert.That(Vector3.Angle(ankleOnly.forward, BodyForward), Is.InRange(1f, 5f));
        }

        [Test]
        public void KneeMovedTooMuch_AsksToMeasureAgain()
        {
            var leg = ShinSwingForward.Leg(Leg(1f, 0f, 0f), Leg(1f, 0f, 70f, new Vector3(0f, 0f, 0.12f)), Vector3.up);
            Assert.That(leg.ok, Is.False);
            StringAssert.Contains("膝が 12.0 cm 動きました", leg.problem);
            Assert.That(ShinSwingForward.Combine(leg, default, out _, out _, out string problem), Is.False);
            StringAssert.StartsWith("右脚：", problem);
        }

        [Test]
        public void SmallSwing_AsksToMeasureAgain()
        {
            var leg = ShinSwingForward.Leg(Leg(1f, 0f, 0f), Leg(1f, 0f, 20f), Vector3.up);
            Assert.That(leg.ok, Is.False);
            StringAssert.Contains("すねの向きが", leg.problem);

            var ankleOnly = ShinSwingForward.Leg(Leg(1f, 0f, 0f, withKnee: false), Leg(1f, 0f, 15f, withKnee: false), Vector3.up);
            Assert.That(ankleOnly.ok, Is.False);
            StringAssert.Contains("足が前へ", ankleOnly.problem);
        }

        [Test]
        public void OneLeg_UsesThatLeg()
        {
            var right = ShinSwingForward.Leg(Leg(1f, 10f, 0f), Leg(1f, 10f, 60f), Vector3.up);
            var left = ShinSwingForward.Leg(LegSample.None, LegSample.None, Vector3.up);
            Assert.That(left.measured, Is.False);
            Assert.That(ShinSwingForward.Combine(right, left, out var forward, out _, out string problem), Is.True, problem);
            Assert.That(Vector3.Angle(forward, right.forward), Is.LessThan(0.01f));

            Assert.That(ShinSwingForward.Combine(left, left, out _, out _, out problem), Is.False);
            StringAssert.Contains("足首のトラッカー", problem);
        }

        [Test]
        public void OtherLegNotExtended_UsesExtendedLeg()
        {
            // 右脚だけ伸ばし、左脚はほとんど動かさなかった：左は使わず、右だけで決める（測り直しにしない）
            var right = ShinSwingForward.Leg(Leg(1f, 10f, 0f), Leg(1f, 10f, 70f), Vector3.up);
            var left = ShinSwingForward.Leg(Leg(-1f, 10f, 0f), Leg(-1f, 10f, 3f), Vector3.up);
            Assert.That(left.measured && !left.ok && left.still, Is.True);
            Assert.That(ShinSwingForward.Combine(right, left, out var forward, out _, out string problem), Is.True, problem);
            Assert.That(Vector3.Angle(forward, right.forward), Is.LessThan(0.01f));

            // 途中まで伸ばした（動いたが足りない）脚は、伸ばし直してもらう
            var half = ShinSwingForward.Leg(Leg(-1f, 10f, 0f), Leg(-1f, 10f, 20f), Vector3.up);
            Assert.That(half.still, Is.False);
            Assert.That(ShinSwingForward.Combine(right, half, out _, out _, out problem), Is.False);
            StringAssert.StartsWith("左脚：", problem);

            // 両脚とも伸ばさなかったら測り直す
            Assert.That(ShinSwingForward.Combine(left, left, out _, out _, out problem), Is.False);
        }

        [Test]
        public void LegsDisagree_AsksToMeasureAgain()
        {
            var right = ShinSwingForward.Leg(Leg(1f, 30f, 0f), Leg(1f, 30f, 70f), Vector3.up);
            var left = ShinSwingForward.Leg(Leg(-1f, 30f, 0f), Leg(-1f, 30f, 70f), Vector3.up);
            Assert.That(ShinSwingForward.Combine(right, left, out _, out float disagreement, out string problem), Is.False);
            Assert.That(disagreement, Is.EqualTo(60f).Within(0.1f));
            StringAssert.Contains("左右の脚の前が 60° 違います", problem);
        }
    }
}
