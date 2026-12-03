using System;
using ExtraLimb.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace ExtraLimb.Experiment
{
    /// <summary>
    /// リーチング課題のターゲットの円（Step 5-1、計画書の1.5・決定事項#25）。
    /// 円は体の前に、体の正面を向けて置く。中心と半径は、置いたときの目（HMD）の位置と向き・身長・肩幅からの比で決めるので、
    /// 体格が違っても難易度がそろう。半径は身長からの比（本来の腕も追加肢も、長さは身長に比例するため）。生やす位置や入力部位を変えても動かさない（全条件で同じ円）。
    /// 2026-12-03 に、基準を胸（アバターの UpperChest）から目（HMD）に変えた。アバターの姿勢（座った参加者に VRIK が上体を前へ曲げるなど）で円が動かないように。
    /// 値はパイロットで決める（今は仮の値）。アセットを変えたら、パネルの「円を置き直す」で反映する。
    /// </summary>
    [CreateAssetMenu(menuName = "ExtraLimb/リーチング課題の円", fileName = "ReachLayout")]
    public class TaskLayout : ScriptableObject
    {
        /// <summary>
        /// 胸（UpperChest）からの比を目からの比に直すときの、Tポーズのアバターでの目から胸までの差（身長に対する比。2026-12-03）。
        /// 目＝頭の骨＋(0, 0.09, 0.08) m（SelfAvatarRig.headPositionOffset の逆）。身長 1.80 m のモデルで、胸は目より 0.120 m 後ろ・0.344 m 下。
        /// </summary>
        public const float ChestBehindEyesRatio = 0.120f / 1.80f, ChestBelowEyesRatio = 0.344f / 1.80f;

        [Header("円の中心（目（HMD）から）")]
        [Tooltip("体の前への距離（目から。身長に対する比）。2026-12-03 に胸からの比（1列 0.17、2列 0.21）から、Tポーズのアバターの目と胸の差（0.067）を引いて目からの比に直した" +
                 "（1列 0.103、2列 0.143。背筋を伸ばして座ったときの体に対して、今までと同じ位置）。" +
                 "胸からの比のころの経緯：2列の円は、手前の列が体に近すぎたので 0.17 → 0.21（身長 180 cm で約 7 cm 前）。ただしこのとき、アバターの上体が前へ曲がっていて円が顔のすぐ前に出ていた")]
        public float forwardRatio = 0.17f - ChestBehindEyesRatio;
        [Tooltip("目から上への高さ（身長に対する比。負なら下）。2026-12-03 に胸からの比 0.06 から、Tポーズのアバターの目と胸の差（0.191）を引いて目からの比 −0.131 に直した（身長 180 cm で目より約 24 cm 下）。" +
                 "胸からの比のころの経緯：2026-11-13 に 0.09 → 0.08（脇腹から真上に届くように）→ 0.06（顔の高さに見えたので下げた。胸の高さ（0）では直径 80 cm のとき頭部から真下に届かない）")]
        public float upRatio = 0.06f - ChestBelowEyesRatio;
        [Tooltip("体の正中から右への距離（肩幅に対する比。負なら左）。追加肢は左右2本なので正中（0）に置く（2026-11-13。右の1本だけのときは 0.3）")]
        public float rightRatio = 0f;

        [Header("円とターゲット")]
        [Tooltip("円の半径（身長に対する比）。0.222 で身長 180 cm のとき直径およそ 80 cm。どの生やす位置からも、左右どちらかの追加肢の指先が8か所すべてに届くように決める" +
                 "（2026-11-13：0.28 → 0.26（触れる点を見た目の指先に）→ 0.235（手を小さくした）→ 0.222（手の長さを身長と別に入れるようにした。手が身長の割に 2 cm 短い人でも届く））。" +
                 "2列の円は、前へずらしたのに合わせて 2026-12-03 に 0.222 → 0.18（どの生やす位置からも、今までと同じ余裕（身長 180 cm で約 6 cm）で全ターゲットに届く。一番きついのは脇腹から奥の列の上）")]
        public float radiusRatio = 0.222f;
        [Tooltip("ターゲットの数（円周上に等間隔。1つ目が真上で、参加者から見て時計回り）")]
        [Min(2)] public int targetCount = 8;
        [Tooltip("ターゲット（球）の半径（m）")]
        public float targetRadius = 0.03f;

        [Header("奥行きの列（2026-12-02）")]
        [Tooltip("同じ形の円を奥行き方向に並べる数。1 なら今までどおり円は1つ。2 なら手前と奥の2列（ターゲットは列ごとに targetCount 個）")]
        [Min(1)] public int rowCount = 1;
        [Tooltip("円の中心（forwardRatio の位置）から、一番手前と一番奥の列までの奥行き（身長に対する比）。0.05 で身長 180 cm のとき ±9 cm。列が1つなら使わない")]
        [Min(0f)] public float rowHalfDepthRatio = 0.05f;
        [Tooltip("一番奥の列の半径の倍率（手前の列が 1）。間の列は手前から奥へ直線で変える。列が1つなら使わない")]
        [Range(0.1f, 2f)] public float farRadiusScale = 0.75f;

        [Header("触れたとする距離")]
        [Tooltip("指先の太さの半分（m）。追加肢も本来の手も、見た目の中指の先からこの距離だけ指の付け根の向きに戻った点を中心に、この半径の球が、ターゲットの球に重なったら触れたとする（球の先端が指先）。" +
                 "2026-11-13 に本来の手も、手のひら（半径 4 cm）から追加肢と同じ指先にそろえた")]
        [FormerlySerializedAs("extraLimbProbeRadius")]
        public float probeRadius = 0.01f;

        /// <summary>目（HMD）の位置と向き（SelfAvatarRig.TryGetEyePose）と身長・肩幅（m）から、円を作る。</summary>
        public ReachRing Compute(Pose eyes, float height, float shoulderWidth) =>
            ReachRing.Create(eyes, height, shoulderWidth, forwardRatio, upRatio, rightRatio, radiusRatio, targetCount,
                rowCount, rowHalfDepthRatio, farRadiusScale);
    }

    /// <summary>
    /// 置いたターゲットの円（ワールド座標）。奥行き方向に複数の列（同じ形の円）を並べられる（2026-12-02）。
    /// ターゲットは手前の列から順に、列ごとに PerRow 個（列の中は真上から参加者に見て時計回り）。
    /// center・radius は一番手前の列のもの（列が1つなら円そのもの）。
    /// </summary>
    [Serializable]
    public struct ReachRing
    {
        /// <summary>一番手前の列の中心。</summary>
        public Vector3 center;

        /// <summary>参加者から見た右（水平）。</summary>
        public Vector3 right;

        /// <summary>上（鉛直）。</summary>
        public Vector3 up;

        /// <summary>参加者の前（水平）。円の面はこれに垂直。</summary>
        public Vector3 forward;

        /// <summary>一番手前の列の半径。</summary>
        public float radius;
        public Vector3[] targets;

        /// <summary>列ごとの中心（手前から）。</summary>
        public Vector3[] rowCenters;

        /// <summary>列ごとの半径（手前から）。</summary>
        public float[] rowRadii;

        public int Count => targets?.Length ?? 0;

        /// <summary>列の数（1 以上。作っていなければ 0）。</summary>
        public int Rows => rowCenters?.Length ?? 0;

        /// <summary>1列のターゲットの数。</summary>
        public int PerRow => Rows > 0 ? Count / Rows : Count;

        /// <summary>ターゲット k の列（0＝一番手前）。</summary>
        public int Row(int k) => PerRow > 0 ? k / PerRow : 0;

        /// <summary>ターゲット k の、列の中の番号（0 始まり。0＝真上）。</summary>
        public int IndexInRow(int k) => PerRow > 0 ? k % PerRow : k;

        /// <summary>
        /// 円を作る（列は1つ）。anchor は基準の姿勢（目）。前と右は anchor の向きを水平にしたもの（上から見た向き。うつむいていてもよい）、上は鉛直。
        /// 中心＝基準＋前×(身長×forwardRatio)＋上×(身長×upRatio)＋右×(肩幅×rightRatio)、
        /// 半径＝身長×radiusRatio。ターゲット k（0 始まり）は真上から参加者に見て時計回りに 360°/count ずつ。
        /// </summary>
        public static ReachRing Create(Pose anchor, float height, float shoulderWidth, float forwardRatio, float upRatio, float rightRatio, float radiusRatio, int count) =>
            Create(anchor, height, shoulderWidth, forwardRatio, upRatio, rightRatio, radiusRatio, count, 1, 0f, 1f);

        /// <summary>
        /// 奥行き方向に rows 列の円を作る。列の中心は、1列のときの中心から前へ −身長×rowHalfDepthRatio 〜 ＋身長×rowHalfDepthRatio に等間隔
        /// （手前から）。半径は手前の列が 身長×radiusRatio、一番奥の列がその farRadiusScale 倍で、間は直線で変える。各列に count 個のターゲット。
        /// </summary>
        public static ReachRing Create(Pose anchor, float height, float shoulderWidth, float forwardRatio, float upRatio, float rightRatio, float radiusRatio, int count,
            int rows, float rowHalfDepthRatio, float farRadiusScale)
        {
            var up = Vector3.up;
            // 上から見た向き（真下に近い所を見ていても、頭の右から決まる。2026-12-03）
            var forward = FrameLeveling.Level(anchor.rotation, up) * Vector3.forward;
            forward = Vector3.ProjectOnPlane(forward, up);
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            var right = Vector3.Cross(up, forward).normalized;
            rows = Mathf.Max(1, rows);
            count = Mathf.Max(0, count);
            var middle = anchor.position + forward * (height * forwardRatio) + up * (height * upRatio) + right * (shoulderWidth * rightRatio);
            float nearRadius = Mathf.Max(0f, height * radiusRatio);
            float halfDepth = rows > 1 ? Mathf.Max(0f, height * rowHalfDepthRatio) : 0f;
            var ring = new ReachRing
            {
                right = right,
                up = up,
                forward = forward,
                targets = new Vector3[count * rows],
                rowCenters = new Vector3[rows],
                rowRadii = new float[rows],
            };
            for (int r = 0; r < rows; r++)
            {
                float f = rows > 1 ? (float)r / (rows - 1) : 0f;
                ring.rowCenters[r] = middle + forward * Mathf.Lerp(-halfDepth, halfDepth, f);
                ring.rowRadii[r] = nearRadius * Mathf.Lerp(1f, rows > 1 ? farRadiusScale : 1f, f);
                for (int k = 0; k < count; k++)
                {
                    float angle = Mathf.PI * 0.5f - k * 2f * Mathf.PI / count;
                    ring.targets[r * count + k] = ring.rowCenters[r] + ring.rowRadii[r] * (Mathf.Cos(angle) * right + Mathf.Sin(angle) * up);
                }
            }
            ring.center = ring.rowCenters[0];
            ring.radius = ring.rowRadii[0];
            return ring;
        }

        /// <summary>ターゲット k の位置の名前。列が1つなら PositionName と同じ。列が2つなら「手前・上」「奥・右上」など。</summary>
        public string Name(int k)
        {
            string position = PositionName(IndexInRow(k), PerRow);
            return Rows > 1 ? $"{RowName(Row(k), Rows)}・{position}" : position;
        }

        /// <summary>列 r の名前（2列なら手前・奥、それ以外は「列1」から）。</summary>
        public static string RowName(int r, int rows)
        {
            if (rows == 2 && (r == 0 || r == 1)) return r == 0 ? "手前" : "奥";
            return $"列{r + 1}";
        }

        /// <summary>ターゲット k の位置の名前（上・右上・右 … 8個のとき。それ以外は番号）。</summary>
        public static string PositionName(int k, int count)
        {
            if (count == 8 && k >= 0 && k < 8) return new[] { "上", "右上", "右", "右下", "下", "左下", "左", "左上" }[k];
            return (k + 1).ToString();
        }
    }
}
