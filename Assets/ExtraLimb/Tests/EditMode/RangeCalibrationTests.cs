using System.Collections.Generic;
using ExtraLimb.Core;
using ExtraLimb.Experiment;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>可動域のキャリブレーション（2026-12-02）：姿勢の並び、端の割り当て、検証、左右の反転、保存。</summary>
    public class RangeCalibrationTests
    {
        const float Tol = 1e-5f;

        static SiteRange Ankle(Vector3 extend, Vector3 left, Vector3 right) => new SiteRange
        {
            site = BodySite.RightAnkle,
            poses = new List<RangePoseRecord>
            {
                new RangePoseRecord("ankle_down", InputChannels.Zero),
                new RangePoseRecord("ankle_extend", new InputChannels(extend, Vector3.zero)),
                new RangePoseRecord("ankle_left", new InputChannels(left, Vector3.zero)),
                new RangePoseRecord("ankle_right", new InputChannels(right, Vector3.zero)),
            },
        };

        static SiteRange TypicalAnkle() => Ankle(new Vector3(0f, 0.2f, 0.3f), new Vector3(-0.1f, 0f, 0f), new Vector3(0.12f, 0f, 0f));

        // ---- 姿勢の並び ----

        [Test]
        public void Recipes_FirstPoseIsNeutralAndElbowHasNone()
        {
            foreach (var site in new[] { BodySite.RightAnkle, BodySite.RightKnee, BodySite.RightShoulder })
            {
                var poses = RangeRecipes.For(site);
                Assert.That(poses.Count, Is.GreaterThanOrEqualTo(4), site.ToString());
                Assert.That(poses[0].neutral, Is.True, $"{site}：1つ目は楽な姿勢");
                for (int i = 1; i < poses.Count; i++) Assert.That(poses[i].neutral, Is.False);
            }
            Assert.That(RangeRecipes.Has(BodySite.RightElbow), Is.False);
            Assert.That(RangeRecipes.For(BodySite.LeftKnee), Is.SameAs(RangeRecipes.For(BodySite.RightKnee)), "左の部位は右と同じ並び");
        }

        // ---- 端の割り当て ----

        [Test]
        public void Axes_AnkleWithIdentity_OneSidedUpAndForward_TwoSidedRight()
        {
            var axes = RangeCalibration.Axes(TypicalAnkle(), AxisMapping.Identity, false);

            Assert.That(axes[0].calibrated && axes[1].calibrated && axes[2].calibrated, Is.True);
            Assert.That(axes[0].oneSided, Is.False);
            Assert.That(axes[0].uLow, Is.EqualTo(-0.1f).Within(Tol));
            Assert.That(axes[0].uHigh, Is.EqualTo(0.12f).Within(Tol));
            for (int axis = 1; axis < 3; axis++)
            {
                Assert.That(axes[axis].oneSided, Is.True, RangeCalibration.AxisName(axis));
                Assert.That(axes[axis].neutralEnd, Is.EqualTo(RangeEnd.Low));
                Assert.That(axes[axis].uLow, Is.EqualTo(0f).Within(Tol));
            }
            Assert.That(axes[1].uHigh, Is.EqualTo(0.2f).Within(Tol));
            Assert.That(axes[2].uHigh, Is.EqualTo(0.3f).Within(Tol));
        }

        [Test]
        public void Axes_ShoulderDoesNotMeasureRight()
        {
            var range = new SiteRange
            {
                site = BodySite.RightShoulder,
                poses = new List<RangePoseRecord>
                {
                    new RangePoseRecord("shoulder_rest", InputChannels.Zero),
                    new RangePoseRecord("shoulder_up", new InputChannels(new Vector3(0f, 0.06f, 0f), Vector3.zero)),
                    new RangePoseRecord("shoulder_down", new InputChannels(new Vector3(0f, -0.03f, 0f), Vector3.zero)),
                    new RangePoseRecord("shoulder_forward", new InputChannels(new Vector3(0f, 0f, 0.05f), Vector3.zero)),
                    new RangePoseRecord("shoulder_back", new InputChannels(new Vector3(0f, 0f, -0.04f), Vector3.zero)),
                },
            };
            var axes = RangeCalibration.Axes(range, AxisMapping.Identity, false);

            Assert.That(axes[0].calibrated, Is.False, "肩の左右は測らない（共通のゲイン）");
            Assert.That(axes[1].calibrated && !axes[1].oneSided, Is.True);
            Assert.That(axes[2].calibrated && !axes[2].oneSided, Is.True);
            Assert.That(axes[1].uLow, Is.EqualTo(-0.03f).Within(Tol));
            Assert.That(axes[2].uHigh, Is.EqualTo(0.05f).Within(Tol));
            Assert.That(RangeCalibration.Validate(range, AxisMapping.Identity, RangeCalibration.DefaultMinRangeMeters, out string error), Is.True, error);
        }

        [Test]
        public void Axes_UseTheMappingOfTheLimb()
        {
            // 膝の型：前 ← 前へ傾ける×(−1)、てこ 0.3 m。膝を伸ばす（すねが後ろへ傾く、rotation.x が負）で手先は前へ
            var mapping = new AxisMapping(
                new ChannelAssignment(InputChannel.MoveRight),
                new ChannelAssignment(InputChannel.MoveUp),
                new ChannelAssignment(InputChannel.TiltForward, -1f), 0.3f);
            var range = new SiteRange
            {
                site = BodySite.RightKnee,
                poses = new List<RangePoseRecord>
                {
                    new RangePoseRecord("knee_down", InputChannels.Zero),
                    new RangePoseRecord("knee_raise", new InputChannels(new Vector3(0f, 0.08f, 0f), Vector3.zero)),
                    new RangePoseRecord("knee_extend", new InputChannels(Vector3.zero, new Vector3(-1f, 0f, 0f))),
                    new RangePoseRecord("knee_left", new InputChannels(new Vector3(-0.1f, 0f, 0f), Vector3.zero)),
                    new RangePoseRecord("knee_right", new InputChannels(new Vector3(0.1f, 0f, 0f), Vector3.zero)),
                },
            };
            var axes = RangeCalibration.Axes(range, mapping, false);

            Assert.That(axes[2].oneSided, Is.True);
            Assert.That(axes[2].uHigh, Is.EqualTo(0.3f).Within(Tol));
            Assert.That(axes[1].uHigh, Is.EqualTo(0.08f).Within(Tol));
        }

        // ---- 検証 ----

        [Test]
        public void Validate_AcceptsTypicalRange()
        {
            Assert.That(RangeCalibration.Validate(TypicalAnkle(), AxisMapping.Identity, RangeCalibration.DefaultMinRangeMeters, out string error), Is.True, error);
        }

        [Test]
        public void Validate_RejectsSmallMovement()
        {
            var range = Ankle(new Vector3(0f, 0.01f, 0.3f), new Vector3(-0.1f, 0f, 0f), new Vector3(0.12f, 0f, 0f));
            Assert.That(RangeCalibration.Validate(range, AxisMapping.Identity, RangeCalibration.DefaultMinRangeMeters, out string error), Is.False);
            StringAssert.Contains("上下", error);
            StringAssert.Contains("足を伸ばす", error);
        }

        [Test]
        public void Validate_RejectsBothEndsOnSameSide()
        {
            var range = Ankle(new Vector3(0f, 0.2f, 0.3f), new Vector3(0.05f, 0f, 0f), new Vector3(0.12f, 0f, 0f));
            Assert.That(RangeCalibration.Validate(range, AxisMapping.Identity, RangeCalibration.DefaultMinRangeMeters, out string error), Is.False);
            StringAssert.Contains("左右", error);
        }

        [Test]
        public void Validate_RejectsMissingPose()
        {
            var range = TypicalAnkle();
            range.poses.RemoveAt(2);
            Assert.That(RangeCalibration.Validate(range, AxisMapping.Identity, RangeCalibration.DefaultMinRangeMeters, out string error), Is.False);
            StringAssert.Contains("左へ45°", error);
        }

        // ---- 左右の反転 ----

        [Test]
        public void Mirror_LeftLimbSwapsRightEnds()
        {
            var left = RangeCalibration.Axes(TypicalAnkle(), AxisMapping.Identity.Mirrored(), true);

            // 右の足首を右へ振った（+12 cm）のを鏡に写すと、左の足首を左へ振った動き（−12 cm）で、左の追加肢の低い端
            Assert.That(left[0].uLow, Is.EqualTo(-0.12f).Within(Tol));
            Assert.That(left[0].uHigh, Is.EqualTo(0.1f).Within(Tol));
            Assert.That(left[1].uHigh, Is.EqualTo(0.2f).Within(Tol));
            Assert.That(left[2].uHigh, Is.EqualTo(0.3f).Within(Tol));
            Assert.That(left[1].oneSided && left[2].oneSided, Is.True);
        }

        [Test]
        public void Mirror_MatchesMirroredMappingForRotationChannels()
        {
            // 右ひねり（TwistRight）で右へ動かす型：右の部位を右へひねった値を鏡に写すと、左の型では左へ（負）
            var mapping = new AxisMapping(new ChannelAssignment(InputChannel.TwistRight), default, default, 0.3f);
            var right = new InputChannels(Vector3.zero, new Vector3(0f, 0.5f, 0f));
            float uRight = mapping.Apply(right).x;
            float uLeft = mapping.Mirrored().Apply(RangeCalibration.Mirror(right)).x;
            Assert.That(uRight, Is.EqualTo(0.15f).Within(Tol));
            Assert.That(uLeft, Is.EqualTo(-uRight).Within(Tol));
        }

        // ---- 進行 ----

        [Test]
        public void Run_RecordsNeutralAsZeroAndCanGoBack()
        {
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.LeftAnkle), Is.True);
            Assert.That(run.Site, Is.EqualTo(BodySite.RightAnkle), "左の部位でも右として記録する");
            Assert.That(run.Current.neutral, Is.True);

            run.Capture(new InputChannels(new Vector3(0.3f, 0.3f, 0.3f), Vector3.one));
            Assert.That(run.Records[0].translation, Is.EqualTo(Vector3.zero), "楽な姿勢は 0");
            run.Capture(new InputChannels(new Vector3(0f, 0.2f, 0.3f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(0.5f, 0f, 0f), Vector3.zero));
            Assert.That(run.Back(), Is.True);
            Assert.That(run.Current.id, Is.EqualTo("ankle_left"));
            Assert.That(run.Records.Count, Is.EqualTo(2));
            run.Capture(new InputChannels(new Vector3(-0.1f, 0f, 0f), Vector3.zero));
            Assert.That(run.Build("x"), Is.Null, "終わるまで作らない");
            run.Capture(new InputChannels(new Vector3(0.12f, 0f, 0f), Vector3.zero));
            Assert.That(run.IsComplete, Is.True);

            var range = run.Build("2026-12-02T10:00:00");
            Assert.That(range.poses.Count, Is.EqualTo(4));
            Assert.That(range.Find("ankle_left").translation.x, Is.EqualTo(-0.1f).Within(Tol));
            run.Finish();
            Assert.That(run.IsActive, Is.False);
        }

        [Test]
        public void Run_DoesNotStartForElbow()
        {
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightElbow), Is.False);
            Assert.That(run.IsActive, Is.False);
        }

        // ---- 保存 ----

        [Test]
        public void Store_JsonRoundTrip()
        {
            var ankle = TypicalAnkle();
            ankle.measuredAt = "2026-12-02T10:00:00";
            string json = RangeCalibrationStore.ToJson("P01", new[] { ankle });
            var loaded = RangeCalibrationStore.FromJson(json);

            Assert.That(loaded.Count, Is.EqualTo(1));
            Assert.That(loaded[0].site, Is.EqualTo(BodySite.RightAnkle));
            Assert.That(loaded[0].measuredAt, Is.EqualTo("2026-12-02T10:00:00"));
            Assert.That(loaded[0].poses.Count, Is.EqualTo(4));
            Assert.That(loaded[0].Find("ankle_extend").translation.z, Is.EqualTo(0.3f).Within(Tol));
            Assert.That(RangeCalibrationStore.FromJson(""), Is.Empty);
        }

        [Test]
        public void Store_PathUsesSanitizedParticipantId()
        {
            StringAssert.EndsWith("P_01.json", RangeCalibrationStore.PathFor("P 01"));
            Assert.That(RangeCalibrationStore.PathFor("  "), Is.Null);
        }
    }
}
