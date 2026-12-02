using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ExtraLimb.Core
{
    /// <summary>
    /// 手先の軸ごと・向きごとの位置ゲインと、休めの位置のずれ（2026-12-02、可動域のキャリブレーション）。
    /// 位置制御で p_t = p_b + restOffset + Σ G_axis · u_axis（G は u_axis が 0 以上なら gainPositive、負なら gainNegative）。
    /// 測っていない軸（calibrated が false）は、今までどおり共通の位置ゲイン G_p を使う。
    /// </summary>
    [Serializable]
    public class AxisGains
    {
        /// <summary>軸（0=右、1=上、2=前）ごとに、このゲインを使うか。</summary>
        public bool[] calibrated = new bool[3];

        /// <summary>u の成分が 0 以上のときのゲイン。</summary>
        public Vector3 gainPositive;

        /// <summary>u の成分が負のときのゲイン。</summary>
        public Vector3 gainNegative;

        /// <summary>休めの位置 p_b に足すずれ（片側の軸で、休めの位置をターゲットの範囲の端より外に出す）。</summary>
        public Vector3 restOffset;

        public bool IsCalibrated(int axis) => calibrated != null && axis >= 0 && axis < calibrated.Length && calibrated[axis];

        public bool Any => IsCalibrated(0) || IsCalibrated(1) || IsCalibrated(2);

        /// <summary>軸 axis で、u の成分 value に掛けるゲイン（測っていない軸は fallbackGain）。</summary>
        public float GainFor(int axis, float value, float fallbackGain)
        {
            if (!IsCalibrated(axis)) return fallbackGain;
            return value >= 0f ? gainPositive[axis] : gainNegative[axis];
        }

        /// <summary>手先のターゲット（制限の前）。</summary>
        public Vector3 Apply(Vector3 basePosition, Vector3 u, float fallbackGain)
        {
            var p = basePosition;
            for (int axis = 0; axis < 3; axis++)
            {
                float offset = IsCalibrated(axis) ? restOffset[axis] : 0f;
                p[axis] += offset + GainFor(axis, u[axis], fallbackGain) * u[axis];
            }
            return p;
        }

        /// <summary>説明（右 +2.1／−1.8、上 3.2（休め −4.0 cm）など）。</summary>
        public string Describe()
        {
            var parts = new List<string>();
            for (int axis = 0; axis < 3; axis++)
            {
                if (!IsCalibrated(axis)) continue;
                string gains = Mathf.Approximately(gainPositive[axis], gainNegative[axis])
                    ? F(gainPositive[axis])
                    : $"＋側 {F(gainPositive[axis])}／−側 {F(gainNegative[axis])}";
                string rest = Mathf.Abs(restOffset[axis]) > 1e-4f ? $"（休め {(restOffset[axis] * 100f).ToString("+0.0;-0.0", CultureInfo.InvariantCulture)} cm）" : "";
                parts.Add($"{RangeCalibration.AxisName(axis)} {gains}{rest}");
            }
            return parts.Count > 0 ? string.Join("、", parts) : "なし";
        }

        static string F(float value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 可動域とターゲットの位置から、軸ごと・向きごとの位置ゲインを決める（2026-12-02）。
    /// 制御則が動かすのは手首だが、触れたかは指先の球で決めるので、ターゲットごとに「指先の球の中心がターゲットの中心に来る手首の位置」
    /// （WristGoalFor）を求め、それをターゲットの位置として渡す。
    /// <list type="bullet">
    /// <item>ターゲットの端：追加肢の根元の座標で、軸ごとのターゲット（を触るときの手首の位置）の最小 eLow と最大 eHigh。</item>
    /// <item>両側の軸：休めの位置は p_b のまま。可動域の reachFraction（0.9）倍まで動かしたとき、高い端の姿勢の向きで eHigh、低い端の姿勢の向きで eLow に届くゲイン。
    /// p_b がターゲットの範囲の外なら、楽な姿勢の可動域の中の割合と同じ位置へ休めの位置をずらす（警告を出す）。</item>
    /// <item>片側の軸（楽な姿勢が端）：休めの位置を、その端より範囲の幅×restOutsideMargin だけ外に出し、反対の端に reachFraction 倍で届くゲイン（両向き同じ）。</item>
    /// </list>
    /// </summary>
    public static class RangeGains
    {
        public const float DefaultReachFraction = 0.9f;
        public const float DefaultRestOutsideMargin = 0.05f;

        /// <summary>
        /// 触れる点（指先の球の中心）が target に来る手首の位置を求める（どれも追加肢の根元の座標、2026-12-02）。
        /// contactOf は手首の位置から触れる点を返す（腕を解いて求める。手の向きは腕の姿勢で変わる）。clamp は手首を届く範囲に収める（null なら収めない）。
        /// 手首を「触れる点とターゲットのずれ」だけ動かすことを、ずれが小さくなる間だけ繰り返す（大きくなるときは動かす量を半分にする）。
        /// 届かないターゲットでは、触れる点が最も近づいた手首の位置を返す。
        /// </summary>
        public static Vector3 WristGoalFor(Vector3 target, Func<Vector3, Vector3> contactOf, Func<Vector3, Vector3> clamp = null,
            int maxIterations = 40, float tolerance = 5e-4f)
        {
            if (contactOf == null) return target;
            var wrist = clamp != null ? clamp(target) : target;
            var error = target - contactOf(wrist);
            float size = error.magnitude;
            float step = 1f;
            for (int i = 0; i < maxIterations && size > tolerance && step > 1e-3f; i++)
            {
                var next = wrist + error * step;
                if (clamp != null) next = clamp(next);
                var nextError = target - contactOf(next);
                float nextSize = nextError.magnitude;
                if (nextSize < size)
                {
                    wrist = next;
                    error = nextError;
                    size = nextSize;
                    step = Mathf.Min(1f, step * 1.5f);
                }
                else
                {
                    step *= 0.5f;
                }
            }
            return wrist;
        }

        /// <summary>
        /// ゲインを決める。axes は RangeCalibration.Axes の結果、basePosition は休めの位置 p_b、
        /// targets はターゲットの位置（ふつうは WristGoalFor で求めた、指先がターゲットに来る手首の位置。どれも追加肢の根元の座標）。
        /// 使えない軸は calibrated を false にし、warnings に理由を足す。
        /// </summary>
        public static AxisGains Compute(RangeAxis[] axes, Vector3 basePosition, IReadOnlyList<Vector3> targets,
            float reachFraction, float restOutsideMargin, List<string> warnings = null)
        {
            var gains = new AxisGains();
            if (axes == null || targets == null || targets.Count == 0) return gains;
            float reach = Mathf.Clamp(reachFraction, 0.1f, 1f);
            float margin = Mathf.Max(0f, restOutsideMargin);
            for (int axis = 0; axis < 3 && axis < axes.Length; axis++)
            {
                var a = axes[axis];
                if (!a.calibrated) continue;
                float eLow = float.PositiveInfinity, eHigh = float.NegativeInfinity;
                foreach (var target in targets)
                {
                    eLow = Mathf.Min(eLow, target[axis]);
                    eHigh = Mathf.Max(eHigh, target[axis]);
                }
                float span = eHigh - eLow;
                string name = RangeCalibration.AxisName(axis);
                if (span < 1e-4f)
                {
                    warnings?.Add($"{name}：ターゲットに幅がないため、ゲインを決めません");
                    continue;
                }
                float rest = basePosition[axis];
                float gainPositive, gainNegative;
                if (a.oneSided)
                {
                    var moving = RangeCalibration.Opposite(a.neutralEnd);
                    float u = a.U(moving);
                    if (Mathf.Abs(u) < 1e-5f)
                    {
                        warnings?.Add($"{name}：可動域がないため、ゲインを決めません");
                        continue;
                    }
                    rest = a.neutralEnd == RangeEnd.Low ? eLow - margin * span : eHigh + margin * span;
                    float goal = moving == RangeEnd.High ? eHigh : eLow;
                    gainPositive = gainNegative = (goal - rest) / (reach * u);
                }
                else
                {
                    if (Mathf.Abs(a.uLow) < 1e-5f || Mathf.Abs(a.uHigh) < 1e-5f || Mathf.Sign(a.uLow) == Mathf.Sign(a.uHigh))
                    {
                        warnings?.Add($"{name}：楽な姿勢が可動域の両端の間にないため、ゲインを決めません");
                        continue;
                    }
                    if (rest < eLow || rest > eHigh)
                    {
                        // 休めの位置がターゲットの範囲の外：楽な姿勢が可動域の中にある割合と同じ位置に置く（片側に届かなくなるのを防ぐ）
                        float t = -a.uLow / (a.uHigh - a.uLow);
                        float moved = eLow + span * t;
                        warnings?.Add($"{name}：休めの位置がターゲットの範囲の外にあるため、範囲の中へ {((moved - rest) * 100f).ToString("+0.0;-0.0", CultureInfo.InvariantCulture)} cm ずらしました");
                        rest = moved;
                    }
                    float gainHigh = (eHigh - rest) / (reach * a.uHigh);
                    float gainLow = (eLow - rest) / (reach * a.uLow);
                    if (a.uHigh > 0f)
                    {
                        gainPositive = gainHigh;
                        gainNegative = gainLow;
                    }
                    else
                    {
                        gainPositive = gainLow;
                        gainNegative = gainHigh;
                    }
                }
                gains.calibrated[axis] = true;
                gains.gainPositive[axis] = gainPositive;
                gains.gainNegative[axis] = gainNegative;
                gains.restOffset[axis] = rest - basePosition[axis];
            }
            return gains;
        }
    }
}
