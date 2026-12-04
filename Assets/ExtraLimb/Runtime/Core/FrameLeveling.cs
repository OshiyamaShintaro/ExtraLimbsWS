using UnityEngine;

namespace ExtraLimb.Core
{
    /// <summary>
    /// 追加肢の根元の向きを水平にそろえる（2026-12-03）。骨（胸・頭）の向きのうち、上から見た向き（ヨー）だけを使い、
    /// 前後・左右の傾き（うつむく、前かがみ、首をかしげる）は使わない。手先の「上」は常に真上、「前」は常に水平な前になる。
    /// ターゲットの輪は部屋に水平に置くので、体が傾いても入力の上下・前後とターゲットの上下・前後がずれない。
    /// </summary>
    public static class FrameLeveling
    {
        /// <summary>骨の前の水平成分がこれより短い（真下・真上に近い所を向いている）と、骨の右から向きを決める割合を増やす。</summary>
        const float VerticalForwardRatio = 0.2f;

        /// <summary>
        /// rotation（前 (0,0,1)・上 (0,1,0)・右 (1,0,0) が体の向き）を、up を上にして水平にした向き。
        /// 向きは骨の前を水平にしたもの（上から見た向き＝ヨーそのもの）で決める。真下に近い所を見ている（頭）ときだけ、
        /// 骨の右を水平にして90°回したものを混ぜる（前の水平成分が 0.2 より短いと少しずつ。真下ならそれだけ）。決まらなければ rotation のまま。
        /// </summary>
        public static Quaternion Level(Quaternion rotation, Vector3 up)
        {
            if (up.sqrMagnitude < 1e-12f) return rotation;
            up = up.normalized;
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, up);
            float length = forward.magnitude;
            var heading = length > 1e-6f ? forward / length : Vector3.zero;
            float fromRight = Mathf.Clamp01((VerticalForwardRatio - length) / VerticalForwardRatio);
            if (fromRight > 0f)
            {
                var right = Vector3.ProjectOnPlane(rotation * Vector3.right, up);
                if (right.sqrMagnitude > 1e-12f) heading = heading * (1f - fromRight) + Vector3.Cross(right.normalized, up) * fromRight;
            }
            if (heading.sqrMagnitude < 1e-6f) return rotation;
            return Quaternion.LookRotation(heading.normalized, up);
        }

        /// <summary>rotation の前後・左右の傾き（度。上の向きと up の角度）。</summary>
        public static float Tilt(Quaternion rotation, Vector3 up) => Vector3.Angle(rotation * Vector3.up, up);
    }
}
