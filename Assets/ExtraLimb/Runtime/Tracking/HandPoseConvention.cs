using UnityEngine;

namespace ExtraLimb.Tracking
{
    /// <summary>
    /// 手の姿勢の約束（2026-12-14）。手の入力ソース（ovr:left_hand・ovr:right_hand）は、コントローラーでもハンドトラッキング（素手）でも、
    /// 「その手でコントローラーを握ったときのコントローラーの姿勢」として返す。自分のアバターの手（SelfAvatarRig）はこの約束で手の骨を置く。
    /// <para>
    /// コントローラー（Meta の従来の約束）：回転なしで、指先が前（+Z）・親指が上（+Y）・手のひらが内側（右手は −X、左手は +X）。
    /// 位置はコントローラーで、手首はそこから ControllerToWrist（コントローラーの座標）だけずれる。
    /// </para>
    /// <para>
    /// ハンドトラッキング（OpenXR の手首の関節）：回転なしで、手のひらが下・指先が前（+Z）・手の甲が上（+Y）。位置は手首。
    /// 2026-12-14 に Link で測って確かめた（手のひらを顔に向けて指先を上：+Z が上・+Y が前、腕を前に伸ばして手のひらを下：ほぼ回転なし）。
    /// コントローラーの約束とは指先の軸まわりに 90° ひねれているので、そのまま使うとアバターの手が 90° ひねれる
    /// （手のひらを顔に向けると、アバターは小指の側を向ける）。FromHandTracking で直す。
    /// </para>
    /// </summary>
    public static class HandPoseConvention
    {
        /// <summary>
        /// コントローラーを握ったときの、コントローラーの位置から手首までのずれ（コントローラーの座標、m）。
        /// SelfAvatarRig の「コントローラーの位置から手首までのずれ」の既定と同じにしておく（ハンドトラッキングの手首がアバターの手首に来るように）。
        /// </summary>
        public static readonly Vector3 ControllerToWrist = new Vector3(0f, -0.02f, -0.08f);

        /// <summary>
        /// ハンドトラッキングの手首の回転に右から掛けると、コントローラーの約束の回転になる回転
        /// （指先の軸まわりに、右手は +90°、左手は −90°。手のひらが下 → 内側、手の甲が上 → 外側）。
        /// </summary>
        public static Quaternion ControllerFromWrist(bool left) => Quaternion.Euler(0f, 0f, left ? -90f : 90f);

        /// <summary>
        /// ハンドトラッキングの手首の姿勢（OpenXR の手首の関節、ワールド）を、同じ手でコントローラーを握ったときのコントローラーの姿勢に直す。
        /// 直した姿勢から ControllerToWrist だけずらすと、もとの手首の位置に戻る。
        /// </summary>
        public static Pose FromHandTracking(Pose wrist, bool left)
        {
            var rotation = wrist.rotation * ControllerFromWrist(left);
            return new Pose(wrist.position - rotation * ControllerToWrist, rotation);
        }
    }
}
