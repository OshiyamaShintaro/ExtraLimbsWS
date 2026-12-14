using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace ExtraLimb.Tracking.Meta
{
    /// <summary>
    /// 正面リセット（2026-12-13）。OVRCameraRig（カメラの基準）に付ける。
    /// <para>
    /// アプリの正面リセット（実験者パネルのボタン）：OpenXR の空間には触らず、カメラの基準を鉛直の軸まわりに回して動かし、
    /// 今の頭の向きを仮想空間の前（+z、鏡の方）に、頭の水平の位置を seatPoint に合わせる。頭の高さは変えない。
    /// 実環境で参加者がどの向きに座っていても、鏡が正面に来る。
    /// </para>
    /// <para>
    /// Meta ボタンの長押し（システムの正面リセット）：OpenXR の空間が作り直され、頭の高さが床の高さ（0）近くまで下がることがある
    /// （2026-12-13 に Link で確認。視点が床に埋まる）。頭の姿勢がトラッキングの空間で1回の更新に跳んだことで気づき
    /// （SDK の通知を受けた後は小さな跳びでも）、跳ぶ直前の頭の高さに戻して、アプリの正面リセットと同じように合わせ直す（SystemRecenterHandler）。
    /// 空間は数フレームに分けて変わるので、続けて合わせ直したものは1つにまとめて知らせる。
    /// </para>
    /// コントローラー・アバターの頭と手も同じカメラの基準の子なので一緒に動く。トラッカー（SteamVR）から追加肢を動かす計算は体を基準にしているので影響を受けない。
    /// </summary>
    [DisallowMultipleComponent]
    public class OVRViewAligner : MonoBehaviour, IViewAligner
    {
        [Tooltip("空なら同じ GameObject かシーンから探す")]
        [SerializeField] OVRCameraRig cameraRig;
        [Tooltip("正面リセットで頭を置く水平の位置（ワールドの x と z。鏡は z = 1.2 m）")]
        [SerializeField] Vector2 seatPoint = Vector2.zero;
        [Tooltip("Meta ボタンの長押し（システムの正面リセット）を受け止めて、頭の高さを戻して合わせ直す")]
        [SerializeField] bool handleSystemRecenter = true;
        [Tooltip("1回の更新でこれより大きく頭の位置が跳んだら、システムの正面リセットとみなす（m）")]
        [SerializeField] float jumpDistance = 0.25f;
        [Tooltip("1回の更新でこれより大きく頭の向きが跳んだら、システムの正面リセットとみなす（度）")]
        [SerializeField] float jumpAngle = 45f;
        [Tooltip("HMD を追跡し始めてからこの秒数は跳びを見ない（起動のときにアンカーが原点から本来の位置へ跳ぶため）")]
        [SerializeField] float trackingGraceSeconds = 1f;
        [Tooltip("続けて合わせ直したものを1つにまとめる秒数")]
        [SerializeField] float mergeSeconds = 0.4f;

        readonly SystemRecenterHandler system = new SystemRecenterHandler();
        OVRDevicePoseSource head;
        OVRCameraRig hookedRig;
        OVRDisplay hookedDisplay;
        readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        readonly List<XRInputSubsystem> hookedSubsystems = new List<XRInputSubsystem>();
        float nextNoticeCheck;
        int systemCount;

        /// <summary>システムの正面リセットを受け止めて合わせ直した回数（まとめた後の数）。</summary>
        public int SystemResetCount => systemCount;

        /// <summary>正面リセットで頭を置く水平の位置（ワールドの x と z）。</summary>
        public Vector2 SeatPoint
        {
            get => seatPoint;
            set => seatPoint = value;
        }

        Transform Root => cameraRig != null ? cameraRig.transform : null;

        void OnEnable()
        {
            if (cameraRig == null) cameraRig = GetComponent<OVRCameraRig>();
            if (cameraRig == null) cameraRig = FindFirstObjectByType<OVRCameraRig>();
            if (cameraRig == null)
            {
                Debug.LogWarning("[ExtraLimb] OVRCameraRig がないため、正面リセットを使えません", this);
                return;
            }
            head = new OVRDevicePoseSource(OVRDevice.Head, cameraRig);
            ApplySettings();
            ViewAlignment.Provider = this;
            hookedRig = cameraRig;
            hookedRig.UpdatedAnchors += OnAnchorsUpdated;
            HookSdkNotices();
        }

        void OnDisable()
        {
            if (hookedRig != null) hookedRig.UpdatedAnchors -= OnAnchorsUpdated;
            hookedRig = null;
            if (hookedDisplay != null) hookedDisplay.RecenteredPose -= OnOvrRecentered;
            hookedDisplay = null;
            foreach (var subsystem in hookedSubsystems)
                if (subsystem != null) subsystem.trackingOriginUpdated -= OnXrOriginUpdated;
            hookedSubsystems.Clear();
            if (ReferenceEquals(ViewAlignment.Provider, this)) ViewAlignment.Provider = null;
            Flush(true);
        }

        void OnValidate() => ApplySettings();

        void ApplySettings()
        {
            system.detector.jumpDistance = jumpDistance;
            system.detector.jumpAngle = jumpAngle;
            system.trackingGraceSeconds = trackingGraceSeconds;
            system.mergeSeconds = mergeSeconds;
            system.enabled = handleSystemRecenter;
        }

        void Update()
        {
            if (Time.unscaledTime >= nextNoticeCheck) HookSdkNotices();
            Flush(false);
        }

        // ---- アプリの正面リセット ----

        public bool CanAlign(out string reason)
        {
            if (cameraRig == null || head == null)
            {
                reason = "HMD のカメラ（OVRCameraRig）がないため、正面リセットできません";
                return false;
            }
            if (!HeadTracked())
            {
                reason = "HMD を追跡していないため、正面リセットできません（HMD をかぶってから）";
                return false;
            }
            reason = "";
            return true;
        }

        public bool Align(string source, out string error)
        {
            if (!CanAlign(out error)) return false;
            Flush(true);
            var root = Root;
            var eye = cameraRig.centerEyeAnchor;
            var before = new Pose(eye.position, eye.rotation);
            float yawBefore = ViewAlignment.Heading(before.rotation);
            var rig = ViewAlignment.AlignRig(new Pose(root.position, root.rotation), before, seatPoint, before.position.y, out _);
            root.SetPositionAndRotation(rig.position, rig.rotation);
            var result = new ViewResetResult
            {
                source = string.IsNullOrEmpty(source) ? "api" : source,
                trigger = "",
                headBefore = before.position,
                headAfter = eye.position,
                yawBefore = yawBefore,
                yawChange = ViewAlignment.DeltaYaw(yawBefore, ViewAlignment.Heading(eye.rotation)),
                heightCorrection = 0f,
                count = 1,
            };
            system.Remember(new Pose(eye.position, eye.rotation));
            Debug.Log($"[ExtraLimb] 正面リセット（{result.source}）：頭を水平に {result.HorizontalShift * 100f:F1} cm 動かし、{result.yawChange:F1}° 回しました");
            ViewAlignment.Notify(result);
            return true;
        }

        // ---- システムの正面リセット（Meta ボタン） ----

        // アンカーを更新するたびに（Update と描く直前）
        void OnAnchorsUpdated(OVRCameraRig rig)
        {
            if (rig != cameraRig) return;
            var root = Root;
            var eye = cameraRig.centerEyeAnchor;
            if (root == null || eye == null) return;
            // トラッキングの空間での頭の姿勢（カメラの基準を動かしても変わらない）
            var local = eye.parent != null && eye.parent != root
                ? new Pose(eye.localPosition, eye.localRotation)
                : new Pose(root.InverseTransformPoint(eye.position), Quaternion.Inverse(root.rotation) * eye.rotation);
            if (system.Process(HeadTracked(), local, new Pose(eye.position, eye.rotation), new Pose(root.position, root.rotation), seatPoint,
                    Time.unscaledTimeAsDouble, out var newRig))
                root.SetPositionAndRotation(newRig.position, newRig.rotation);
        }

        void Flush(bool force)
        {
            if (!system.TryFlush(Time.unscaledTimeAsDouble, force, out var merged)) return;
            systemCount++;
            Debug.Log($"[ExtraLimb] Meta ボタンの正面リセットを受け止めました（{merged.trigger}、{merged.count} 回）：頭の高さを {merged.heightCorrection * 100f:F1} cm 戻し、" +
                      $"水平に {merged.HorizontalShift * 100f:F1} cm 動かし、{merged.yawChange:F1}° 回しました");
            ViewAlignment.Notify(merged);
        }

        bool HeadTracked()
        {
            if (head == null) return false;
            // HMD のセッションが止まっている間（HMD を外して置いたときなど）は追跡していないとみなす（かぶり直したときの跳びを正面リセットと取り違えない）
            return OVRManagerIdleGuard.SessionRunning && head.IsTracked();
        }

        // SDK の通知（Link では来ないことがあるので、跳びを見るのが主。来たら小さな跳びでも正面リセットとみなす）
        void HookSdkNotices()
        {
            nextNoticeCheck = Time.unscaledTime + 1f;
            var display = OVRManager.display;
            if (display != null && display != hookedDisplay)
            {
                if (hookedDisplay != null) hookedDisplay.RecenteredPose -= OnOvrRecentered;
                hookedDisplay = display;
                hookedDisplay.RecenteredPose += OnOvrRecentered;
            }
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var subsystem in subsystems)
            {
                if (hookedSubsystems.Contains(subsystem)) continue;
                subsystem.trackingOriginUpdated += OnXrOriginUpdated;
                hookedSubsystems.Add(subsystem);
            }
        }

        void OnOvrRecentered() => system.detector.Notify("ovr", Time.unscaledTimeAsDouble);

        void OnXrOriginUpdated(XRInputSubsystem subsystem) => system.detector.Notify("xr", Time.unscaledTimeAsDouble);
    }
}
