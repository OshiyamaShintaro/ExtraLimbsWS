using ExtraLimb.Tracking;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>
    /// 素手（ハンドトラッキング）の手首の姿勢を、コントローラーを握ったときの約束に直す（2026-12-14）。
    /// コントローラーの約束：回転なしで指先が前・親指が上・手のひらが内側（右手は −X、左手は +X）。
    /// </summary>
    public class HandPoseConventionTests
    {
        const float Tol = 1e-4f;

        // コントローラーの約束の姿勢から、その手の指先・手のひら・親指の向き（ワールド）
        static Vector3 Fingers(Quaternion controller) => controller * Vector3.forward;
        static Vector3 Palm(Quaternion controller, bool left) => controller * (left ? Vector3.right : Vector3.left);
        static Vector3 Thumb(Quaternion controller) => controller * Vector3.up;

        static void AssertDir(Vector3 expected, Vector3 actual, string what) =>
            Assert.That(Vector3.Angle(expected, actual), Is.LessThan(0.01f), $"{what}：期待 {expected}、実際 {actual:F3}");

        [TestCase(false)]
        [TestCase(true)]
        public void PalmDown_FingersForward(bool left)
        {
            // 腕を前に伸ばして手のひらを下：手首の関節はほぼ回転なし（2026-12-14 に Link で測った）
            var controller = HandPoseConvention.FromHandTracking(new Pose(Vector3.zero, Quaternion.identity), left).rotation;
            AssertDir(Vector3.forward, Fingers(controller), "指先");
            AssertDir(Vector3.down, Palm(controller, left), "手のひら");
            AssertDir(left ? Vector3.right : Vector3.left, Thumb(controller), "親指（手のひらを下にすると内側）");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PalmTowardFace_FingersUp(bool left)
        {
            // 手のひらを顔に向けて指先を上：手首の関節の +Z が上、+Y（手の甲）が前（2026-12-14 に Link で測った）
            var wrist = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            var controller = HandPoseConvention.FromHandTracking(new Pose(Vector3.zero, wrist), left).rotation;
            AssertDir(Vector3.up, Fingers(controller), "指先");
            AssertDir(Vector3.back, Palm(controller, left), "手のひら（顔の方）");
            // 手のひらを自分に向けると、右手の親指は右、左手の親指は左（小指の側は自分に向かない）
            AssertDir(left ? Vector3.left : Vector3.right, Thumb(controller), "親指");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WristPosition_IsKept_WithControllerToWrist(bool left)
        {
            var wrist = new Pose(new Vector3(0.2f, 1.0f, 0.4f), Quaternion.Euler(20f, -35f, 60f));
            var controller = HandPoseConvention.FromHandTracking(wrist, left);
            var back = controller.position + controller.rotation * HandPoseConvention.ControllerToWrist;
            Assert.That(Vector3.Distance(wrist.position, back), Is.LessThan(Tol), "アバターの手首はハンドトラッキングの手首に来る");
        }

        [Test]
        public void ControllerToWrist_MatchesSelfAvatarDefault()
        {
            // SelfAvatarRig の「コントローラーの位置から手首までのずれ」の既定と同じ
            Assert.That(HandPoseConvention.ControllerToWrist, Is.EqualTo(new Vector3(0f, -0.02f, -0.08f)));
        }
    }
}
