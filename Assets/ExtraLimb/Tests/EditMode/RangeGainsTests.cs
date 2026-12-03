using System.Collections.Generic;
using ExtraLimb.Core;
using NUnit.Framework;
using UnityEngine;

namespace ExtraLimb.Tests.EditMode
{
    /// <summary>
    /// 可動域からの軸ごと・向きごとのゲイン（2026-12-02）。どの軸も、可動域の真ん中の reachFraction（既定 80%）にターゲットの範囲を合わせ、
    /// 両端に 10% ずつ余裕を残すこと（2026-12-03）。
    /// </summary>
    public class RangeGainsTests
    {
        const float Reach = 0.8f;
        const float Slack = 0.1f;
        const float Margin = 0.05f;
        const float Fallback = 2f;

        // 追加肢の根元の座標のターゲット：x は −0.3〜+0.4、y は 1.0〜1.5、z は 0.2〜0.5
        static readonly List<Vector3> Targets = new List<Vector3>
        {
            new Vector3(-0.3f, 1.2f, 0.3f),
            new Vector3(0.4f, 1.3f, 0.2f),
            new Vector3(0.1f, 1.0f, 0.5f),
            new Vector3(0f, 1.5f, 0.4f),
        };

        static readonly Vector3 Base = new Vector3(0.05f, 0.8f, 0.1f);

        static RangeAxis TwoSided(float uLow, float uHigh) => new RangeAxis { calibrated = true, uLow = uLow, uHigh = uHigh };

        static RangeAxis OneSided(RangeEnd neutralEnd, float uMoving) => new RangeAxis
        {
            calibrated = true,
            oneSided = true,
            neutralEnd = neutralEnd,
            uLow = neutralEnd == RangeEnd.Low ? 0f : uMoving,
            uHigh = neutralEnd == RangeEnd.High ? 0f : uMoving,
        };

        static Vector3 At(AxisGains gains, Vector3 u) => gains.Apply(Base, u, Fallback);

        [Test]
        public void EndSlack_IsHalfOfTheRest()
        {
            Assert.That(RangeGains.EndSlack(0.8f), Is.EqualTo(0.1f).Within(1e-6f), "片側 10%、両側で 20%");
            Assert.That(RangeGains.EndSlack(0.7f), Is.EqualTo(0.15f).Within(1e-6f));
            Assert.That(RangeGains.EndSlack(1f), Is.EqualTo(0f));
        }

        [Test]
        public void TwoSided_SlackOfTenPercentOfWholeRangeAtBothEnds()
        {
            // 可動域の幅は 0.22：両端の姿勢より 0.022 手前で端のターゲットに届く
            var axes = new[] { TwoSided(-0.1f, 0.12f), default, default };
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin);

            Assert.That(gains.IsCalibrated(0), Is.True);
            Assert.That(gains.restOffset.x, Is.EqualTo(0f).Within(1e-6f), "両側の軸は休めの位置を動かさない");
            Assert.That(At(gains, Vector3.zero).x, Is.EqualTo(Base.x).Within(1e-5f));
            Assert.That(At(gains, new Vector3(0.12f - 0.022f, 0f, 0f)).x, Is.EqualTo(0.4f).Within(1e-5f), "右の端");
            Assert.That(At(gains, new Vector3(-0.1f + 0.022f, 0f, 0f)).x, Is.EqualTo(-0.3f).Within(1e-5f), "左の端");
            Assert.That(gains.gainPositive.x, Is.Not.EqualTo(gains.gainNegative.x).Within(1e-3f), "向きごとに別のゲイン");
        }

        [Test]
        public void TwoSided_InvertedMappingAssignsGainsBySign()
        {
            // 高い端の姿勢で u が負になる型（反転）：u が負の向きで eHigh、正の向きで eLow に届く
            var axes = new[] { TwoSided(0.1f, -0.12f), default, default };
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin);

            Assert.That(At(gains, new Vector3(-0.12f + 0.022f, 0f, 0f)).x, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(At(gains, new Vector3(0.1f - 0.022f, 0f, 0f)).x, Is.EqualTo(-0.3f).Within(1e-5f));
        }

        [Test]
        public void TwoSided_SmallDirection_ReachesEdgeAtHalfOfIt()
        {
            // 左の可動域（0.02）が余裕（幅 0.22 の 10% = 0.022）より小さい：左の端には左の可動域の半分で届く（警告）
            var axes = new[] { TwoSided(-0.02f, 0.2f), default, default };
            var warnings = new List<string>();
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin, warnings);

            Assert.That(warnings.Count, Is.EqualTo(1));
            StringAssert.Contains("左右", warnings[0]);
            Assert.That(At(gains, new Vector3(-0.01f, 0f, 0f)).x, Is.EqualTo(-0.3f).Within(1e-5f), "左の端に左の可動域の 50%");
            Assert.That(At(gains, new Vector3(0.2f - 0.022f, 0f, 0f)).x, Is.EqualTo(0.4f).Within(1e-5f), "右は幅の 10% 手前");
        }

        [Test]
        public void OneSided_SlackOnBothEnds_ReachesLowEdgeAboveNeutral()
        {
            // 上下（楽な姿勢＝足を床に下ろした下の端）：下の端に可動域の 10%、上の端に 90% で届く。
            // 足を床へ下ろしきらなくても（可動域の 10% まで）、一番下のターゲットに届く（2026-12-03）
            var axes = new[] { default, OneSided(RangeEnd.Low, 0.2f), default };
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin);

            Assert.That(At(gains, new Vector3(0f, Slack * 0.2f, 0f)).y, Is.EqualTo(1.0f).Within(1e-5f), "下の端に可動域の 10% で届く");
            Assert.That(At(gains, new Vector3(0f, (1f - Slack) * 0.2f, 0f)).y, Is.EqualTo(1.5f).Within(1e-5f), "上の端に 90% で届く");
            float rest = At(gains, Vector3.zero).y;
            Assert.That(rest, Is.EqualTo(1.0f - 0.5f / 8f).Within(1e-5f), "楽な姿勢では、下の端より幅の 1/8 外");
            Assert.That(gains.restOffset.y, Is.EqualTo(rest - Base.y).Within(1e-5f));
        }

        [Test]
        public void OneSided_NeutralAtHighEnd()
        {
            var axes = new[] { default, default, OneSided(RangeEnd.High, -0.15f) };
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin);

            Assert.That(At(gains, Vector3.zero).z, Is.GreaterThan(0.5f + Margin * 0.3f), "楽な姿勢では奥の端より外");
            Assert.That(At(gains, new Vector3(0f, 0f, Slack * -0.15f)).z, Is.EqualTo(0.5f).Within(1e-5f), "奥の端に可動域の 10% で届く");
            Assert.That(At(gains, new Vector3(0f, 0f, (1f - Slack) * -0.15f)).z, Is.EqualTo(0.2f).Within(1e-5f), "手前の端に 90% で届く");
        }

        [Test]
        public void OneSided_NoSlack_FallsBackToMargin()
        {
            // reachFraction が 1（余裕なし）：休めの位置を範囲の幅の 5% 外に出し、可動域の端で反対の端に届く（前の決め方）
            var axes = new[] { default, OneSided(RangeEnd.Low, 0.2f), default };
            var gains = RangeGains.Compute(axes, Base, Targets, 1f, Margin);
            Assert.That(At(gains, Vector3.zero).y, Is.EqualTo(1.0f - Margin * 0.5f).Within(1e-5f));
            Assert.That(At(gains, new Vector3(0f, 0.2f, 0f)).y, Is.EqualTo(1.5f).Within(1e-5f));
        }

        [Test]
        public void TwoSided_RestOutsideTargets_MovesInsideWithWarning()
        {
            var axes = new[] { TwoSided(-0.1f, 0.1f), default, default };
            var outside = new Vector3(0.6f, Base.y, Base.z);
            var warnings = new List<string>();
            var gains = RangeGains.Compute(axes, outside, Targets, Reach, Margin, warnings);

            Assert.That(warnings.Count, Is.EqualTo(1));
            StringAssert.Contains("左右", warnings[0]);
            // 楽な姿勢が可動域の真ん中なので、ターゲットの範囲の真ん中（0.05）に置く
            Assert.That(gains.Apply(outside, Vector3.zero, Fallback).x, Is.EqualTo(0.05f).Within(1e-5f));
            Assert.That(gains.Apply(outside, new Vector3(0.08f, 0f, 0f), Fallback).x, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(gains.Apply(outside, new Vector3(-0.08f, 0f, 0f), Fallback).x, Is.EqualTo(-0.3f).Within(1e-5f));
        }

        [Test]
        public void UncalibratedAxes_UseCommonGain()
        {
            var axes = new[] { TwoSided(-0.1f, 0.12f), default, default };
            var gains = RangeGains.Compute(axes, Base, Targets, Reach, Margin);
            var u = new Vector3(0f, 0.03f, -0.02f);

            var p = At(gains, u);
            Assert.That(gains.IsCalibrated(1) || gains.IsCalibrated(2), Is.False);
            Assert.That(p.y, Is.EqualTo(Base.y + Fallback * 0.03f).Within(1e-5f));
            Assert.That(p.z, Is.EqualTo(Base.z + Fallback * -0.02f).Within(1e-5f));
        }

        [Test]
        public void NoTargets_NoGains()
        {
            var axes = new[] { TwoSided(-0.1f, 0.12f), OneSided(RangeEnd.Low, 0.2f), default };
            Assert.That(RangeGains.Compute(axes, Base, new List<Vector3>(), Reach, Margin).Any, Is.False);
            Assert.That(RangeGains.Compute(axes, Base, null, Reach, Margin).Any, Is.False);
        }

        [Test]
        public void ReachFraction_ChangesSlackAtBothEnds()
        {
            // 0.6 なら両端に 20% ずつ
            var axes = new[] { default, OneSided(RangeEnd.Low, 0.2f), default };
            var gains = RangeGains.Compute(axes, Base, Targets, 0.6f, Margin);
            Assert.That(At(gains, new Vector3(0f, 0.2f * 0.2f, 0f)).y, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(At(gains, new Vector3(0f, 0.8f * 0.2f, 0f)).y, Is.EqualTo(1.5f).Within(1e-5f));
        }

        [Test]
        public void DefaultReach_EveryTargetWithinMiddleEightyPercentOfRange()
        {
            // 既定では、どの軸も可動域の真ん中の 80% ですべてのターゲットに届き、両端に 10% ずつ余裕が残る（2026-12-03）。
            // 一番外のターゲットは、ちょうど可動域の端から幅の 10% 手前
            Assert.That(RangeGains.DefaultReachFraction, Is.EqualTo(0.8f));
            var axes = new[] { TwoSided(-0.1f, 0.12f), OneSided(RangeEnd.Low, 0.2f), OneSided(RangeEnd.High, -0.15f) };
            var gains = RangeGains.Compute(axes, Base, Targets, RangeGains.DefaultReachFraction, Margin);
            for (int axis = 0; axis < 3; axis++)
            {
                float uMin = Mathf.Min(axes[axis].uLow, axes[axis].uHigh), uMax = Mathf.Max(axes[axis].uLow, axes[axis].uHigh);
                float slack = 0.1f * (uMax - uMin);
                float rest = Base[axis] + gains.restOffset[axis];
                float lowest = float.PositiveInfinity, highest = float.NegativeInfinity;
                foreach (var target in Targets)
                {
                    // そのターゲットに要る入力（u が 0 以上なら＋側のゲイン、負なら−側のゲイン）
                    float d = target[axis] - rest;
                    float u = d / gains.gainPositive[axis];
                    if (u < 0f) u = d / gains.gainNegative[axis];
                    var input = Vector3.zero;
                    input[axis] = u;
                    Assert.That(At(gains, input)[axis], Is.EqualTo(target[axis]).Within(1e-5f));
                    lowest = Mathf.Min(lowest, u);
                    highest = Mathf.Max(highest, u);
                }
                Assert.That(lowest, Is.EqualTo(uMin + slack).Within(1e-5f), $"軸 {axis}：低い側の端から幅の 10% 手前");
                Assert.That(highest, Is.EqualTo(uMax - slack).Within(1e-5f), $"軸 {axis}：高い側の端から幅の 10% 手前");
            }
        }

        // ---- 指先がターゲットに来る手首の位置（WristGoalFor） ----

        // 手が腕の延長（根元から手首の向き）に 18 cm 伸びている手
        static Vector3 RadialHand(Vector3 wrist) => wrist + wrist.normalized * 0.18f;

        [Test]
        public void WristGoal_ConstantHandOffset_IsTargetMinusOffset()
        {
            var offset = new Vector3(0.02f, 0.05f, 0.17f);
            var target = new Vector3(0.3f, 0.2f, 0.4f);
            var wrist = RangeGains.WristGoalFor(target, w => w + offset);
            Assert.That(Vector3.Distance(wrist, target - offset), Is.LessThan(1e-3f));
        }

        [Test]
        public void WristGoal_HandAlongArm_PutsContactOnTarget()
        {
            var target = new Vector3(-0.35f, 0.25f, 0.3f);
            var wrist = RangeGains.WristGoalFor(target, RadialHand);
            Assert.That(Vector3.Distance(RadialHand(wrist), target), Is.LessThan(1e-3f));
            Assert.That(wrist.magnitude, Is.EqualTo(target.magnitude - 0.18f).Within(1e-3f), "手首は手の長さだけ手前");
        }

        [Test]
        public void WristGoal_StrongPoseDependence_StillConverges()
        {
            // 触れる点が手首の動きの 2.5 倍動く手（手首をずれだけ動かすと行き過ぎる）
            var anchor = new Vector3(0.1f, 0f, 0.2f);
            Vector3 Contact(Vector3 w) => 2.5f * w - 1.5f * anchor;
            var target = new Vector3(0.4f, 0.3f, 0.5f);
            var wrist = RangeGains.WristGoalFor(target, Contact);
            Assert.That(Vector3.Distance(Contact(wrist), target), Is.LessThan(1e-3f));
        }

        [Test]
        public void WristGoal_Unreachable_StaysInWorkspaceTowardTarget()
        {
            var workspace = new WorkspaceLimiter(Vector3.zero, 0.12f, 0.5f);
            var target = new Vector3(0f, 0f, 1.0f);
            var wrist = RangeGains.WristGoalFor(target, RadialHand, workspace.Clamp);
            Assert.That(wrist.magnitude, Is.LessThanOrEqualTo(0.5f + 1e-4f), "届く範囲の中");
            Assert.That(Vector3.Distance(wrist, new Vector3(0f, 0f, 0.5f)), Is.LessThan(1e-3f), "ターゲットの向きに伸ばし切る");
        }

        [Test]
        public void WristGoals_GainsBringFingertipToEdge()
        {
            // 手首から指先が一定のずれの手：手首の位置で決めたゲインで、可動域の端から幅の 10% 手前のとき指先が一番外のターゲットに来る
            var offset = new Vector3(0.03f, 0.04f, 0.15f);
            var goals = new List<Vector3>();
            foreach (var target in Targets) goals.Add(RangeGains.WristGoalFor(target, w => w + offset));
            var axes = new[] { TwoSided(-0.1f, 0.12f), OneSided(RangeEnd.Low, 0.2f), default };
            var gains = RangeGains.Compute(axes, Base, goals, Reach, Margin);

            Assert.That((At(gains, new Vector3(0.12f - 0.022f, 0f, 0f)) + offset).x, Is.EqualTo(0.4f).Within(1e-3f), "右の端");
            Assert.That((At(gains, new Vector3(-0.1f + 0.022f, 0f, 0f)) + offset).x, Is.EqualTo(-0.3f).Within(1e-3f), "左の端");
            Assert.That((At(gains, new Vector3(0f, (1f - Slack) * 0.2f, 0f)) + offset).y, Is.EqualTo(1.5f).Within(1e-3f), "上の端");
            Assert.That((At(gains, new Vector3(0f, Slack * 0.2f, 0f)) + offset).y, Is.EqualTo(1.0f).Within(1e-3f), "下の端に可動域の 10%");
            Assert.That((At(gains, Vector3.zero) + offset).y, Is.LessThan(1.0f - Margin * 0.5f), "楽な姿勢では、指先が下の端より外");
        }
    }
}
