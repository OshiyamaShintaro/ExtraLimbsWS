using ExtraLimb.Body;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>座った姿勢の VRIK の目標（2026-12-03）。寸法は身長 1.80 m のモデルの Tポーズ。</summary>
    public class SeatedPoseTests
    {
        // 頭の骨から腰の骨まで（根元の座標）
        static readonly Vector3 HipsFromHead = new Vector3(0f, -0.603f, 0.003f);
        static readonly SeatedPose.Leg RightLeg = new SeatedPose.Leg(new Vector3(0.091f, -0.067f, -0.001f), 0.406f, 0.420f, Quaternion.identity);

        [Test]
        public void Pelvis_IsBelowSeatHead_TurnedToHeading()
        {
            var head = new Vector3(0.3f, 1.0f, -0.2f);
            var heading = Quaternion.Euler(0f, 30f, 0f);
            var pelvis = SeatedPose.Pelvis(head, heading, HipsFromHead, Quaternion.identity, 1f);
            TestMath.AreClose(head + heading * HipsFromHead, pelvis.position);
            TestMath.AreClose(heading, pelvis.rotation);
            // 背筋を伸ばした姿勢：腰は頭のほぼ真下（水平に 1 cm 未満）
            var horizontal = Vector3.ProjectOnPlane(pelvis.position - head, Vector3.up);
            Assert.That(horizontal.magnitude, Is.LessThan(0.01f));
        }

        [Test]
        public void Pelvis_ScalesWithAvatar()
        {
            var head = new Vector3(0f, 1.1f, 0f);
            var pelvis = SeatedPose.Pelvis(head, Quaternion.identity, HipsFromHead, Quaternion.identity, 0.9f);
            Assert.That(head.y - pelvis.position.y, Is.EqualTo(0.603f * 0.9f).Within(1e-4f));
        }

        [Test]
        public void Heading_IgnoresLookingDown()
        {
            var yaw = Quaternion.Euler(0f, -40f, 0f);
            foreach (var pitch in new[] { 0f, 30f, 70f })
                TestMath.AreClose(yaw, SeatedPose.Heading(yaw * Quaternion.Euler(pitch, 0f, 8f)), 0.5f, $"pitch {pitch}");
        }

        [Test]
        public void Leg_ThighForward_ShinDown_KneeHintInFront()
        {
            var heading = Quaternion.Euler(0f, 90f, 0f); // 体の前＝ワールドの +x
            var pelvis = new Pose(new Vector3(0f, 0.5f, 0f), heading);
            var goal = SeatedPose.LegGoalFor(pelvis, heading, RightLeg, 1f, 0.3f);
            var thigh = pelvis.position + heading * RightLeg.thighFromHips;
            // 腿は水平に前へ、すねは真下へ（膝が直角）
            TestMath.AreClose(thigh + Vector3.right * 0.406f, goal.knee);
            TestMath.AreClose(goal.knee + Vector3.down * 0.420f, goal.foot.position);
            TestMath.AreClose(goal.knee + Vector3.right * 0.3f, goal.kneeHint);
            TestMath.AreClose(heading * RightLeg.footRotation, goal.foot.rotation);
        }
    }
}
