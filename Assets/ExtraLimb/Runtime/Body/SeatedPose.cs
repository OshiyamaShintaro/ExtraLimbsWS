using ExtraLimb.Core;
using UnityEngine;

namespace ExtraLimb.Body
{
    /// <summary>
    /// 座った姿勢の VRIK の目標（腰・両足首・膝を向ける点）を求める（2026-12-03）。
    /// 腰のトラッカーがないと、VRIK は立った体のまま、座った参加者の低い頭に合わせて上体を前へ大きく曲げる
    /// （実機で胸が 45° ほど前へ傾き、腰が目より 43 cm 後ろに来た。追加肢の付け根も、胸から置いていた円もずれる）。
    /// そこで、座り直したとき（Re-center）の頭の真下に、Tポーズでの頭から腰までの距離で腰を置き（背筋を伸ばして座った姿勢）、
    /// 脚は腿を水平に前へ出し、すねを真下へ下ろす（膝が直角）。その後は腰を動かさないので、前かがみになると上体が曲がる。
    /// 寸法はどれも「アバターの根元の座標（Tポーズ、拡縮前）」で持ち、使うときにアバターの拡縮をかける。
    /// </summary>
    public static class SeatedPose
    {
        /// <summary>片脚の寸法（Tポーズ、アバターの根元の座標、拡縮前）。</summary>
        public readonly struct Leg
        {
            /// <summary>腰の骨から腿の付け根まで。</summary>
            public readonly Vector3 thighFromHips;

            /// <summary>腿の付け根から膝まで。</summary>
            public readonly float thighLength;

            /// <summary>膝から足首まで。</summary>
            public readonly float shinLength;

            /// <summary>足首の骨の向き（根元から見た値）。すねが真下なら、立ったときと同じ向きで足の裏が床に平ら。</summary>
            public readonly Quaternion footRotation;

            public Leg(Vector3 thighFromHips, float thighLength, float shinLength, Quaternion footRotation)
            {
                this.thighFromHips = thighFromHips;
                this.thighLength = thighLength;
                this.shinLength = shinLength;
                this.footRotation = footRotation;
            }
        }

        /// <summary>片脚の目標（ワールド）。</summary>
        public readonly struct LegGoal
        {
            /// <summary>足首の骨の位置と向き（VRIK の脚のターゲット）。</summary>
            public readonly Pose foot;

            /// <summary>膝の位置。</summary>
            public readonly Vector3 knee;

            /// <summary>膝を向ける点（膝の前。VRIK の脚の bendGoal）。</summary>
            public readonly Vector3 kneeHint;

            public LegGoal(Pose foot, Vector3 knee, Vector3 kneeHint)
            {
                this.foot = foot;
                this.knee = knee;
                this.kneeHint = kneeHint;
            }
        }

        /// <summary>座り直したときの頭の向き（入力ソースの向き）から、体の向き（水平）。うつむいていても上から見た向きを使う。</summary>
        public static Quaternion Heading(Quaternion headRotation) => FrameLeveling.Level(headRotation, Vector3.up);

        /// <summary>
        /// 腰の目標。seatHead は座り直したときの頭の骨の位置、heading は体の向き（水平）、
        /// hipsFromHead は Tポーズでの頭の骨から腰の骨まで、hipsRotation は Tポーズでの腰の骨の向き（どちらも根元から見た値）、scale はアバターの拡縮。
        /// </summary>
        public static Pose Pelvis(Vector3 seatHead, Quaternion heading, Vector3 hipsFromHead, Quaternion hipsRotation, float scale) =>
            new Pose(seatHead + heading * (hipsFromHead * scale), heading * hipsRotation);

        /// <summary>腰の目標 pelvis から、腿を水平に前へ、すねを真下へ下ろした脚の目標。kneeHintDistance（m、拡縮前）だけ膝の前に膝を向ける点を置く。</summary>
        public static LegGoal LegGoalFor(Pose pelvis, Quaternion heading, Leg leg, float scale, float kneeHintDistance)
        {
            var forward = heading * Vector3.forward;
            var thigh = pelvis.position + heading * (leg.thighFromHips * scale);
            var knee = thigh + forward * (leg.thighLength * scale);
            var ankle = knee + Vector3.down * (leg.shinLength * scale);
            return new LegGoal(new Pose(ankle, heading * leg.footRotation), knee, knee + forward * (kneeHintDistance * scale));
        }
    }
}
