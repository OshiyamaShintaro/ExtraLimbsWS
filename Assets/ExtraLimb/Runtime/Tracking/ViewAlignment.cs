using System;
using UnityEngine;

namespace ExtraLimb.Tracking
{
    /// <summary>正面リセットの出どころ（ViewResetResult.source）。</summary>
    public static class ViewResetSources
    {
        /// <summary>Meta ボタンの長押し（システムの正面リセット）を受け止めて合わせ直した。</summary>
        public const string System = "system";
    }

    /// <summary>正面リセットで動かした量（2026-12-13）。位置はワールド（Questの空間）、角度は上から見た向き（度、+z が 0、右回りが正）。</summary>
    public struct ViewResetResult
    {
        /// <summary>出どころ：panel / key:… / api（アプリの正面リセット）か system（Meta ボタン）。</summary>
        public string source;
        /// <summary>system のとき、何で気づいたか（jump＝頭の姿勢の跳び、ovr・xr＝SDK の通知。複数なら + でつなぐ）。アプリの正面リセットは空。</summary>
        public string trigger;
        /// <summary>合わせる前の頭の位置。system のときは、システムの正面リセットの直前（跳ぶ前）の位置。</summary>
        public Vector3 headBefore;
        /// <summary>合わせた後の頭の位置。</summary>
        public Vector3 headAfter;
        /// <summary>合わせる前の頭の向き（度）。system のときは跳ぶ前の向き。</summary>
        public float yawBefore;
        /// <summary>カメラの基準を上から見て回した角度（度）。</summary>
        public float yawChange;
        /// <summary>system のとき、システムの正面リセットで変わった頭の高さを戻した量（m、上げたら正）。アプリの正面リセットは 0。</summary>
        public float heightCorrection;
        /// <summary>まとめた回数（システムの正面リセットは数フレームに分けて空間が変わるので、続けて合わせ直したものを1つにまとめる）。</summary>
        public int count;

        /// <summary>頭を水平に動かした距離（m）。</summary>
        public float HorizontalShift
        {
            get
            {
                var d = headAfter - headBefore;
                d.y = 0f;
                return d.magnitude;
            }
        }
    }

    /// <summary>
    /// HMD の見ている向きを、仮想空間の前（+z、鏡の方）に合わせ直すもの（正面リセット）。
    /// Meta XR SDK があるときは ExtraLimb.Tracking.Meta の OVRViewAligner（OVRCameraRig に付ける）が ViewAlignment.Provider になる。
    /// </summary>
    public interface IViewAligner
    {
        /// <summary>今、合わせられるか（HMD を追跡しているか）。合わせられなければ理由を入れる。</summary>
        bool CanAlign(out string reason);

        /// <summary>今の頭の向きを前に、頭の水平の位置を座る位置に合わせる（高さは変えない）。合わせたら ViewAlignment.Notify で知らせる。</summary>
        bool Align(string source, out string error);
    }

    /// <summary>
    /// 正面リセット（2026-12-13）。OpenXR の空間には触らず、Unity の中でカメラの基準（OVRCameraRig）を回して動かし、
    /// 今の頭の向きを仮想空間の前（+z、鏡の方）に、頭の水平の位置を座る位置に合わせる。頭の高さは変えない（床の高さが変わらない）。
    /// Meta ボタンの長押し（システムの正面リセット）は、OpenXR の空間が作り直されて頭の高さが床の高さ（0）近くまで下がることがあるので、
    /// 直前の頭の高さに戻して同じように合わせ直す。
    /// トラッカー（SteamVR）から追加肢を動かす計算は体を基準にしているので、正面リセットの影響を受けない。
    /// </summary>
    public static class ViewAlignment
    {
        /// <summary>正面リセットをするもの。シーンに OVRCameraRig がなければ null。</summary>
        public static IViewAligner Provider { get; set; }

        /// <summary>正面リセットをした（アプリでも、Meta ボタンを受け止めて合わせ直したときも）。</summary>
        public static event Action<ViewResetResult> Reset;

        /// <summary>Provider で正面リセットをする。</summary>
        public static bool Align(string source, out string error)
        {
            if (Provider == null)
            {
                error = "HMD のカメラ（OVRCameraRig）がないため、正面リセットできません";
                return false;
            }
            return Provider.Align(source, out error);
        }

        /// <summary>正面リセットをしたことを知らせる（IViewAligner が呼ぶ）。</summary>
        public static void Notify(ViewResetResult result) => Reset?.Invoke(result);

        /// <summary>
        /// 上から見た向き（度）：+z が 0、+x（右）が 90。真上・真下を見ているときは、頭の上の向きから求める。
        /// </summary>
        public static float Heading(Quaternion rotation)
        {
            var forward = rotation * Vector3.forward;
            var flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 0.01f)
            {
                // 下を見ているときは頭の上が前を、上を見ているときは頭の上が後ろを向く
                var up = rotation * Vector3.up;
                flat = new Vector3(up.x, 0f, up.z) * (forward.y < 0f ? 1f : -1f);
            }
            if (flat.sqrMagnitude < 1e-8f) return 0f;
            return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// カメラの基準（rig）の新しい姿勢：頭（head、ワールド）の向きが +z に、頭の位置が (seat.x, height, seat.y) に来るよう、
        /// 鉛直の軸まわりに回して動かす。yawChange に回した角度（度）を返す。頭の上下の傾き（うなずき・かしげ）は変えない。
        /// </summary>
        public static Pose AlignRig(Pose rig, Pose head, Vector2 seat, float height, out float yawChange)
        {
            yawChange = -Heading(head.rotation);
            var turn = Quaternion.AngleAxis(yawChange, Vector3.up);
            var target = new Vector3(seat.x, height, seat.y);
            var offset = target - turn * head.position;
            return new Pose(turn * rig.position + offset, (turn * rig.rotation).normalized);
        }

        /// <summary>二つの向き（度）の差（-180〜180）。</summary>
        public static float DeltaYaw(float from, float to) => Mathf.DeltaAngle(from, to);
    }

    /// <summary>
    /// システムの正面リセット（Meta ボタンの長押し）に気づく（2026-12-13）。
    /// 頭の姿勢をトラッキングの空間（カメラの基準から見た姿勢）で毎回の更新ごとに比べ、1回の更新で人が動けないほど跳んだらシステムの正面リセットとみなす。
    /// SDK の通知（Notify）を受けた後しばらくは、小さな跳びでも正面リセットとみなす（向きをほとんど変えずに押したとき）。
    /// 休止の後など、前の更新から時間がたっているときは比べない（HMD を外して置いた後にかぶり直したときに誤って合わせ直さないように）。
    /// </summary>
    public class RecenterJumpDetector
    {
        /// <summary>1回の更新でこれより大きく位置が跳んだら正面リセット（m）。座って頭を速く動かしても1フレームで数 cm。</summary>
        public float jumpDistance = 0.25f;
        /// <summary>1回の更新でこれより大きく向きが跳んだら正面リセット（度）。</summary>
        public float jumpAngle = 45f;
        /// <summary>SDK の通知の後の、小さな跳びの閾値（m）。</summary>
        public float armedDistance = 0.04f;
        /// <summary>SDK の通知の後の、小さな跳びの閾値（度）。</summary>
        public float armedAngle = 8f;
        /// <summary>SDK の通知の後、小さな跳びを正面リセットとみなす秒数。</summary>
        public float armedSeconds = 1.5f;
        /// <summary>前の更新からこれ以上たっていたら比べない（秒）。</summary>
        public float maxGapSeconds = 0.25f;

        Vector3 lastPosition;
        Quaternion lastRotation = Quaternion.identity;
        double lastTime = double.NegativeInfinity;
        bool hasLast;
        double armedAt = double.NegativeInfinity;
        string armedBy = "";

        /// <summary>SDK の通知で気づいたもの（ovr・xr）。通知の後 armedSeconds の間だけ。</summary>
        public string ArmedBy(double now) => IsArmed(now) ? armedBy : "";

        /// <summary>SDK の通知を受けた後か。</summary>
        public bool IsArmed(double now) => now - armedAt <= armedSeconds;

        /// <summary>SDK から正面リセットの通知を受けた（by＝ovr / xr）。</summary>
        public void Notify(string by, double now)
        {
            if (!IsArmed(now)) armedBy = "";
            if (!armedBy.Contains(by)) armedBy = armedBy.Length > 0 ? armedBy + "+" + by : by;
            armedAt = now;
        }

        /// <summary>追跡が途切れた（次の更新とは比べない）。</summary>
        public void Lose() => hasLast = false;

        /// <summary>
        /// 頭の姿勢（トラッキングの空間）を渡す。跳んだら true（trigger に jump と、SDK の通知を受けていればそれも入れる）。
        /// </summary>
        public bool Update(Vector3 position, Quaternion rotation, double now, out string trigger)
        {
            trigger = "";
            bool jumped = false;
            if (hasLast && now - lastTime <= maxGapSeconds && now >= lastTime)
            {
                float distance = (position - lastPosition).magnitude;
                float angle = Quaternion.Angle(rotation, lastRotation);
                bool armed = IsArmed(now);
                if (distance > jumpDistance || angle > jumpAngle || (armed && (distance > armedDistance || angle > armedAngle)))
                {
                    jumped = true;
                    trigger = armed && armedBy.Length > 0 ? armedBy + "+jump" : "jump";
                    armedAt = double.NegativeInfinity;
                    armedBy = "";
                }
            }
            lastPosition = position;
            lastRotation = rotation;
            lastTime = now;
            hasLast = true;
            return jumped;
        }
    }

    /// <summary>
    /// システムの正面リセット（Meta ボタンの長押し）を受け止めて合わせ直す計算（2026-12-13）。OVRViewAligner がアンカーを更新するたびに呼ぶ
    /// （HMD のないテストでも確かめられるように、Unity の部品から分けてある）。
    /// <list type="bullet">
    /// <item>HMD を追跡し始めてしばらく（trackingGraceSeconds）と、頭がトラッキングの空間の原点にあるときは比べない（起動のときにアンカーが原点から本来の位置へ跳ぶ）。</item>
    /// <item>跳んだら、跳ぶ直前の頭の高さに戻し（直前の高さが MinPlausibleHeight より低ければ今の高さのまま）、頭を前向き・座る位置に合わせ直す。</item>
    /// <item>空間は数フレームに分けて変わるので、mergeSeconds のうちに続けて合わせ直したものは1つにまとめる（TryFlush で取り出す）。</item>
    /// </list>
    /// </summary>
    public class SystemRecenterHandler
    {
        /// <summary>頭の高さとして使える下限（m）。これより低い高さには戻さない。</summary>
        public const float MinPlausibleHeight = 0.3f;

        /// <summary>跳びの判定。</summary>
        public readonly RecenterJumpDetector detector = new RecenterJumpDetector();
        /// <summary>HMD を追跡し始めてからこの秒数は比べない。</summary>
        public float trackingGraceSeconds = 1f;
        /// <summary>続けて合わせ直したものを1つにまとめる秒数。</summary>
        public float mergeSeconds = 0.4f;
        /// <summary>false なら気づいても合わせ直さない（記録だけ続ける）。</summary>
        public bool enabled = true;

        Pose lastHead;
        bool hasLastHead;
        double trackedSince = -1;
        bool pending;
        double pendingAt;
        ViewResetResult merged;

        /// <summary>まとめている最中の合わせ直しがあるか。</summary>
        public bool Pending => pending;

        /// <summary>追跡が途切れた（次に追跡し始めてから trackingGraceSeconds は比べない）。</summary>
        public void Lose()
        {
            detector.Lose();
            hasLastHead = false;
            trackedSince = -1;
        }

        /// <summary>頭（ワールド）を覚え直す（アプリの正面リセットでカメラの基準を動かした後）。</summary>
        public void Remember(Pose head)
        {
            lastHead = head;
            hasLastHead = true;
        }

        /// <summary>
        /// アンカーを更新するたびに呼ぶ。local＝頭の姿勢（トラッキングの空間。カメラの基準を動かしても変わらない）、head＝頭（ワールド）、rig＝カメラの基準（ワールド）。
        /// システムの正面リセットに気づいて合わせ直すなら、newRig に新しいカメラの基準の姿勢を入れて true（呼んだ側がカメラの基準をそこへ動かす）。
        /// </summary>
        public bool Process(bool tracked, Pose local, Pose head, Pose rig, Vector2 seat, double now, out Pose newRig)
        {
            newRig = rig;
            if (!tracked)
            {
                Lose();
                return false;
            }
            if (trackedSince < 0) trackedSince = now;
            bool settled = now - trackedSince >= trackingGraceSeconds && local.position != Vector3.zero;
            if (!settled)
            {
                detector.Lose();
                Remember(head);
                return false;
            }
            if (!detector.Update(local.position, local.rotation, now, out string trigger) || !hasLastHead || !enabled)
            {
                Remember(head);
                return false;
            }

            // 跳ぶ直前の高さに戻して、前向き・座る位置に合わせ直す
            float height = lastHead.position.y >= MinPlausibleHeight ? lastHead.position.y : head.position.y;
            newRig = ViewAlignment.AlignRig(rig, head, seat, height, out _);
            var toNew = newRig.rotation * Quaternion.Inverse(rig.rotation);
            var after = new Pose(newRig.position + toNew * (head.position - rig.position), toNew * head.rotation);
            if (!pending)
            {
                merged = new ViewResetResult
                {
                    source = ViewResetSources.System,
                    trigger = "",
                    headBefore = lastHead.position,
                    yawBefore = ViewAlignment.Heading(lastHead.rotation),
                };
            }
            foreach (var part in trigger.Split('+'))
                if (part.Length > 0 && !("+" + merged.trigger + "+").Contains("+" + part + "+"))
                    merged.trigger = merged.trigger.Length > 0 ? merged.trigger + "+" + part : part;
            merged.headAfter = after.position;
            merged.yawChange = ViewAlignment.DeltaYaw(merged.yawBefore, ViewAlignment.Heading(after.rotation));
            merged.heightCorrection += height - head.position.y;
            merged.count++;
            pending = true;
            pendingAt = now;
            Remember(after);
            return true;
        }

        /// <summary>まとめている合わせ直しを、最後に合わせ直してから mergeSeconds たっていれば（force なら今すぐ）取り出す。</summary>
        public bool TryFlush(double now, bool force, out ViewResetResult result)
        {
            result = merged;
            if (!pending || (!force && now - pendingAt < mergeSeconds)) return false;
            pending = false;
            return true;
        }
    }
}
