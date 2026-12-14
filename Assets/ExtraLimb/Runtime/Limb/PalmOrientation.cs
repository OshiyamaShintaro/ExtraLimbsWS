using UnityEngine;

namespace ExtraLimb.Limb
{
    /// <summary>
    /// 追加肢の手のひらの向き（2026-12-13）。IK は手首の位置と肘の向きだけを決め、手は前腕の延長のままなので、
    /// そのままでは手のひらの向きが腕の姿勢しだいになる（肩の上・脇腹・頭部のどれでも、手のひらがほぼ外を向いていた）。
    /// 腕を解いた後、前腕をその長さの軸（肘→手首）のまわりにひねって、手のひらを決めた向きに向ける。手首は軸の上にあるので動かない。
    /// 手首だけを回すと、ひねりが手首に集まって折れたように見えるので、前腕ごとひねる（前腕の回内・回外にあたる）。
    /// </summary>
    public static class PalmOrientation
    {
        /// <summary>
        /// 手のひらの向き（手の甲から手のひらへ向かう単位ベクトル）を、手首・中指の付け根・人差し指の付け根・小指の付け根の位置から求める。
        /// 求められないとき（骨が重なっている）はゼロベクトル。
        /// </summary>
        public static Vector3 Normal(Vector3 wrist, Vector3 middle, Vector3 index, Vector3 pinky, bool left)
        {
            var along = middle - wrist;
            var across = index - pinky;
            var normal = left ? Vector3.Cross(across, along) : Vector3.Cross(along, across);
            return normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector3.zero;
        }

        /// <summary>
        /// 根元の座標で、手のひらを向ける向き。angleDegrees は 0＝下、90＝内側（体の正中の側）、−90＝外側。
        /// x は「外向きが正」の値（右の肢の値）なので、左の肢では左右を反転して使う。
        /// </summary>
        public static Vector3 DesiredLocal(float angleDegrees)
        {
            float a = angleDegrees * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Sin(a), -Mathf.Cos(a), 0f);
        }

        /// <summary>
        /// 前腕が向けたい向きとほぼ平行なとき（下向きにしたいのに前腕が真下を向いているなど）に代わりに向ける向き（根元の座標、外向き正）。
        /// 下寄りなら内側、内側寄りなら下。
        /// </summary>
        public static Vector3 FallbackLocal(float angleDegrees) =>
            Mathf.Abs(Mathf.DeltaAngle(angleDegrees, 90f)) < 45f ? new Vector3(0f, -1f, 0f) : new Vector3(-1f, 0f, 0f);

        /// <summary>
        /// 前腕を axis（肘→手首）のまわりに回す角度（度、右ねじ）。回すと palm（今の手のひらの向き）が desired に向く（軸に垂直な成分どうしで合わせる）。
        /// desired の軸に垂直な成分が minProjection より小さいときは、fallback へなめらかに寄せる。
        /// </summary>
        public static float TwistAngle(Vector3 axis, Vector3 palm, Vector3 desired, Vector3 fallback, float minProjection = 0.3f)
        {
            if (axis.sqrMagnitude < 1e-12f) return 0f;
            axis = axis.normalized;
            var current = Vector3.ProjectOnPlane(palm, axis);
            if (current.sqrMagnitude < 1e-8f) return 0f;
            var target = desired.sqrMagnitude > 1e-12f ? Vector3.ProjectOnPlane(desired.normalized, axis) : Vector3.zero;
            float size = target.magnitude;
            if (size < minProjection)
            {
                var other = fallback.sqrMagnitude > 1e-12f ? Vector3.ProjectOnPlane(fallback.normalized, axis) : Vector3.zero;
                if (other.sqrMagnitude > 1e-8f)
                {
                    var main = size > 1e-6f ? target / size : other.normalized;
                    target = Vector3.Lerp(other.normalized, main, size / minProjection);
                }
            }
            if (target.sqrMagnitude < 1e-8f) return 0f;
            return Vector3.SignedAngle(current, target, axis);
        }
    }
}
