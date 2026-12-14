using ExtraLimb.Tracking;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>正面リセットの計算（ViewAlignment）と、システムの正面リセットに気づく判定（RecenterJumpDetector）。2026-12-13。</summary>
    public class ViewAlignmentTests
    {
        const float Eps = 1e-4f;

        // カメラの基準（rig）の子としての頭の姿勢から、ワールドの頭の姿勢を求める
        static Pose HeadWorld(Pose rig, Pose local) =>
            new Pose(rig.position + rig.rotation * local.position, rig.rotation * local.rotation);

        static void AssertNear(Vector3 expected, Vector3 actual, float eps = Eps)
        {
            Assert.That((expected - actual).magnitude, Is.LessThan(eps), $"期待 {expected:F4}、実際 {actual:F4}");
        }

        [TestCase(0f)]
        [TestCase(90f)]
        [TestCase(-120f)]
        [TestCase(179f)]
        public void Heading_IsYawOfForward(float yaw)
        {
            var rotation = Quaternion.Euler(-20f, yaw, 5f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, ViewAlignment.Heading(rotation))), Is.LessThan(0.01f));
        }

        [Test]
        public void Heading_LookingStraightDown_UsesTopOfHead()
        {
            // 右（+x）を向いてから真下を見る：頭の上が右を向く
            var rotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(90f, 0f, 0f);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(90f, ViewAlignment.Heading(rotation))), Is.LessThan(0.5f));
        }

        [TestCase(-90f, 0.4f, -0.3f)]
        [TestCase(35f, -0.2f, 0.5f)]
        [TestCase(170f, 1.0f, 1.0f)]
        public void AlignRig_PutsHeadAtSeat_FacingForward_KeepingHeight(float headYaw, float x, float z)
        {
            var rig = new Pose(new Vector3(0.1f, 0f, -0.2f), Quaternion.Euler(0f, 20f, 0f));
            var local = new Pose(new Vector3(x, 1.15f, z), Quaternion.Euler(-10f, headYaw, 3f));
            var head = HeadWorld(rig, local);
            var seat = new Vector2(0.05f, -0.1f);

            var aligned = ViewAlignment.AlignRig(rig, head, seat, head.position.y, out float yawChange);
            var after = HeadWorld(aligned, local);

            AssertNear(new Vector3(seat.x, head.position.y, seat.y), after.position);
            Assert.That(Mathf.Abs(ViewAlignment.Heading(after.rotation)), Is.LessThan(0.01f), "頭が +z を向く");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(ViewAlignment.Heading(head.rotation) + yawChange, 0f)), Is.LessThan(0.01f));
            // うなずき・かしげ（上下の傾き）は変わらない
            Assert.That(Vector3.Angle(head.rotation * Vector3.up, Vector3.up), Is.EqualTo(Vector3.Angle(after.rotation * Vector3.up, Vector3.up)).Within(0.01f));
            // カメラの基準は鉛直の軸まわりにしか回らない
            Assert.That(Vector3.Angle(aligned.rotation * Vector3.up, Vector3.up), Is.LessThan(0.01f));
        }

        [Test]
        public void AlignRig_RestoresHeightAfterSink()
        {
            // システムの正面リセットで頭が床の高さまで下がった：直前の高さに戻す
            var rig = new Pose(Vector3.zero, Quaternion.identity);
            var sunk = new Pose(new Vector3(0f, 0.02f, 0f), Quaternion.identity);
            var aligned = ViewAlignment.AlignRig(rig, sunk, Vector2.zero, 1.18f, out float yawChange);
            var after = HeadWorld(aligned, sunk);
            AssertNear(new Vector3(0f, 1.18f, 0f), after.position);
            Assert.That(yawChange, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void AlignRig_TwiceInARow_IsStable()
        {
            var rig = new Pose(Vector3.zero, Quaternion.identity);
            var local = new Pose(new Vector3(0.3f, 1.2f, -0.4f), Quaternion.Euler(0f, -70f, 0f));
            var first = ViewAlignment.AlignRig(rig, HeadWorld(rig, local), Vector2.zero, 1.2f, out _);
            var second = ViewAlignment.AlignRig(first, HeadWorld(first, local), Vector2.zero, 1.2f, out float yawChange);
            AssertNear(first.position, second.position);
            Assert.That(Quaternion.Angle(first.rotation, second.rotation), Is.LessThan(0.01f));
            Assert.That(yawChange, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void Align_WithoutProvider_Fails()
        {
            var previous = ViewAlignment.Provider;
            try
            {
                ViewAlignment.Provider = null;
                Assert.That(ViewAlignment.Align("panel", out string error), Is.False);
                StringAssert.Contains("正面リセットできません", error);
            }
            finally
            {
                ViewAlignment.Provider = previous;
            }
        }

        [Test]
        public void Notify_RaisesReset()
        {
            ViewResetResult? got = null;
            void Handler(ViewResetResult r) => got = r;
            ViewAlignment.Reset += Handler;
            try
            {
                ViewAlignment.Notify(new ViewResetResult { source = "panel", headBefore = new Vector3(0.3f, 1.1f, 0f), headAfter = new Vector3(0f, 1.1f, 0.4f) });
                Assert.That(got.HasValue, Is.True);
                Assert.That(got.Value.source, Is.EqualTo("panel"));
                Assert.That(got.Value.HorizontalShift, Is.EqualTo(0.5f).Within(Eps));
            }
            finally
            {
                ViewAlignment.Reset -= Handler;
            }
        }

        // ---- システムの正面リセットに気づく ----

        static bool Step(RecenterJumpDetector detector, Vector3 position, float yaw, double time, out string trigger) =>
            detector.Update(position, Quaternion.Euler(0f, yaw, 0f), time, out trigger);

        [Test]
        public void Detector_IgnoresNaturalHeadMotion()
        {
            var detector = new RecenterJumpDetector();
            double t = 0;
            var position = new Vector3(0f, 1.15f, 0f);
            float yaw = 0f;
            // 72 Hz で 2 秒：頭を 1.5 m/s・400°/s で動かしても跳びとはみなさない
            for (int i = 0; i < 144; i++, t += 1.0 / 72)
            {
                position += new Vector3(1.5f / 72f * (i % 2 == 0 ? 1 : -1), 0f, 0f);
                yaw += 400f / 72f;
                Assert.That(Step(detector, position, yaw, t, out _), Is.False, $"{i} フレーム目");
            }
        }

        [Test]
        public void Detector_FindsHeightSink()
        {
            var detector = new RecenterJumpDetector();
            Assert.That(Step(detector, new Vector3(0.2f, 1.15f, -0.1f), 30f, 0.000, out _), Is.False);
            Assert.That(Step(detector, new Vector3(0.2f, 1.15f, -0.1f), 30f, 0.014, out _), Is.False);
            // Meta ボタン：頭が原点（床の高さ）・前向きに跳ぶ
            Assert.That(Step(detector, new Vector3(0f, 0.01f, 0f), 0f, 0.028, out string trigger), Is.True);
            Assert.That(trigger, Is.EqualTo("jump"));
            // 跳んだ後はふつうに動いても気づかない
            Assert.That(Step(detector, new Vector3(0f, 0.02f, 0.01f), 1f, 0.042, out _), Is.False);
        }

        [Test]
        public void Detector_FindsLargeYawJump()
        {
            var detector = new RecenterJumpDetector();
            Step(detector, new Vector3(0f, 1.1f, 0f), -80f, 0.0, out _);
            Assert.That(Step(detector, new Vector3(0f, 1.1f, 0f), 0f, 0.011, out _), Is.True);
        }

        [Test]
        public void Detector_AfterLongGap_DoesNotCompare()
        {
            // HMD を外して置いた後にかぶり直した：前の更新から時間がたっているので比べない
            var detector = new RecenterJumpDetector();
            Step(detector, new Vector3(0.5f, 0.8f, 0.5f), 0f, 0.0, out _);
            Assert.That(Step(detector, new Vector3(0f, 1.2f, 0f), 120f, 5.0, out _), Is.False);
        }

        [Test]
        public void Detector_AfterLose_DoesNotCompare()
        {
            var detector = new RecenterJumpDetector();
            Step(detector, new Vector3(0.5f, 0.8f, 0.5f), 0f, 0.0, out _);
            detector.Lose();
            Assert.That(Step(detector, new Vector3(0f, 1.2f, 0f), 120f, 0.011, out _), Is.False);
            Assert.That(Step(detector, new Vector3(0f, 1.2f, 0f), 120f, 0.022, out _), Is.False);
        }

        [Test]
        public void Detector_AfterSdkNotice_FindsSmallJump()
        {
            var detector = new RecenterJumpDetector();
            Step(detector, new Vector3(0.02f, 1.15f, 0.02f), 6f, 0.0, out _);
            // 小さな跳び（6 cm・6°）：通知がなければ気づかない
            Assert.That(Step(detector, new Vector3(0.02f, 1.15f, -0.04f), 0f, 0.011, out _), Is.False);
            detector.Notify("xr", 0.015);
            Assert.That(detector.IsArmed(0.02), Is.True);
            Assert.That(Step(detector, new Vector3(0f, 1.15f, 0f), 0f, 0.022, out string trigger), Is.True);
            Assert.That(trigger, Is.EqualTo("xr+jump"));
            Assert.That(detector.IsArmed(0.03), Is.False, "気づいたら通知の待ちを解く");
        }

        [Test]
        public void Detector_SdkNotice_ExpiresAndMergesSources()
        {
            var detector = new RecenterJumpDetector();
            detector.Notify("ovr", 0.0);
            detector.Notify("xr", 0.1);
            detector.Notify("xr", 0.2);
            Assert.That(detector.ArmedBy(0.3), Is.EqualTo("ovr+xr"));
            Assert.That(detector.IsArmed(0.2 + detector.armedSeconds + 0.01), Is.False);
            Assert.That(detector.ArmedBy(0.2 + detector.armedSeconds + 0.01), Is.EqualTo(""));
        }

        // ---- システムの正面リセットを受け止めて合わせ直す ----

        // HMD を 72 Hz で追跡しているつもりで、カメラの基準（rig）の子としての頭（local）を渡す。合わせ直したら rig を動かす
        sealed class Sim
        {
            public readonly SystemRecenterHandler handler = new SystemRecenterHandler();
            public Pose rig = new Pose(Vector3.zero, Quaternion.identity);
            public double time;
            public Vector2 seat = Vector2.zero;

            public Pose Head(Pose local) => HeadWorld(rig, local);

            public bool Step(Pose local, bool tracked = true, double dt = 1.0 / 72)
            {
                time += dt;
                bool moved = handler.Process(tracked, local, Head(local), rig, seat, time, out var newRig);
                if (moved) rig = newRig;
                return moved;
            }

            public void Run(Pose local, double seconds)
            {
                for (double t = 0; t < seconds; t += 1.0 / 72) Step(local);
            }
        }

        static Pose Local(float x, float y, float z, float yaw) => new Pose(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));

        [Test]
        public void System_SinkToFloor_RestoresHeightAndFacesForward()
        {
            var sim = new Sim();
            var seated = Local(0.3f, 1.16f, -0.2f, -70f);
            sim.Run(seated, 2.0);
            var before = sim.Head(seated);
            // Meta ボタン：頭が原点・床の高さ・前向きに跳ぶ
            var sunk = Local(0f, 0.01f, 0f, 0f);
            Assert.That(sim.Step(sunk), Is.True);
            var after = sim.Head(sunk);
            AssertNear(new Vector3(0f, before.position.y, 0f), after.position);
            Assert.That(Mathf.Abs(ViewAlignment.Heading(after.rotation)), Is.LessThan(0.01f));
            // まとめている間は取り出さない。mergeSeconds たったら1つ
            Assert.That(sim.handler.TryFlush(sim.time + 0.1, false, out _), Is.False);
            Assert.That(sim.handler.TryFlush(sim.time + sim.handler.mergeSeconds + 0.01, false, out var result), Is.True);
            Assert.That(result.source, Is.EqualTo(ViewResetSources.System));
            Assert.That(result.trigger, Is.EqualTo("jump"));
            Assert.That(result.count, Is.EqualTo(1));
            Assert.That(result.heightCorrection, Is.EqualTo(1.15f).Within(1e-3f));
            AssertNear(before.position, result.headBefore);
            Assert.That(result.yawBefore, Is.EqualTo(-70f).Within(0.01f));
            Assert.That(result.yawChange, Is.EqualTo(70f).Within(0.01f));
            Assert.That(sim.handler.TryFlush(sim.time + 5, false, out _), Is.False, "取り出したら空");
        }

        [Test]
        public void System_JumpInSeveralSteps_MergesIntoOne_KeepingFirstHeight()
        {
            var sim = new Sim();
            var seated = Local(-0.2f, 1.2f, 0.1f, 40f);
            sim.Run(seated, 2.0);
            Assert.That(sim.Step(Local(0f, 0.01f, 0f, 0f)), Is.True);
            sim.Step(Local(0f, 0.01f, 0f, 0f));
            // 次の空間の変わり目でもう一度跳ぶ（床の高さはそのまま、位置と向きが変わる）
            var second = Local(0.5f, 0.02f, 0.4f, 90f);
            Assert.That(sim.Step(second), Is.True);
            var after = sim.Head(second);
            Assert.That(after.position.y, Is.EqualTo(1.2f).Within(1e-3f), "最初の跳びの前の高さのまま");
            Assert.That(new Vector2(after.position.x, after.position.z).magnitude, Is.LessThan(1e-3f));
            Assert.That(sim.handler.TryFlush(sim.time + 1, false, out var result), Is.True);
            Assert.That(result.count, Is.EqualTo(2));
            // 1回目で 1.19 m 上げ、2回目は跳んだ先がわずかに高かったので 1 cm 下げた
            Assert.That(result.heightCorrection, Is.EqualTo(1.18f).Within(2e-3f));
        }

        [Test]
        public void System_StartupJump_IsIgnored()
        {
            // 起動のとき：アンカーが原点にあってから本来の位置へ跳ぶ
            var sim = new Sim();
            sim.Step(Local(0f, 0f, 0f, 0f));
            sim.Step(Local(0f, 0f, 0f, 0f));
            Assert.That(sim.Step(Local(0.4f, 1.1f, 0.3f, 120f)), Is.False);
            sim.Run(Local(0.4f, 1.1f, 0.3f, 120f), 1.5);
            Assert.That(sim.handler.Pending, Is.False);
            Assert.That(sim.rig.position, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void System_AfterTrackingLoss_JumpIsIgnored()
        {
            // HMD を外して置き、かぶり直した：追跡が途切れたので比べない
            var sim = new Sim();
            sim.Run(Local(0f, 1.15f, 0f, 0f), 2.0);
            sim.Step(Local(0.6f, 0.8f, 0.6f, 90f), tracked: false);
            Assert.That(sim.Step(Local(0f, 1.15f, 0f, 0f)), Is.False);
            sim.Run(Local(0f, 1.15f, 0f, 0f), 2.0);
            Assert.That(sim.handler.Pending, Is.False);
        }

        [Test]
        public void System_ImplausibleHeightBefore_KeepsCurrentHeight()
        {
            // 跳ぶ前の高さがありえないほど低い（追跡し始めの乱れなど）：今の高さのまま向きと位置だけ合わせる
            var sim = new Sim();
            sim.Run(Local(0.1f, 0.1f, 0.1f, 0f), 2.0);
            var jumped = Local(0.5f, 1.1f, 0.5f, 60f);
            Assert.That(sim.Step(jumped), Is.True);
            var after = sim.Head(jumped);
            Assert.That(after.position.y, Is.EqualTo(1.1f).Within(1e-3f));
            Assert.That(Mathf.Abs(ViewAlignment.Heading(after.rotation)), Is.LessThan(0.01f));
        }

        [Test]
        public void System_Disabled_DoesNotMoveRig()
        {
            var sim = new Sim();
            sim.handler.enabled = false;
            sim.Run(Local(0f, 1.15f, 0f, 30f), 2.0);
            Assert.That(sim.Step(Local(0f, 0.01f, 0f, 0f)), Is.False);
            Assert.That(sim.rig.position, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void System_AfterAppReset_NoFalseJump()
        {
            // アプリの正面リセットでカメラの基準を動かしても、トラッキングの空間の頭は変わらないので跳びとみなさない
            var sim = new Sim();
            var seated = Local(0.3f, 1.16f, -0.2f, -70f);
            sim.Run(seated, 2.0);
            sim.rig = ViewAlignment.AlignRig(sim.rig, sim.Head(seated), Vector2.zero, sim.Head(seated).position.y, out _);
            sim.handler.Remember(sim.Head(seated));
            sim.Run(seated, 1.0);
            Assert.That(sim.handler.Pending, Is.False);
        }
    }
}
