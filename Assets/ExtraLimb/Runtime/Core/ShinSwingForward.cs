using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ExtraLimb.Core
{
    /// <summary>1本の脚のトラッカーの位置（基準の座標、m）。足首は要る。膝はあれば使う。</summary>
    public readonly struct LegSample
    {
        public readonly bool hasAnkle;
        public readonly Vector3 ankle;
        public readonly bool hasKnee;
        public readonly Vector3 knee;

        public LegSample(bool hasAnkle, Vector3 ankle, bool hasKnee, Vector3 knee)
        {
            this.hasAnkle = hasAnkle;
            this.ankle = ankle;
            this.hasKnee = hasKnee;
            this.knee = knee;
        }

        public static LegSample None => default;

        public static LegSample AnkleOnly(Vector3 ankle) => new LegSample(true, ankle, false, Vector3.zero);

        public static LegSample WithKnee(Vector3 ankle, Vector3 knee) => new LegSample(true, ankle, true, knee);
    }

    /// <summary>1本の脚で求めた前の向きと、測り直しの判定。</summary>
    public struct LegForward
    {
        /// <summary>この脚で測ったか（両方の姿勢で足首を追跡できていたか）。</summary>
        public bool measured;

        /// <summary>前の向きとして使えるか（measured で、問題がない）。</summary>
        public bool ok;

        /// <summary>前の向き（基準の座標、水平の単位ベクトル）。</summary>
        public Vector3 forward;

        /// <summary>膝のトラッカーで膝の動きを打ち消したか。</summary>
        public bool usedKnee;

        /// <summary>すねの向きの変化（度。膝があるときだけ）。</summary>
        public float swingDegrees;

        /// <summary>膝のトラッカーの動き（m。膝があるときだけ）。</summary>
        public float kneeMove;

        /// <summary>足首（膝があればすねの先）の水平の動き（m）。</summary>
        public float horizontalMove;

        /// <summary>使えないときの理由（使えれば空）。</summary>
        public string problem;

        /// <summary>伸ばさなかった（足がほとんど前へ動いていない）か。もう片方の脚が使えれば、この脚は使わずに済ませる。</summary>
        public bool still;
    }

    /// <summary>
    /// すねの振りで体の前の向きを求める（2026-12-03）。膝を曲げて楽に座った姿勢と、膝を伸ばした姿勢の、
    /// 足首の位置の差を水平にしたものを前にする。同じ側の膝にトラッカーがあれば、すねの線（足首−膝）の差を使って膝（腿）が動いた分を打ち消す
    /// （打ち消せるので、膝の位置はそれほど固定しなくてよい。MaxKneeMove）。
    /// 伸ばすと足首は 30〜40 cm 動くので、1〜2 cm の誤差でも向きの誤差は 2〜3°（左右の組を結ぶ線より正確）。
    /// 左右の脚で測れば2つの向きを平均する（胴の正面に近づく。座ると腿は外へ 10〜20° 開くので、片脚だけならその脚の正面）。
    /// 片方の脚だけ伸ばした（もう片方はほとんど動いていない）ときは、伸ばした脚だけで決める。
    /// 上（重力）は Re-center と同じく基準の座標の重力で決まるので、決めるのは前だけ。
    /// </summary>
    public static class ShinSwingForward
    {
        /// <summary>膝があるとき、すねの向きの変化がこれ（度）より小さければ測り直す。</summary>
        public const float MinSwingDegrees = 30f;

        /// <summary>
        /// 膝があるとき、膝のトラッカーがこれ（m）より動いたら測り直す（2026-12-03 に 3 cm から緩めた）。すねの線の差で膝の動きは打ち消すので、
        /// 伸ばすときに腿が少し浮く・前へずれる・トラッカーのバンドがずれる程度は構わない。腿ごと大きく動かしたときだけ断る。
        /// </summary>
        public const float MaxKneeMove = 0.10f;

        /// <summary>水平の動きがこれ（m）より小さければ測り直す（膝がなければ足首の動きだけで判断する）。</summary>
        public const float MinHorizontalMove = 0.15f;

        /// <summary>足（膝があればすねの先）の水平の動きがこれ（m）より小さい脚は、伸ばさなかったとみなす（LegForward.still）。</summary>
        public const float StillMove = 0.05f;

        /// <summary>左右の脚の前の向きがこれ（度）より違えば測り直す（片方の脚が横へ振れた、トラッカーの付け間違いなど）。</summary>
        public const float MaxLegDisagreementDegrees = 40f;

        /// <summary>1本の脚の前の向き。bent＝膝を曲げて座った姿勢、extended＝膝を伸ばした姿勢。up は基準の座標の上。</summary>
        public static LegForward Leg(LegSample bent, LegSample extended, Vector3 up)
        {
            var result = new LegForward { problem = "" };
            if (!bent.hasAnkle || !extended.hasAnkle) return result;
            result.measured = true;
            up = up.sqrMagnitude > 1e-12f ? up.normalized : Vector3.up;

            Vector3 difference;
            var problems = new List<string>();
            if (bent.hasKnee && extended.hasKnee)
            {
                result.usedKnee = true;
                var shinBent = bent.ankle - bent.knee;
                var shinExtended = extended.ankle - extended.knee;
                difference = shinExtended - shinBent;
                result.swingDegrees = Vector3.Angle(shinBent, shinExtended);
                result.kneeMove = Vector3.Distance(bent.knee, extended.knee);
                if (result.swingDegrees < MinSwingDegrees)
                    problems.Add($"すねの向きが {Text(result.swingDegrees, "F0")}° しか変わっていません（{MinSwingDegrees:F0}° 以上伸ばす）");
                if (result.kneeMove > MaxKneeMove)
                    problems.Add($"膝が {Text(result.kneeMove * 100f, "F1")} cm 動きました（{MaxKneeMove * 100f:F0} cm まで。腿は動かさずに膝から下を伸ばす）");
            }
            else
            {
                difference = extended.ankle - bent.ankle;
            }

            var horizontal = Vector3.ProjectOnPlane(difference, up);
            result.horizontalMove = horizontal.magnitude;
            result.still = result.horizontalMove < StillMove;
            if (result.horizontalMove < MinHorizontalMove)
                problems.Add($"足が前へ {Text(result.horizontalMove * 100f, "F0")} cm しか動いていません（{MinHorizontalMove * 100f:F0} cm 以上）");
            if (result.horizontalMove > 1e-4f) result.forward = horizontal / result.horizontalMove;
            result.problem = string.Join("、", problems);
            result.ok = problems.Count == 0 && result.horizontalMove > 1e-4f;
            return result;
        }

        /// <summary>
        /// 測れた脚の前の向きをまとめる（2本なら平均）。使える脚がない、左右が MaxLegDisagreementDegrees 以上違うなら false で、problem に理由。
        /// 片方の脚が使えて、もう片方は伸ばさなかった（LegForward.still）なら、使える脚だけで決める。
        /// legDisagreement は左右の向きの差（度。2本で測れたときだけ）。
        /// </summary>
        public static bool Combine(LegForward right, LegForward left, out Vector3 forward, out float legDisagreement, out string problem)
        {
            forward = Vector3.zero;
            legDisagreement = 0f;
            var problems = new List<string>();
            bool skipRight = right.measured && !right.ok && right.still && left.ok;
            bool skipLeft = left.measured && !left.ok && left.still && right.ok;
            if (right.measured && !right.ok && !skipRight) problems.Add($"右脚：{right.problem}");
            if (left.measured && !left.ok && !skipLeft) problems.Add($"左脚：{left.problem}");
            if (!right.measured && !left.measured) problems.Add("足首のトラッカーを追跡できていません");
            if (problems.Count == 0 && right.ok && left.ok)
            {
                legDisagreement = Vector3.Angle(right.forward, left.forward);
                if (legDisagreement > MaxLegDisagreementDegrees)
                    problems.Add($"左右の脚の前が {Text(legDisagreement, "F0")}° 違います（{MaxLegDisagreementDegrees:F0}° まで。両脚とも正面へ伸ばす）");
            }
            problem = string.Join("\n", problems);
            if (problems.Count > 0) return false;
            var sum = (right.ok ? right.forward : Vector3.zero) + (left.ok ? left.forward : Vector3.zero);
            if (sum.sqrMagnitude < 1e-8f)
            {
                problem = "前の向きが決まりません";
                return false;
            }
            forward = sum.normalized;
            return true;
        }

        static string Text(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
    }
}
