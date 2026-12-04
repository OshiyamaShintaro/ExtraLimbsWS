using UnityEngine;

namespace ExtraLimb.Core
{
    /// <summary>
    /// 膝の曲げ伸ばし（InputChannel.ExtendKnee、2026-12-03）を、膝と足首の2つのトラッカーで測る。
    /// <list type="bullet">
    /// <item>すねの線：膝（腿のお皿の上）のトラッカーから、同じ側の足首のトラッカーへの線（基準の座標）。</item>
    /// <item>体の前後の面（体の上と前の軸の面）での、その線の傾き（真下が 0、前へ振り出すほど正）。</item>
    /// <item>腿ごと動いた分（膝を持ち上げる・横へ開く・足を組みかえる）は、Re-center 時のすねの線を膝のトラッカーの回転で同じだけ回したもの
    /// （膝の角度が変わらなかったときのすねの線）の傾きを差し引く。膝の角度が変わったときだけ値が出る。</item>
    /// </list>
    /// 膝のトラッカーは関節の中心ではなくお皿の上にあるので、値は膝の角度の変化より少し小さい（座って 90° 伸ばすと 70〜80° ほど）。
    /// 手先へのゲインは可動域のキャリブレーションで決めるので、この差は気にしなくてよい。
    /// </summary>
    public class KneeExtensionEstimator
    {
        /// <summary>すねの線がこの長さ（m）より短ければ、足首のトラッカーではないとみなして測らない。</summary>
        public const float MinSegmentLength = 0.1f;

        readonly OneEuroFilterVector3 filter = new OneEuroFilterVector3();
        bool filterEnabled = true;

        /// <summary>Re-center 時のすねの線を持っているか。</summary>
        public bool HasNeutral { get; private set; }

        /// <summary>Re-center 時のすねの線（基準の座標、m）。</summary>
        public Vector3 NeutralSegment { get; private set; }

        /// <summary>直近のすねの線（フィルタ後、基準の座標、m）。</summary>
        public Vector3 LastSegment { get; private set; }

        public void Configure(PoseFilterSettings settings)
        {
            settings ??= new PoseFilterSettings();
            filterEnabled = settings.enabled;
            filter.minCutoff = settings.minCutoff;
            filter.beta = settings.beta;
            filter.derivativeCutoff = settings.derivativeCutoff;
        }

        /// <summary>すねの線（基準の座標）。膝と足首の姿勢はどちらも基準と同じ空間で。</summary>
        public static Vector3 Segment(Pose reference, Pose knee, Pose ankle) =>
            Quaternion.Inverse(reference.rotation) * (ankle.position - knee.position);

        /// <summary>今のすねの線を Re-center 時のものにする。短すぎれば持たない（false）。</summary>
        public bool Recenter(Vector3 segment)
        {
            filter.Reset();
            LastSegment = segment;
            HasNeutral = segment.magnitude >= MinSegmentLength;
            NeutralSegment = HasNeutral ? segment : Vector3.zero;
            return HasNeutral;
        }

        /// <summary>Re-center 時のすねの線を消す（足首のトラッカーを使わないとき）。</summary>
        public void Clear()
        {
            filter.Reset();
            HasNeutral = false;
            NeutralSegment = LastSegment = Vector3.zero;
        }

        /// <summary>トラッキングが切れて戻ったときなど、フィルタの内部状態だけを消す。</summary>
        public void ResetFilter() => filter.Reset();

        /// <summary>
        /// 膝の曲げ伸ばし（rad）。segment は今のすねの線（基準の座標、フィルタ前）、thighRotation は Re-center 時からの膝のトラッカーの回転（基準の座標）。
        /// Re-center 前は 0。
        /// </summary>
        public float Step(Vector3 segment, Quaternion thighRotation, BodyFrameCalibrator frame, float dt)
        {
            if (!HasNeutral) return 0f;
            LastSegment = filterEnabled && dt > 0f ? filter.Filter(segment, dt) : segment;
            return Extension(frame.ToBody(thighRotation * NeutralSegment), frame.ToBody(LastSegment));
        }

        /// <summary>
        /// 膝の角度が変わらなかったときのすねの線 expected と、今のすねの線 current（どちらも体の軸）から、膝の曲げ伸ばし（rad）を求める。
        /// 体の前後の面での傾きの差で、前へ振り出す向き（伸ばす）が正。
        /// </summary>
        public static float Extension(Vector3 expectedBody, Vector3 currentBody)
        {
            float difference = SagittalAngle(currentBody) - SagittalAngle(expectedBody);
            return Mathf.Repeat(difference + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
        }

        /// <summary>体の前後の面でのすねの線の傾き（rad）。真下が 0、前が +π/2、後ろが −π/2。</summary>
        public static float SagittalAngle(Vector3 body) => Mathf.Atan2(body.z, -body.y);
    }
}
