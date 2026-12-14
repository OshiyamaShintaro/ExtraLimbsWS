using System.Collections.Generic;
using System.Linq;
using ExtraLimb.Core;
using ExtraLimb.Experiment;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>
    /// 追加肢を左右2本とも使う（2026-12-09）：トラッカー6台（左右の肩・膝・足首）での付け方、左右別々の可動域、
    /// ターゲットの左右の受け持ち。
    /// </summary>
    public class BothLimbsTests
    {
        const float Tol = 1e-4f;

        static readonly List<ConditionSequence.Option> AttachPoints = new List<ConditionSequence.Option>
        {
            new ConditionSequence.Option("shoulder_top", "肩の上"),
            new ConditionSequence.Option("flank", "脇腹"),
            new ConditionSequence.Option("head", "頭部"),
        };

        static ConditionPlan Plan(string id, params BodySite[] sites) =>
            ConditionSequence.Build(id, AttachPoints, sites, site => new List<ConditionSequence.Option> { new ConditionSequence.Option("m", "型") });

        static readonly BodySite[] ThreeSites = { BodySite.RightAnkle, BodySite.RightKnee, BodySite.RightShoulder };

        // ---- 条件とトラッカーの組 ----

        [Test]
        public void ThreeSites_MakeNineConditionsInThreeBlocks_WithSixLatinRows()
        {
            var plan = Plan("P01", ThreeSites);
            Assert.That(plan.Count, Is.EqualTo(9));
            Assert.That(plan.BlockCount, Is.EqualTo(3));
            Assert.That(plan.latinRowCount, Is.EqualTo(6), "奇数の3部位のつり合いの取れたラテン方格は6通り");
        }

        [Test]
        public void SixTrackers_CoverAllSitesInOneGroup()
        {
            var plan = Plan("P01", ThreeSites);
            var groups = ConditionRunner.TrackerGroups(plan, 6);
            Assert.That(groups.Count, Is.EqualTo(1), "6台なら付け替えない");
            Assert.That(groups[0], Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void FourTrackers_WithFourSites_SwapAfterTwoBlocks()
        {
            var plan = Plan("P01", BodySite.RightAnkle, BodySite.RightKnee, BodySite.RightShoulder, BodySite.RightElbow);
            var groups = ConditionRunner.TrackerGroups(plan, 4);
            Assert.That(groups.Count, Is.EqualTo(2), "4台で4部位なら、今までどおり前半2ブロックと後半2ブロック");
            Assert.That(groups[0], Is.EqualTo(new[] { 0, 1 }));
            Assert.That(groups[1], Is.EqualTo(new[] { 2, 3 }));
        }

        // ---- 可動域を左右別々に測る ----

        [Test]
        public void RangeRun_BothSides_MeasuresRestOnce_ThenRight_ThenLeft()
        {
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightShoulder, AxisMapping.Identity, false, bothSides: true), Is.True);
            var steps = run.Steps.Select(s => (s.pose.id, s.side)).ToList();
            Assert.That(steps[0], Is.EqualTo(("shoulder_rest", RangeSide.Both)));
            Assert.That(steps.Skip(1).Take(4).All(s => s.side == RangeSide.Right), Is.True);
            Assert.That(steps.Skip(5).Take(4).All(s => s.side == RangeSide.Left), Is.True);
            Assert.That(run.Count, Is.EqualTo(9));

            // 右の記録は右の値、左の記録は左の値だけ
            var r = new InputChannels(new Vector3(0f, 0.05f, 0f), Vector3.zero);
            var l = new InputChannels(new Vector3(0f, 0.03f, 0f), Vector3.zero);
            run.Capture(r, l);                                   // 楽な姿勢：両方 0
            for (int i = 0; i < 4; i++) run.Capture(r, l);        // 右
            for (int i = 0; i < 4; i++) run.Capture(r, l);        // 左
            var right = run.Build("t");
            var left = run.BuildLeft("t");
            Assert.That(right.site, Is.EqualTo(BodySite.RightShoulder));
            Assert.That(left.site, Is.EqualTo(BodySite.LeftShoulder));
            Assert.That(right.poses.Count, Is.EqualTo(5));
            Assert.That(left.poses.Count, Is.EqualTo(5));
            Assert.That(right.Find("shoulder_up").translation.y, Is.EqualTo(0.05f).Within(Tol));
            Assert.That(left.Find("shoulder_up").translation.y, Is.EqualTo(0.03f).Within(Tol));
            Assert.That(left.Find("shoulder_rest").translation, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void RangeRun_BothSides_ExtendsRightLegThenLeft()
        {
            // 足首：楽な姿勢だけ両脚で、「足を伸ばす」（前の向きも測る）は右脚・左脚の順に1本ずつ、その後に片側の残り（2026-12-14）
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightAnkle, AxisMapping.Identity, true, bothSides: true), Is.True);
            var steps = run.Steps.Select(s => (s.pose.id, s.side)).ToList();
            Assert.That(steps, Is.EqualTo(new[]
            {
                ("ankle_down", RangeSide.Both), ("ankle_extend", RangeSide.Right), ("ankle_extend", RangeSide.Left),
                ("ankle_right", RangeSide.Right), ("ankle_inward", RangeSide.Right),
                ("ankle_right", RangeSide.Left), ("ankle_inward", RangeSide.Left),
            }));
            // 前の向きは最後に伸ばす左脚で決まる
            Assert.That(run.IsLastLegExtension(1), Is.False);
            Assert.That(run.IsLastLegExtension(2), Is.True);
            Assert.That(run.IsLastLegExtension(3), Is.False, "脚を伸ばす歩ではない");
        }

        [Test]
        public void RangeRun_BothSides_Knee_ExtendsLegsBeforeOtherPoses()
        {
            // 膝（並進の型、前の向きも測る）：前の向きのためだけの「膝を伸ばす」も1本ずつ、右と左の残りの姿勢より前
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightKnee, AxisMapping.Identity, true, bothSides: true), Is.True);
            var steps = run.Steps.Select(s => (s.pose.id, s.side)).ToList();
            Assert.That(steps.Take(3), Is.EqualTo(new[]
            {
                ("knee_down", RangeSide.Both), ("knee_extend_front", RangeSide.Right), ("knee_extend_front", RangeSide.Left),
            }));
            Assert.That(steps.Skip(3).Take(4).All(s => s.side == RangeSide.Right), Is.True);
            Assert.That(steps.Skip(7).All(s => s.side == RangeSide.Left), Is.True);
            Assert.That(steps.Skip(7).Select(s => s.id), Is.EqualTo(new[] { "knee_forward", "knee_raise", "knee_right", "knee_inward" }), "片脚ずつ、横へ開いた次に内側へ閉じる");
            Assert.That(steps.Count(s => s.side == RangeSide.Both), Is.EqualTo(1), "両脚を一度に動かす歩は楽な姿勢だけ");
        }

        [Test]
        public void RangeRun_RightOnly_WithLeftLegForward_AddsLeftExtensionWithoutRecord()
        {
            // 右だけを測るときも、前の向きのために左脚も伸ばしてもらう（左の記録はしない）
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightAnkle, AxisMapping.Identity, true, bothSides: false, leftLegForward: true), Is.True);
            var steps = run.Steps.Select(s => (s.pose.id, s.side)).ToList();
            Assert.That(steps, Is.EqualTo(new[]
            {
                ("ankle_down", RangeSide.Right), ("ankle_extend", RangeSide.Right), ("ankle_extend", RangeSide.Left), ("ankle_right", RangeSide.Right),
                ("ankle_inward", RangeSide.Right),
            }));
            run.Capture(InputChannels.Zero);
            run.Capture(new InputChannels(new Vector3(0f, 0.2f, 0.3f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(9f, 9f, 9f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(0.12f, 0f, 0f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(-0.03f, 0f, 0f), Vector3.zero));
            var right = run.Build("t");
            Assert.That(right.poses.Select(r => r.poseId), Is.EqualTo(new[] { "ankle_down", "ankle_extend", "ankle_right", "ankle_inward" }));
            Assert.That(right.Find("ankle_extend").translation.z, Is.EqualTo(0.3f).Within(Tol), "左脚の歩の値は右に入らない");
            Assert.That(run.BuildLeft("t"), Is.Null);
        }

        [Test]
        public void RangeRun_ReplaceRight_RerecordsTheEarlierLeg()
        {
            // 右脚を伸ばした値は前の向きが決まる前に記録するので、左脚の後で記録し直す
            var run = new RangeCalibrationRun();
            run.Begin(BodySite.RightAnkle, AxisMapping.Identity, true, bothSides: true);
            run.Capture(InputChannels.Zero, InputChannels.Zero);
            run.Capture(new InputChannels(new Vector3(0.05f, 0.2f, 0.28f), Vector3.zero), InputChannels.Zero);
            run.Capture(InputChannels.Zero, new InputChannels(new Vector3(-0.04f, 0.18f, 0.3f), Vector3.zero));
            Assert.That(run.ReplaceRight(1, new InputChannels(new Vector3(0f, 0.2f, 0.29f), Vector3.zero)), Is.True);
            Assert.That(run.ReplaceRight(2, InputChannels.Zero), Is.False, "左脚の歩には右の記録がない");
            Assert.That(run.ReplaceRight(3, InputChannels.Zero), Is.False, "まだ記録していない歩");
            Assert.That(run.ReplaceLeft(2, new InputChannels(new Vector3(0f, 0.18f, 0.31f), Vector3.zero)), Is.True);
            run.Capture(new InputChannels(new Vector3(0.12f, 0f, 0f), Vector3.zero), InputChannels.Zero);
            run.Capture(new InputChannels(new Vector3(-0.03f, 0f, 0f), Vector3.zero), InputChannels.Zero);
            run.Capture(InputChannels.Zero, new InputChannels(new Vector3(-0.1f, 0f, 0f), Vector3.zero));
            run.Capture(InputChannels.Zero, new InputChannels(new Vector3(0.02f, 0f, 0f), Vector3.zero));
            var right = run.Build("t");
            var left = run.BuildLeft("t");
            Assert.That(right.Find("ankle_extend").translation.x, Is.EqualTo(0f).Within(Tol));
            Assert.That(right.Find("ankle_extend").translation.z, Is.EqualTo(0.29f).Within(Tol));
            Assert.That(left.Find("ankle_extend").translation.z, Is.EqualTo(0.31f).Within(Tol));
            Assert.That(right.Find("ankle_inward").translation.x, Is.EqualTo(-0.03f).Within(Tol));
            Assert.That(left.Find("ankle_inward").translation.x, Is.EqualTo(0.02f).Within(Tol), "左脚を内側（右）へ閉じた");
            Assert.That(right.poses.Count, Is.EqualTo(4));
            Assert.That(left.poses.Count, Is.EqualTo(4));
        }

        [Test]
        public void RangeRun_RightOnly_KeepsOldBehaviour()
        {
            var run = new RangeCalibrationRun();
            Assert.That(run.Begin(BodySite.RightAnkle), Is.True);
            Assert.That(run.BothSides, Is.False);
            Assert.That(run.Steps.All(s => s.side == RangeSide.Right), Is.True);
            run.Capture(InputChannels.Zero);
            run.Capture(new InputChannels(new Vector3(0f, 0.2f, 0.3f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(0.12f, 0f, 0f), Vector3.zero));
            run.Capture(new InputChannels(new Vector3(-0.03f, 0f, 0f), Vector3.zero));
            Assert.That(run.Build("t"), Is.Not.Null);
            Assert.That(run.BuildLeft("t"), Is.Null, "右だけなら左は作らない");
        }

        [Test]
        public void PromptFor_NamesTheSide()
        {
            var shrug = RangeRecipes.For(BodySite.RightShoulder).First(p => p.id == "shoulder_up");
            Assert.That(RangeRecipes.PromptFor(shrug, RangeSide.Right), Is.EqualTo("右肩をできるだけ上へすくめてください"));
            Assert.That(RangeRecipes.PromptFor(shrug, RangeSide.Left), Is.EqualTo("左肩をできるだけ上へすくめてください"));
            Assert.That(RangeRecipes.PromptFor(shrug, RangeSide.Both), Is.EqualTo(shrug.prompt));
            var open = RangeRecipes.For(BodySite.RightAnkle).First(p => p.id == "ankle_right");
            Assert.That(RangeRecipes.PromptFor(open, RangeSide.Left), Is.EqualTo("足を床につけたまま、左脚を左へ45°くらい開いてください"));
            Assert.That(RangeRecipes.NameFor(open, RangeSide.Right), Is.EqualTo("右：横へ45°開く"));
            // 内側へ閉じる（2026-12-14）
            var close = RangeRecipes.For(BodySite.RightKnee).First(p => p.id == "knee_inward");
            Assert.That(RangeRecipes.PromptFor(close, RangeSide.Right), Is.EqualTo("足を床につけたまま、右脚を内側へ10°くらい閉じてください"));
            Assert.That(RangeRecipes.PromptFor(close, RangeSide.Left), Is.EqualTo("足を床につけたまま、左脚を内側へ10°くらい閉じてください"));
            Assert.That(RangeRecipes.NameFor(close, RangeSide.Left), Is.EqualTo("左：内側へ10°閉じる"));
            // 脚を伸ばす姿勢は1本ずつなので、伸ばす脚を名指しする（2026-12-14）
            var extend = RangeRecipes.For(BodySite.RightKnee).First(p => p.id == "knee_extend");
            Assert.That(RangeRecipes.PromptFor(extend, RangeSide.Right), Is.EqualTo("右膝を伸ばして、右足を前へ伸ばしてください"));
            Assert.That(RangeRecipes.PromptFor(extend, RangeSide.Left), Is.EqualTo(ConditionRunner.ForwardExtendLeftPrompt));
            var ankleExtend = RangeRecipes.For(BodySite.RightAnkle).First(p => p.id == "ankle_extend");
            Assert.That(RangeRecipes.PromptFor(ankleExtend, RangeSide.Right), Is.EqualTo(ConditionRunner.ForwardExtendRightPrompt));
        }

        [Test]
        public void Axes_LeftMeasuredRange_FlipsTheLateralEnds()
        {
            // 左足首：外（左）へ開くと x が負。左の追加肢の型（並進は鏡に写しても同じ）で、左右の軸は高い側が楽な姿勢の片側の軸になる
            var left = new SiteRange
            {
                site = BodySite.LeftAnkle,
                poses = new List<RangePoseRecord>
                {
                    new RangePoseRecord("ankle_down", InputChannels.Zero),
                    new RangePoseRecord("ankle_extend", new InputChannels(new Vector3(0f, 0.2f, 0.3f), Vector3.zero)),
                    new RangePoseRecord("ankle_right", new InputChannels(new Vector3(-0.12f, 0f, 0f), Vector3.zero)),
                    new RangePoseRecord("ankle_inward", new InputChannels(new Vector3(0.03f, 0f, 0f), Vector3.zero)),
                },
            };
            var mapping = AxisMapping.Identity.Mirrored();
            var axes = RangeCalibration.Axes(left, mapping, false);
            Assert.That(axes[0].calibrated && axes[0].proportional, Is.True);
            Assert.That(axes[0].neutralEnd, Is.EqualTo(RangeEnd.High), "左の追加肢では右（内側）の端を、内側へ閉じた姿勢まで広げる");
            Assert.That(axes[0].uLow, Is.EqualTo(-0.12f).Within(Tol));
            Assert.That(axes[0].uHigh, Is.EqualTo(0.03f).Within(Tol), "左脚を内側（右）へ閉じた");
            Assert.That(RangeCalibration.Validate(left, mapping, RangeCalibration.MinRangeMeters(left.site), out string error), Is.True, error);

            // 同じ動きを右で測って鏡に写したもの（今までの左）と同じ可動域になる
            var right = new SiteRange
            {
                site = BodySite.RightAnkle,
                poses = new List<RangePoseRecord>
                {
                    new RangePoseRecord("ankle_down", InputChannels.Zero),
                    new RangePoseRecord("ankle_extend", new InputChannels(new Vector3(0f, 0.2f, 0.3f), Vector3.zero)),
                    new RangePoseRecord("ankle_right", new InputChannels(new Vector3(0.12f, 0f, 0f), Vector3.zero)),
                    new RangePoseRecord("ankle_inward", new InputChannels(new Vector3(-0.03f, 0f, 0f), Vector3.zero)),
                },
            };
            var mirrored = RangeCalibration.Axes(right, mapping, true);
            for (int axis = 0; axis < 3; axis++)
            {
                Assert.That(mirrored[axis].neutralEnd, Is.EqualTo(axes[axis].neutralEnd), $"軸 {axis}");
                Assert.That(mirrored[axis].uLow, Is.EqualTo(axes[axis].uLow).Within(Tol), $"軸 {axis}");
                Assert.That(mirrored[axis].uHigh, Is.EqualTo(axes[axis].uHigh).Within(Tol), $"軸 {axis}");
            }
        }

        // ---- ターゲットの左右の受け持ち ----

        // 正中 x=0 の円（半径 0.4、8か所）
        static List<Vector3> Ring()
        {
            var list = new List<Vector3>();
            for (int k = 0; k < 8; k++)
            {
                float angle = Mathf.PI * 0.5f - k * Mathf.PI / 4f;
                list.Add(new Vector3(0.4f * Mathf.Cos(angle), 1f + 0.4f * Mathf.Sin(angle), 0.5f));
            }
            return list;
        }

        [Test]
        public void SideTargets_KeepOwnSideAndCenter_WithOverlap()
        {
            var ring = Ring();
            var right = RangeGains.SideTargets(ring, new Vector3(0f, 1f, 0.5f), Vector3.right, left: false, overlap: 0.05f);
            // 右側の3つ（右上・右・右下）＋真ん中の2つ（上・下）＋真ん中を左へ 5 cm ずらした2点
            Assert.That(right.Count, Is.EqualTo(7));
            Assert.That(right.Min(t => t.x), Is.EqualTo(-0.05f).Within(Tol), "内側の端は正中から 5 cm 左");
            Assert.That(right.Max(t => t.x), Is.EqualTo(0.4f).Within(Tol));
            Assert.That(right.Min(t => t.y), Is.EqualTo(0.6f).Within(Tol), "上下の範囲は全部のときと同じ");
            Assert.That(right.Max(t => t.y), Is.EqualTo(1.4f).Within(Tol));

            var left = RangeGains.SideTargets(ring, new Vector3(0f, 1f, 0.5f), Vector3.right, left: true, overlap: 0.05f);
            Assert.That(left.Count, Is.EqualTo(7));
            Assert.That(left.Max(t => t.x), Is.EqualTo(0.05f).Within(Tol));
            Assert.That(left.Min(t => t.x), Is.EqualTo(-0.4f).Within(Tol));

            var noOverlap = RangeGains.SideTargets(ring, new Vector3(0f, 1f, 0.5f), Vector3.right, left: false, overlap: 0f);
            Assert.That(noOverlap.Count, Is.EqualTo(5));
        }

        [Test]
        public void SideTargets_OneSidedLateralAxis_RestsNearTheCenter()
        {
            // 足首の左右（楽な姿勢が内側の端の片側の軸）：全部を受け持つと楽な姿勢の手先は反対側の端の外、受け持てば正中の少し先
            var axes = new RangeAxis[3];
            axes[0] = new RangeAxis { calibrated = true, oneSided = true, neutralEnd = RangeEnd.Low, uLow = 0f, uHigh = 0.12f };
            var ring = Ring();
            var all = RangeGains.Compute(axes, Vector3.zero, ring, 0.8f, 0.05f);
            var side = RangeGains.Compute(axes, Vector3.zero, RangeGains.SideTargets(ring, new Vector3(0f, 1f, 0.5f), Vector3.right, false, 0.05f), 0.8f, 0.05f);
            Assert.That(all.restOffset.x, Is.LessThan(-0.4f), "全部を受け持つと、右の追加肢の休めの手先は左端より外");
            Assert.That(side.restOffset.x, Is.GreaterThan(-0.15f).And.LessThan(-0.05f), "受け持てば、正中から 5 cm 先より少し外");
            Assert.That(side.gainPositive.x, Is.LessThan(all.gainPositive.x), "受け持つ範囲が狭い分ゲインが小さい");
        }

        // ---- 左右で受け持つときの内側の端（2026-12-14） ----

        static List<Vector3> SideRing(bool left) => RangeGains.SideTargets(Ring(), new Vector3(0f, 1f, 0.5f), Vector3.right, left, 0.05f);

        [Test]
        public void Split_InwardPoseReachesInnerEdge_AndStopsThere()
        {
            // 右の追加肢：内側へ閉じる −3 cm 〜 横へ開く +12 cm を、内側の端（正中から 5 cm 左）〜右の端（+40 cm）に1つのゲインで合わせる。
            // 内側の端には余裕を取らない（真ん中の列の 5 cm 先なので、その分が余裕）、右の端は横へ開いた姿勢より 1.5 cm 手前
            var axes = new RangeAxis[3];
            axes[0] = new RangeAxis { calibrated = true, proportional = true, neutralEnd = RangeEnd.Low, uLow = -0.03f, uHigh = 0.12f };
            var gains = RangeGains.Compute(axes, Vector3.zero, SideRing(false), 0.8f, 0.05f, null, 0, RangeEnd.Low);

            Assert.That(gains.gainPositive.x, Is.EqualTo(gains.gainNegative.x));
            Assert.That(gains.gainPositive.x, Is.EqualTo(0.45f / (0.9f * 0.15f)).Within(1e-4f));
            Assert.That(gains.Apply(Vector3.zero, new Vector3(-0.03f, 0f, 0f), 1f).x, Is.EqualTo(-0.05f).Within(Tol), "内側へ閉じた姿勢で内側の端");
            Assert.That(gains.Apply(Vector3.zero, new Vector3(0.105f, 0f, 0f), 1f).x, Is.EqualTo(0.4f).Within(Tol), "横へ開いた姿勢より 1.5 cm 手前で右の端");
            Assert.That(gains.restOffset.x, Is.EqualTo(0.05f).Within(1e-4f), "楽な姿勢の手先は正中より右（自分の側）");
            Assert.That(gains.Apply(Vector3.zero, new Vector3(-0.1f, 0f, 0f), 1f).x, Is.EqualTo(-0.05f).Within(Tol), "それより内へ閉じても、内側の端で止まる");
            Assert.That(gains.Apply(Vector3.zero, new Vector3(0.2f, 0f, 0f), 1f).x, Is.GreaterThan(0.4f), "外側は止めない");
            Assert.That(gains.LimitSide(0), Is.EqualTo(-1));
            StringAssert.Contains("左は -5.0 cm まで", gains.Describe());
        }

        [Test]
        public void Split_LeftLimb_StopsAtTheRightInnerEdge()
        {
            // 左の追加肢：内側は右（高い側）。左脚を内側（右）へ閉じる +3 cm 〜 左へ開く −12 cm
            var axes = new RangeAxis[3];
            axes[0] = new RangeAxis { calibrated = true, proportional = true, neutralEnd = RangeEnd.High, uLow = -0.12f, uHigh = 0.03f };
            var gains = RangeGains.Compute(axes, Vector3.zero, SideRing(true), 0.8f, 0.05f, null, 0, RangeEnd.High);

            Assert.That(gains.Apply(Vector3.zero, new Vector3(0.03f, 0f, 0f), 1f).x, Is.EqualTo(0.05f).Within(Tol));
            Assert.That(gains.Apply(Vector3.zero, new Vector3(-0.105f, 0f, 0f), 1f).x, Is.EqualTo(-0.4f).Within(Tol));
            Assert.That(gains.restOffset.x, Is.EqualTo(-0.05f).Within(1e-4f), "楽な姿勢の手先は正中より左");
            Assert.That(gains.Apply(Vector3.zero, new Vector3(0.1f, 0f, 0f), 1f).x, Is.EqualTo(0.05f).Within(Tol), "内側の端で止まる");
            Assert.That(gains.LimitSide(0), Is.EqualTo(1));
        }

        [Test]
        public void Split_SavedBeforeInwardPose_RestsAtInnerEdge()
        {
            // 内側へ閉じる姿勢を測る前の記録（楽な姿勢が内側の端）：楽な姿勢でちょうど内側の端、そこより内へは動かない
            var axes = new RangeAxis[3];
            axes[0] = new RangeAxis { calibrated = true, oneSided = true, neutralEnd = RangeEnd.Low, uLow = 0f, uHigh = 0.12f };
            var gains = RangeGains.Compute(axes, Vector3.zero, SideRing(false), 0.8f, 0.05f, null, 0, RangeEnd.Low);

            Assert.That(gains.restOffset.x, Is.EqualTo(-0.05f).Within(1e-4f));
            Assert.That(gains.Apply(Vector3.zero, new Vector3(0.108f, 0f, 0f), 1f).x, Is.EqualTo(0.4f).Within(Tol), "横へ開いた姿勢の 90% で右の端");
            Assert.That(gains.Apply(Vector3.zero, new Vector3(-0.02f, 0f, 0f), 1f).x, Is.EqualTo(-0.05f).Within(Tol));
        }

        [Test]
        public void Split_HandsOverlapOnlyInTheCenterBand()
        {
            // 左右の脚をどう動かしても、右の手先は −5 cm より右、左の手先は +5 cm より左（重なりは真ん中の 10 cm だけ）
            var right = new RangeAxis[3];
            right[0] = new RangeAxis { calibrated = true, proportional = true, neutralEnd = RangeEnd.Low, uLow = -0.03f, uHigh = 0.12f };
            var left = new RangeAxis[3];
            left[0] = new RangeAxis { calibrated = true, proportional = true, neutralEnd = RangeEnd.High, uLow = -0.12f, uHigh = 0.03f };
            var rightGains = RangeGains.Compute(right, Vector3.zero, SideRing(false), 0.8f, 0.05f, null, 0, RangeEnd.Low);
            var leftGains = RangeGains.Compute(left, Vector3.zero, SideRing(true), 0.8f, 0.05f, null, 0, RangeEnd.High);
            for (float u = -0.3f; u <= 0.3f; u += 0.01f)
            {
                Assert.That(rightGains.Apply(Vector3.zero, new Vector3(u, 0f, 0f), 1f).x, Is.GreaterThanOrEqualTo(-0.05f - Tol));
                Assert.That(leftGains.Apply(Vector3.zero, new Vector3(u, 0f, 0f), 1f).x, Is.LessThanOrEqualTo(0.05f + Tol));
            }
        }

        [Test]
        public void AxisGains_WithoutLimitField_DoesNotStop()
        {
            // 前に保存した設定（limitSide がない）を読んでも止めない
            var gains = JsonUtility.FromJson<AxisGains>("{\"calibrated\":[true,false,false],\"gainPositive\":{\"x\":2,\"y\":0,\"z\":0},\"gainNegative\":{\"x\":2,\"y\":0,\"z\":0}}");
            Assert.That(gains.LimitSide(0), Is.EqualTo(0));
            Assert.That(gains.Apply(Vector3.zero, new Vector3(-0.5f, 0f, 0f), 1f).x, Is.EqualTo(-1f).Within(Tol));
        }
    }
}
