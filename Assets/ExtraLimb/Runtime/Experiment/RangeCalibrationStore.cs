using System;
using System.Collections.Generic;
using System.IO;
using ExtraLimb.Core;
using UnityEngine;

namespace ExtraLimb.Experiment
{
    /// <summary>1人の参加者の可動域（range_calibration の JSON の中身。2026-12-02）。</summary>
    [Serializable]
    public class RangeCalibrationFile
    {
        public string participantId = "";
        public List<SiteRange> ranges = new List<SiteRange>();
    }

    /// <summary>
    /// 可動域を参加者IDごとに保存して読み込む（2026-12-02）。
    /// Application.persistentDataPath/ExtraLimb/range_calibration/&lt;参加者ID&gt;.json に、測った部位の可動域（姿勢ごとの入力の値）を置く。
    /// ゲインは保存しない（使うたびにマッピングの型・生やす位置・ターゲットから決める）。
    /// </summary>
    public static class RangeCalibrationStore
    {
        public const string FolderName = "range_calibration";

        /// <summary>記録のフォルダに書くときのファイル名（拡張子なし）。</summary>
        public const string RecordingFileName = "range_calibration";

        public static string Folder => Path.Combine(Application.persistentDataPath, "ExtraLimb", FolderName);

        /// <summary>参加者IDのファイル。IDが空なら null。</summary>
        public static string PathFor(string participantId)
        {
            string stem = ExperimentLogger.Sanitize(participantId);
            return stem.Length == 0 ? null : Path.Combine(Folder, stem + ".json");
        }

        public static string ToJson(string participantId, IEnumerable<SiteRange> ranges)
        {
            var file = new RangeCalibrationFile { participantId = participantId ?? "" };
            if (ranges != null)
                foreach (var range in ranges)
                    if (range != null) file.ranges.Add(range);
            file.ranges.Sort((a, b) => a.site.CompareTo(b.site));
            return JsonUtility.ToJson(file, true);
        }

        /// <summary>JSON から読む。読めなければ空。</summary>
        public static List<SiteRange> FromJson(string json)
        {
            var result = new List<SiteRange>();
            if (string.IsNullOrWhiteSpace(json)) return result;
            var file = JsonUtility.FromJson<RangeCalibrationFile>(json);
            if (file?.ranges == null) return result;
            foreach (var range in file.ranges)
                if (range != null && range.site != BodySite.Unknown && RangeRecipes.Has(range.site)) result.Add(range);
            return result;
        }

        /// <summary>参加者の可動域を読む（ファイルがない・読めなければ空。読めないときは error に理由）。</summary>
        public static List<SiteRange> Load(string participantId, out string error)
        {
            error = "";
            string path = PathFor(participantId);
            if (path == null || !File.Exists(path)) return new List<SiteRange>();
            try
            {
                return FromJson(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                error = $"可動域のファイルを読めません：{path}（{e.Message}）";
                return new List<SiteRange>();
            }
        }

        /// <summary>参加者の可動域を保存する。保存したファイルの場所（できなければ null。error に理由）。</summary>
        public static string Save(string participantId, IEnumerable<SiteRange> ranges, out string error)
        {
            error = "";
            string path = PathFor(participantId);
            if (path == null)
            {
                error = "参加者IDがないため、可動域をファイルに保存していません（この再生の間だけ使います）";
                return null;
            }
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(path, ToJson(participantId, ranges));
                return path;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                error = $"可動域を保存できません：{path}（{e.Message}）";
                return null;
            }
        }
    }
}
