using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ExtraLimb.Core
{
    /// <summary>可動域の端（手先の軸の低い側＝左・下・手前、高い側＝右・上・奥）。</summary>
    public enum RangeEnd
    {
        Low = 0,
        High = 1,
    }

    /// <summary>姿勢が決める、手先の軸（0=右、1=上、2=前）の端。</summary>
    [Serializable]
    public struct RangeEndEffect
    {
        public int axis;
        public RangeEnd end;

        public RangeEndEffect(int axis, RangeEnd end)
        {
            this.axis = axis;
            this.end = end;
        }
    }

    /// <summary>可動域を測る姿勢の1つ。</summary>
    public sealed class RangePose
    {
        /// <summary>記録に使うID。</summary>
        public readonly string id;

        /// <summary>実験者向けの短い名前（「足を伸ばす」）。</summary>
        public readonly string name;

        /// <summary>参加者（HMD）への案内。</summary>
        public readonly string prompt;

        /// <summary>楽な姿勢（ここで Re-center し、変位 0 とする）か。</summary>
        public readonly bool neutral;

        /// <summary>この姿勢で決める端。</summary>
        public readonly RangeEndEffect[] ends;

        public RangePose(string id, string name, string prompt, bool neutral, params RangeEndEffect[] ends)
        {
            this.id = id;
            this.name = name;
            this.prompt = prompt;
            this.neutral = neutral;
            this.ends = ends ?? Array.Empty<RangeEndEffect>();
        }
    }

    /// <summary>
    /// 部位ごとの可動域を測る姿勢の並び（2026-12-02）。右の部位で書く（左の部位で動かす左の追加肢は、右で測った値を鏡に写して使う）。
    /// 楽な姿勢（1つ目）がどちらかの端になる軸は「片側」で、手先の休めの位置をターゲットの範囲の端より少し外にずらす（RangeGains）。
    /// 肘は測らない（今のゲインのまま）。肩の x（上体のひねり）も測らない。
    /// </summary>
    public static class RangeRecipes
    {
        const int X = 0, Y = 1, Z = 2;

        static readonly RangePose[] Ankle =
        {
            new RangePose("ankle_down", "足を下ろす（楽な姿勢）", "楽に座り、足を床に下ろしてください", true,
                new RangeEndEffect(Y, RangeEnd.Low), new RangeEndEffect(Z, RangeEnd.Low)),
            new RangePose("ankle_extend", "足を伸ばす", "膝を伸ばして、足を前へ伸ばしてください", false,
                new RangeEndEffect(Y, RangeEnd.High), new RangeEndEffect(Z, RangeEnd.High)),
            new RangePose("ankle_left", "左へ45°", "足を下ろしたまま、足先を左へ45°くらい振ってください", false,
                new RangeEndEffect(X, RangeEnd.Low)),
            new RangePose("ankle_right", "右へ45°", "足を下ろしたまま、足先を右へ45°くらい振ってください", false,
                new RangeEndEffect(X, RangeEnd.High)),
        };

        static readonly RangePose[] Knee =
        {
            new RangePose("knee_down", "足裏を床につける（楽な姿勢）", "楽に座り、足の裏を床につけてください", true,
                new RangeEndEffect(Y, RangeEnd.Low), new RangeEndEffect(Z, RangeEnd.Low)),
            new RangePose("knee_raise", "膝を30°くらい上げる", "膝を30°くらい持ち上げてください", false,
                new RangeEndEffect(Y, RangeEnd.High)),
            new RangePose("knee_extend", "膝を伸ばす", "膝を伸ばして、足を前へ伸ばしてください", false,
                new RangeEndEffect(Z, RangeEnd.High)),
            new RangePose("knee_left", "左へ45°", "足を床につけたまま、膝を左へ45°くらい倒してください", false,
                new RangeEndEffect(X, RangeEnd.Low)),
            new RangePose("knee_right", "右へ45°", "足を床につけたまま、膝を右へ45°くらい倒してください", false,
                new RangeEndEffect(X, RangeEnd.High)),
        };

        static readonly RangePose[] Shoulder =
        {
            new RangePose("shoulder_rest", "楽な姿勢", "楽に座り、肩の力を抜いてください", true),
            new RangePose("shoulder_up", "すくめる", "肩をできるだけ上へすくめてください", false,
                new RangeEndEffect(Y, RangeEnd.High)),
            new RangePose("shoulder_down", "下げる", "肩をできるだけ下げてください", false,
                new RangeEndEffect(Y, RangeEnd.Low)),
            new RangePose("shoulder_forward", "前へ出す", "肩をできるだけ前へ出してください", false,
                new RangeEndEffect(Z, RangeEnd.High)),
            new RangePose("shoulder_back", "後ろへ引く", "肩をできるだけ後ろへ引いてください", false,
                new RangeEndEffect(Z, RangeEnd.Low)),
        };

        /// <summary>部位の姿勢の並び（左の部位は右と同じ）。測らない部位は空。</summary>
        public static IReadOnlyList<RangePose> For(BodySite site)
        {
            switch (BodySites.OnSide(site, left: false))
            {
                case BodySite.RightAnkle: return Ankle;
                case BodySite.RightKnee: return Knee;
                case BodySite.RightShoulder: return Shoulder;
                default: return Array.Empty<RangePose>();
            }
        }

        /// <summary>その部位の可動域を測るか。</summary>
        public static bool Has(BodySite site) => For(site).Count > 0;
    }

    /// <summary>1つの姿勢で記録した入力の6つの値（体の軸、Re-center からの変位）。</summary>
    [Serializable]
    public class RangePoseRecord
    {
        public string poseId;

        /// <summary>並進（m）。x=右、y=上、z=前。</summary>
        public Vector3 translation;

        /// <summary>回転ベクトル（rad、体の軸）。</summary>
        public Vector3 rotation;

        public RangePoseRecord() { }

        public RangePoseRecord(string poseId, InputChannels channels)
        {
            this.poseId = poseId;
            translation = channels.translation;
            rotation = channels.rotation;
        }

        public InputChannels Channels => new InputChannels(translation, rotation);
    }

    /// <summary>
    /// 1つの部位（右の部位）で測った可動域。姿勢ごとの入力の6つの値をそのまま持ち、手先の軸の値（u）は使うときにマッピングの型で求める
    /// （型を変えても測り直さずに済む）。
    /// </summary>
    [Serializable]
    public class SiteRange
    {
        public BodySite site;

        /// <summary>測った日時（ISO 8601）。</summary>
        public string measuredAt = "";

        public List<RangePoseRecord> poses = new List<RangePoseRecord>();

        public RangePoseRecord Find(string poseId)
        {
            foreach (var pose in poses)
                if (pose.poseId == poseId) return pose;
            return null;
        }
    }

    /// <summary>手先の1つの軸の可動域（マッピングの型を通した後の変位 u、m）。</summary>
    public struct RangeAxis
    {
        /// <summary>両方の端を測ったか。</summary>
        public bool calibrated;

        /// <summary>楽な姿勢がどちらかの端になっているか（片側の軸）。</summary>
        public bool oneSided;

        /// <summary>片側の軸で、楽な姿勢がどちらの端か。</summary>
        public RangeEnd neutralEnd;

        /// <summary>低い端（左・下・手前）の姿勢の u。</summary>
        public float uLow;

        /// <summary>高い端（右・上・奥）の姿勢の u。</summary>
        public float uHigh;

        /// <summary>低い端・高い端の名前（姿勢の名前）。</summary>
        public string lowPose, highPose;

        public float U(RangeEnd end) => end == RangeEnd.Low ? uLow : uHigh;
    }

    /// <summary>可動域の記録から、手先の軸ごとの可動域を求める。</summary>
    public static class RangeCalibration
    {
        /// <summary>測った向きの動きの最小（m）。これより小さければ測り直してもらう。</summary>
        public const float DefaultMinRangeMeters = 0.02f;

        static readonly string[] AxisNames = { "左右", "上下", "前後" };

        /// <summary>手先の軸の名前（左右・上下・前後）。</summary>
        public static string AxisName(int axis) => axis >= 0 && axis < 3 ? AxisNames[axis] : axis.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// 入力の6つの値を左右の鏡に写す（右の部位の動きを、左の同じ部位の左右対称な動きにする）。
        /// 並進は右（x）が逆、回転ベクトル（軸性ベクトル）は x 成分（前へ傾ける）がそのままで、y（ひねり）・z（横へ傾ける）が逆になる。
        /// </summary>
        public static InputChannels Mirror(InputChannels channels)
        {
            var t = channels.translation;
            var r = channels.rotation;
            return new InputChannels(new Vector3(-t.x, t.y, t.z), new Vector3(r.x, -r.y, -r.z));
        }

        /// <summary>
        /// 手先の3軸の可動域。mapping はその追加肢のマッピングの型（左の追加肢なら鏡に写した型）。
        /// mirror が true なら、右で測った記録を鏡に写して左の追加肢に使う（左右の軸は端も入れ替える）。
        /// </summary>
        public static RangeAxis[] Axes(SiteRange range, AxisMapping mapping, bool mirror)
        {
            var axes = new RangeAxis[3];
            if (range == null) return axes;
            var hasLow = new bool[3];
            var hasHigh = new bool[3];
            foreach (var pose in RangeRecipes.For(range.site))
            {
                Vector3 u;
                if (pose.neutral)
                {
                    u = Vector3.zero;
                }
                else
                {
                    var record = range.Find(pose.id);
                    if (record == null) continue;
                    var channels = mirror ? Mirror(record.Channels) : record.Channels;
                    u = mapping.Apply(channels);
                }
                foreach (var effect in pose.ends)
                {
                    int axis = effect.axis;
                    var end = mirror && axis == 0 ? Opposite(effect.end) : effect.end;
                    if (end == RangeEnd.Low)
                    {
                        axes[axis].uLow = u[axis];
                        axes[axis].lowPose = pose.name;
                        hasLow[axis] = true;
                    }
                    else
                    {
                        axes[axis].uHigh = u[axis];
                        axes[axis].highPose = pose.name;
                        hasHigh[axis] = true;
                    }
                    if (pose.neutral)
                    {
                        axes[axis].oneSided = true;
                        axes[axis].neutralEnd = end;
                    }
                }
            }
            for (int axis = 0; axis < 3; axis++) axes[axis].calibrated = hasLow[axis] && hasHigh[axis];
            return axes;
        }

        /// <summary>
        /// 測った可動域が使えるか。測った向きの動きが minRange（m）より小さい、または両側の軸で楽な姿勢が両端の間にないときは false
        /// （error に測り直す姿勢を書く）。
        /// </summary>
        public static bool Validate(SiteRange range, AxisMapping mapping, float minRange, out string error)
        {
            if (range == null)
            {
                error = "可動域がありません";
                return false;
            }
            var problems = new List<string>();
            var axes = Axes(range, mapping, false);
            foreach (var pose in RangeRecipes.For(range.site))
                if (!pose.neutral && range.Find(pose.id) == null) problems.Add($"「{pose.name}」をまだ記録していません");
            for (int axis = 0; axis < 3; axis++)
            {
                var a = axes[axis];
                if (!a.calibrated) continue;
                if (a.oneSided)
                {
                    var moving = Opposite(a.neutralEnd);
                    float u = a.U(moving);
                    if (Mathf.Abs(u) < minRange)
                        problems.Add($"{AxisName(axis)}：「{(moving == RangeEnd.Low ? a.lowPose : a.highPose)}」の動きが小さすぎます（{Cm(u)} cm）");
                    continue;
                }
                bool small = false;
                if (Mathf.Abs(a.uLow) < minRange)
                {
                    problems.Add($"{AxisName(axis)}：「{a.lowPose}」の動きが小さすぎます（{Cm(a.uLow)} cm）");
                    small = true;
                }
                if (Mathf.Abs(a.uHigh) < minRange)
                {
                    problems.Add($"{AxisName(axis)}：「{a.highPose}」の動きが小さすぎます（{Cm(a.uHigh)} cm）");
                    small = true;
                }
                if (!small && Mathf.Sign(a.uLow) == Mathf.Sign(a.uHigh))
                    problems.Add($"{AxisName(axis)}：「{a.lowPose}」と「{a.highPose}」が楽な姿勢から同じ向きに動いています（{Cm(a.uLow)} cm、{Cm(a.uHigh)} cm）");
            }
            error = string.Join("\n", problems);
            return problems.Count == 0;
        }

        /// <summary>手先の3軸の可動域の説明（左右 −12〜+15 cm、上下 0〜+30 cm（片側）など）。</summary>
        public static string Describe(RangeAxis[] axes)
        {
            var parts = new List<string>();
            for (int axis = 0; axis < 3 && axes != null && axis < axes.Length; axis++)
            {
                var a = axes[axis];
                if (!a.calibrated) continue;
                parts.Add($"{AxisName(axis)} {Cm(a.uLow)}〜{Cm(a.uHigh)} cm{(a.oneSided ? "（片側）" : "")}");
            }
            return parts.Count > 0 ? string.Join("、", parts) : "測った軸なし";
        }

        public static RangeEnd Opposite(RangeEnd end) => end == RangeEnd.Low ? RangeEnd.High : RangeEnd.Low;

        static string Cm(float meters) => (meters * 100f).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 可動域のキャリブレーションの進行（姿勢を1つずつ案内し、実験者の合図で記録する）。MonoBehaviour に依存しない。
    /// 楽な姿勢（neutral）では入力の値を 0 として記録する（記録の直前に Re-center するため）。
    /// </summary>
    public class RangeCalibrationRun
    {
        readonly List<RangePoseRecord> records = new List<RangePoseRecord>();
        IReadOnlyList<RangePose> poses = Array.Empty<RangePose>();

        public BodySite Site { get; private set; } = BodySite.Unknown;
        public bool IsActive { get; private set; }

        /// <summary>今の姿勢の番号（0 始まり）。すべて記録したら Count。</summary>
        public int Index { get; private set; }

        public IReadOnlyList<RangePose> Poses => poses;
        public int Count => poses.Count;
        public RangePose Current => IsActive && Index < poses.Count ? poses[Index] : null;
        public bool IsComplete => IsActive && Index >= poses.Count;

        /// <summary>記録した姿勢の値（姿勢の順）。</summary>
        public IReadOnlyList<RangePoseRecord> Records => records;

        /// <summary>始める。測らない部位なら false。</summary>
        public bool Begin(BodySite site)
        {
            var list = RangeRecipes.For(site);
            if (list.Count == 0) return false;
            Site = BodySites.OnSide(site, left: false);
            poses = list;
            records.Clear();
            Index = 0;
            IsActive = true;
            return true;
        }

        /// <summary>今の姿勢を記録して次へ進む。楽な姿勢では channels を使わず 0 にする。</summary>
        public bool Capture(InputChannels channels)
        {
            var pose = Current;
            if (pose == null) return false;
            if (records.Count > Index) records.RemoveRange(Index, records.Count - Index);
            records.Add(new RangePoseRecord(pose.id, pose.neutral ? InputChannels.Zero : channels));
            Index++;
            return true;
        }

        /// <summary>1つ前の姿勢に戻る（その姿勢から記録し直す）。</summary>
        public bool Back()
        {
            if (!IsActive || Index == 0) return false;
            Index--;
            if (records.Count > Index) records.RemoveRange(Index, records.Count - Index);
            return true;
        }

        public void Cancel()
        {
            IsActive = false;
            records.Clear();
            Index = 0;
        }

        /// <summary>記録から可動域を作る（すべて記録したときだけ）。</summary>
        public SiteRange Build(string measuredAt)
        {
            if (!IsComplete) return null;
            return new SiteRange { site = Site, measuredAt = measuredAt ?? "", poses = new List<RangePoseRecord>(records) };
        }

        /// <summary>終える（Build の後に呼ぶ）。</summary>
        public void Finish()
        {
            IsActive = false;
            Index = 0;
        }
    }
}
