using System.Collections.Generic;
using System.Text;
using ExtraLimb.Experiment;
using UnityEngine;
using UnityEngine.UIElements;

namespace ExtraLimb.UI
{
    /// <summary>
    /// HMD の中の通知（Step 4-2b、計画書の Part 2-4「HMD内」）：「条件が変わります」、課題開始のカウントダウン（3, 2, 1, はじめ）。
    /// UI Toolkit で文字を RenderTexture に描き、HMD のカメラの前（頭に付いて動く）に置いた板に貼る。板は DisplayLayers.HmdOnly に置くので、モニタには映らない。
    /// 今出している文は実験者パネルの上の表示にも出す。出した通知は記録に残す（hmd_notice）。
    /// 生やす位置・入力の部位・マッピングの型・2本目の表示を、パネルかホットキーで変えたときは、自動で「条件が変わります」を出す。
    /// HMD のカメラがないシーン（DesktopDev）では、確認用にモニタのカメラの前に出す。
    /// 条件の進行（ConditionRunner、Step 4-3）は IParticipantNotice としてこれを使う。
    /// 少し長い文は字を少し小さくして1行で出す。それでは字が小さくなりすぎる長い文（「楽な姿勢で、両足をそろえて止まってください」、
    /// 可動域の姿勢の案内など）は、句読点やかなと漢字の境目で折り返し、板を縦に伸ばして字を大きいまま出す（2026-12-03）。
    /// </summary>
    [DefaultExecutionOrder(10080)]
    public class HmdNotice : MonoBehaviour, IParticipantNotice
    {
        [Tooltip("空ならシーンから探す")]
        [SerializeField] LimbSession session;
        [Tooltip("空なら、第三者視点のカメラ以外で XR に描くカメラ（OVRCameraRig の CenterEyeAnchor）")]
        [SerializeField] Camera hmdCamera;
        [Tooltip("文字の見た目のテーマ。空ならシーンの UIDocument のものを使う")]
        [SerializeField] ThemeStyleSheet theme;
        [Tooltip("目からの距離（m）")]
        [SerializeField] float distance = 1.2f;
        [Tooltip("目の高さからのずれ（m、下が負）")]
        [SerializeField] float heightOffset = -0.08f;
        [Tooltip("板の大きさ（m）。高さは1行の文のときのもの（長い文を折り返すときは maxHeight まで縦に伸ばす）")]
        [SerializeField] Vector2 size = new Vector2(0.56f, 0.14f);
        [Tooltip("size の板に描く字のピクセル数")]
        [SerializeField] Vector2Int resolution = new Vector2Int(1024, 256);
        [Tooltip("長い文を折り返して出すときの、板の高さの上限（m）")]
        [SerializeField] float maxHeight = 0.28f;
        [SerializeField] float fontSize = 110f;
        [Tooltip("fontSize の字で1行に入る字数（全角の字で数える）。これより長い文は、字を小さくするか折り返す")]
        [SerializeField] float charactersAtFullSize = 8.5f;
        [SerializeField] float defaultSeconds = 2.5f;
        [Tooltip("生やす位置・入力の部位・型・2本目を変えたら、自動で通知する")]
        [SerializeField] bool notifyConditionChanges = true;
        [SerializeField] string conditionChangedText = "条件が変わります";
        [Tooltip("HMD のカメラがないとき、確認用にモニタのカメラの前に出す")]
        [SerializeField] bool fallbackToMonitor = true;

        /// <summary>1行の高さ（字の大きさに対する比）。日本語のフォントの行の高さより少し大きめに見積もる。</summary>
        public const float LineHeightEm = 1.45f;

        /// <summary>文の上下の余白の合計（字の大きさに対する比）。</summary>
        public const float PaddingEm = 0.4f;

        /// <summary>1行に縮めた字がこの割合（fontSize に対する）以上なら、折り返さずに1行で出す。</summary>
        public const float KeepOneLineRatio = 0.75f;

        /// <summary>語の途中で折らずに済むよう字を小さくするのは、収まる一番大きな字のこの割合まで。</summary>
        public const float CleanBreakSizeRatio = 0.8f;

        readonly NoticeSchedule schedule = new NoticeSchedule();
        RenderTexture texture;
        PanelSettings settings;
        UIDocument document;
        GameObject documentObject;
        Label label;
        Transform board;
        Material boardMaterial;
        // 1行の文の板の高さと、折り返したときの上限（どちらも字のピクセル数）
        float minHeightPixels, maxHeightPixels;
        Camera attachedTo;
        string shown = "";
        string lastReported = "";
        float lastReportTime = float.NegativeInfinity;
        float nextCameraCheck;

        /// <summary>今 HMD に出している文（なければ空文字）。</summary>
        public string CurrentText => shown;

        /// <summary>HMD のカメラに付いているか（false ならモニタのカメラの前に出している）。</summary>
        public bool OnHmd { get; private set; }

        void OnEnable()
        {
            if (session == null) session = FindFirstObjectByType<LimbSession>();
            if (session != null) session.EventRaised += OnSessionEvent;
        }

        void OnDisable()
        {
            if (session != null) session.EventRaised -= OnSessionEvent;
        }

        void OnDestroy()
        {
            if (documentObject != null) Destroy(documentObject);
            if (texture != null) texture.Release();
            if (settings != null) Destroy(settings);
        }

        /// <summary>文を seconds 秒（省略すると既定の秒数）だけ出す。</summary>
        public void Show(string text, float seconds = -1f)
        {
            schedule.Show(Time.unscaledTimeAsDouble, text, seconds > 0f ? seconds : defaultSeconds);
            Report(text);
        }

        /// <summary>from から1秒ずつ数え、最後に doneText を出す（課題の開始など）。</summary>
        public void Countdown(int from = 3, string doneText = "はじめ")
        {
            schedule.Countdown(Time.unscaledTimeAsDouble, from, doneText);
            Report($"カウントダウン {from}→{doneText}");
        }

        /// <summary>出している通知を消す。</summary>
        public void Clear() => schedule.Clear();

        void Report(string text)
        {
            // 同じ文を続けて出したとき（F1 で左右の2本が変わるなど）は1回だけ記録する
            if (text == lastReported && Time.unscaledTime - lastReportTime < 0.5f) return;
            lastReported = text;
            lastReportTime = Time.unscaledTime;
            session?.Report(SessionEventTypes.HmdNotice, "participant", "text", "", text, $"HMD に「{text}」を出しました");
        }

        void OnSessionEvent(SessionEvent e)
        {
            if (!notifyConditionChanges || e.origin == ChangeOrigins.System || e.origin == ChangeOrigins.Replay) return;
            bool condition = e.type == SessionEventTypes.TwoLimbs
                             || (e.type == SessionEventTypes.Config && (e.key == "attachPointId" || e.key == "inputSite" || e.key == "mappingPresetId"));
            if (condition) Show(conditionChangedText);
        }

        void LateUpdate()
        {
            if (document == null) Build();
            if (board == null) return;
            AttachToCamera();

            string text = schedule.TextAt(Time.unscaledTimeAsDouble);
            if (text != shown)
            {
                shown = text;
                if (label != null)
                {
                    var layout = Layout(text, fontSize, charactersAtFullSize, maxHeightPixels);
                    float height = Mathf.Clamp(Mathf.Ceil(layout.height), minHeightPixels, maxHeightPixels);
                    label.text = layout.text;
                    label.style.fontSize = layout.fontSize;
                    label.style.height = height;
                    SetBoardHeight(height);
                }
            }
            board.gameObject.SetActive(shown.Length > 0 && attachedTo != null);
        }

        // 板の高さを、文の高さ（ピクセル）に合わせる。字は描いた絵の上から height ピクセルだけを貼る（板の中心の位置は変えない）
        void SetBoardHeight(float height)
        {
            if (board == null || texture == null || boardMaterial == null || minHeightPixels <= 0f) return;
            board.localScale = new Vector3(size.x, size.y * height / minHeightPixels, 1f);
            float used = height / texture.height;
            var scale = new Vector2(1f, used);
            var offset = new Vector2(0f, 1f - used);
            if (boardMaterial.HasProperty("_BaseMap"))
            {
                boardMaterial.SetTextureScale("_BaseMap", scale);
                boardMaterial.SetTextureOffset("_BaseMap", offset);
            }
            boardMaterial.mainTextureScale = scale;
            boardMaterial.mainTextureOffset = offset;
        }

        void AttachToCamera()
        {
            // カメラを探すのは 0.5 秒ごと（Camera.allCameras は毎回配列を作るため）
            if (attachedTo != null && Time.unscaledTime < nextCameraCheck) return;
            nextCameraCheck = Time.unscaledTime + 0.5f;
            var camera = hmdCamera != null ? hmdCamera : FindHmdCamera();
            bool onHmd = camera != null;
            if (camera == null && fallbackToMonitor)
            {
                var spectator = FindFirstObjectByType<SpectatorCamera>();
                camera = spectator != null ? spectator.GetComponent<Camera>() : Camera.main;
            }
            if (camera == attachedTo) return;
            attachedTo = camera;
            OnHmd = onHmd;
            if (camera == null) return;
            board.SetParent(camera.transform, false);
            board.localPosition = new Vector3(0f, heightOffset, distance);
            board.localRotation = Quaternion.identity;
            // HMD にだけ描く。確認用にモニタに出すときは、モニタにだけ描く
            DisplayLayers.SetLayerRecursively(board.gameObject, onHmd ? DisplayLayers.HmdOnly : DisplayLayers.MonitorOnly);
        }

        /// <summary>
        /// 折り返さずに板の幅に収まる字の大きさ（半角の字は 0.55 字として数える）。文の中の改行で分けた行のうち、一番長い行で決める。
        /// </summary>
        public static float FittedFontSize(string text, float fullSize, float charactersAtFullSize)
        {
            if (string.IsNullOrEmpty(text) || charactersAtFullSize <= 0f) return fullSize;
            float width = 0f;
            foreach (var line in Paragraphs(text)) width = Mathf.Max(width, Width(line));
            return width <= charactersAtFullSize ? fullSize : fullSize * charactersAtFullSize / width;
        }

        /// <summary>HMD の板に出す文の割り付け。</summary>
        public readonly struct NoticeLayout
        {
            /// <summary>折り返しの改行を入れた文。</summary>
            public readonly string text;

            /// <summary>字の大きさ（ピクセル）。</summary>
            public readonly float fontSize;

            public readonly int lines;

            /// <summary>文の高さ（行の高さ×行数＋上下の余白、ピクセル）。</summary>
            public readonly float height;

            public NoticeLayout(string text, float fontSize, int lines)
            {
                this.text = text;
                this.fontSize = fontSize;
                this.lines = lines;
                height = lines > 0 ? (lines * LineHeightEm + PaddingEm) * fontSize : 0f;
            }
        }

        /// <summary>
        /// 文を板に割り付ける（2026-12-03）。1行は fullSize の字で charactersAtFullSize 字（全角）まで。文の中の改行はそのまま使う。
        /// 1行に縮めても字が fullSize の KeepOneLineRatio 倍以上なら、折り返さずに1行で出す（今までの短い通知の見た目のまま）。
        /// そうでなければ折り返し、行の高さの合計が maxHeight（ピクセル）に収まる一番大きな字にする。
        /// </summary>
        public static NoticeLayout Layout(string text, float fullSize, float charactersAtFullSize, float maxHeight)
        {
            if (string.IsNullOrEmpty(text)) return new NoticeLayout("", fullSize, 0);
            var paragraphs = Paragraphs(text);
            var oneLine = new NoticeLayout(string.Join("\n", paragraphs), FittedFontSize(text, fullSize, charactersAtFullSize), paragraphs.Length);
            oneLine = ShrinkToHeight(oneLine, maxHeight, fullSize);
            if (charactersAtFullSize <= 0f || oneLine.fontSize >= fullSize * KeepOneLineRatio) return oneLine;

            // 語の途中で折らないと収まらない大きさ（「くださ｜い」）なら、少し小さくして語の切れ目で折れる大きさを探す。
            // 収まる一番大きな字の CleanBreakSizeRatio 倍より小さくなるなら、語の途中で折ったものを使う（2026-12-03）
            float minSize = fullSize * 0.2f;
            float size = fullSize;
            bool hasFallback = false;
            var fallback = oneLine;
            while (true)
            {
                var lines = Wrap(text, charactersAtFullSize * fullSize / size, out bool forced);
                var wrapped = new NoticeLayout(string.Join("\n", lines), size, lines.Count);
                bool fits = wrapped.height <= maxHeight;
                if (fits && !hasFallback)
                {
                    fallback = wrapped;
                    hasFallback = true;
                }
                NoticeLayout? chosen = null;
                if (fits && !forced) chosen = wrapped;
                else if (hasFallback && (size * 0.95f < fallback.fontSize * CleanBreakSizeRatio || size <= minSize)) chosen = fallback;
                else if (size <= minSize) chosen = wrapped;
                if (chosen.HasValue)
                    return chosen.Value.fontSize > oneLine.fontSize ? chosen.Value : oneLine;
                size = Mathf.Max(minSize, size * 0.95f);
            }
        }

        // 行数はそのままで、高さが maxHeight に収まるまで字を小さくする
        static NoticeLayout ShrinkToHeight(NoticeLayout layout, float maxHeight, float fullSize)
        {
            if (layout.height <= maxHeight || layout.lines == 0) return layout;
            float size = Mathf.Max(fullSize * 0.2f, maxHeight / (layout.lines * LineHeightEm + PaddingEm));
            return new NoticeLayout(layout.text, Mathf.Min(layout.fontSize, size), layout.lines);
        }

        /// <summary>
        /// 文を1行 capacity 字（全角で数える。半角は 0.55 字）までに折り返す。句読点・閉じ括弧の後、開き括弧の前、ひらがなから漢字・カタカナに
        /// 変わるところで折り返し（短すぎる行になるなら字の途中で折る）、行の頭に句読点・閉じ括弧・小さいかなを置かない。文の中の改行はそのまま使う。
        /// </summary>
        public static List<string> Wrap(string text, float capacity) => Wrap(text, capacity, out _);

        /// <summary>Wrap と同じ。forced は、折り返せる位置がなく語の途中で折ったところがあるか。</summary>
        public static List<string> Wrap(string text, float capacity, out bool forced)
        {
            forced = false;
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;
            var line = new StringBuilder();
            foreach (var paragraph in Paragraphs(text))
            {
                line.Clear();
                foreach (char c in paragraph)
                {
                    if (line.Length > 0 && Width(line) + CharWidth(c) > capacity && !NoBreakBefore(c))
                    {
                        int at = BreakPoint(line, c, capacity * 0.25f, out bool midWord);
                        forced |= midWord;
                        lines.Add(line.ToString(0, at));
                        line.Remove(0, at);
                    }
                    line.Append(c);
                }
                lines.Add(line.ToString());
            }
            return lines;
        }

        // line の後ろから折り返せる位置を探す（その位置の字の前で折る。line.Length なら次の字 next の前）。
        // 前の部分が minWidth より短くなるなら探すのをやめて、next の前で折る（midWord＝語の途中で折った）
        static int BreakPoint(StringBuilder line, char next, float minWidth, out bool midWord)
        {
            midWord = false;
            float width = Width(line);
            for (int at = line.Length; at > 0; at--)
            {
                if (at < line.Length) width -= CharWidth(line[at]);
                if (width < minWidth) break;
                char after = at < line.Length ? line[at] : next;
                char beforeBefore = at >= 2 ? line[at - 2] : '\0';
                if (CanBreakBetween(beforeBefore, line[at - 1], after)) return at;
            }
            midWord = true;
            return line.Length;
        }

        static string[] Paragraphs(string text) => text.Replace("\r", "").Split('\n');

        static float CharWidth(char c) => c < 0x2E80 ? 0.55f : 1f;

        static float Width(string text)
        {
            float width = 0f;
            foreach (char c in text) width += CharWidth(c);
            return width;
        }

        static float Width(StringBuilder text)
        {
            float width = 0f;
            for (int i = 0; i < text.Length; i++) width += CharWidth(text[i]);
            return width;
        }

        const string ClosingMarks = "、。，．！？）」』】〉》・：；ー…";
        const string SmallKana = "ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮ";
        const string OpeningMarks = "（「『【〈《";

        static bool NoBreakBefore(char c) => ClosingMarks.IndexOf(c) >= 0 || SmallKana.IndexOf(c) >= 0 || c == '°' || c == '%';

        // 漢字の後の1字のかなで、助詞としてよく使うもの（「足を｜床に」は折れる）
        const string Particles = "をがにへでとはものやか";

        // beforeBefore は before の前の字（なければ '\0'）
        static bool CanBreakBetween(char beforeBefore, char before, char after)
        {
            if (NoBreakBefore(after) || OpeningMarks.IndexOf(before) >= 0) return false;
            if (ClosingMarks.IndexOf(before) >= 0 && before != 'ー' && before != '・') return true;
            if (OpeningMarks.IndexOf(after) >= 0 || before == ' ') return true;
            // 数（「45°」など）の前後：「横へ｜45°｜くらい」
            bool beforeNumber = IsAsciiAlphanumeric(before) || before == '°' || before == '%';
            if (IsHiragana(before) && IsAsciiAlphanumeric(after)) return true;
            if (beforeNumber && (IsHiragana(after) || IsKanji(after) || IsKatakana(after))) return true;
            // 漢字＋送り仮名1字＋漢字は1つの語（「持ち上げる」「振り出す」）なので折らない（2026-12-03）
            if (IsKanji(beforeBefore) && IsHiragana(before) && IsKanji(after) && Particles.IndexOf(before) < 0) return false;
            return IsHiragana(before) && (IsKanji(after) || IsKatakana(after));
        }

        static bool IsAsciiAlphanumeric(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        static bool IsHiragana(char c) => c >= 0x3041 && c <= 0x309F;
        static bool IsKatakana(char c) => c >= 0x30A0 && c <= 0x30FF;
        static bool IsKanji(char c) => (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || c == '々';

        static Camera FindHmdCamera()
        {
            Camera found = null;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.GetComponent<SpectatorCamera>() != null || camera.stereoTargetEye == StereoTargetEyeMask.None || camera.targetTexture != null) continue;
                if (camera.CompareTag("MainCamera")) return camera;
                if (found == null) found = camera;
            }
            return found;
        }

        void Build()
        {
            // 字は板の幅 size.x に resolution.x ピクセルの細かさで描く。高さは折り返したときの上限まで描けるようにしておく
            minHeightPixels = resolution.y;
            maxHeightPixels = Mathf.Max(minHeightPixels, Mathf.Round(maxHeight * resolution.x / Mathf.Max(0.01f, size.x)));
            texture = new RenderTexture(resolution.x, Mathf.RoundToInt(maxHeightPixels), 0, RenderTextureFormat.ARGB32) { name = "HmdNotice" };
            texture.Create();

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "HmdNoticePanel";
            settings.targetTexture = texture;
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.clearColor = true;
            settings.colorClearValue = new Color(0.06f, 0.07f, 0.09f, 1f);
            settings.themeStyleSheet = theme != null ? theme : FindTheme();

            // UIDocument の子に置くと親のパネル（画面）に入ってしまうので、シーンの一番上に置く
            var go = new GameObject("HmdNotice_UI");
            go.SetActive(false);
            documentObject = go;
            document = go.AddComponent<UIDocument>();
            document.panelSettings = settings;
            go.SetActive(true);

            // 文は描いた絵の上の端から、板の高さぶんの枠の真ん中に置く（板には絵の上から板の高さぶんだけを貼る）
            var root = document.rootVisualElement;
            root.style.flexGrow = 1;
            root.style.justifyContent = Justify.FlexStart;
            root.style.alignItems = Align.Stretch;
            root.style.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 1f);
            UIFonts.ApplyJapanese(root);
            label = new Label("");
            label.style.fontSize = fontSize;
            label.style.height = minHeightPixels;
            label.style.flexShrink = 0;
            label.style.color = Color.white;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            // 折り返しは Layout で入れた改行だけにする
            label.style.whiteSpace = WhiteSpace.NoWrap;
            root.Add(label);

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "HmdNotice_Board";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture"));
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            material.mainTexture = texture;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            boardMaterial = material;
            board = quad.transform;
            board.SetParent(transform, false);
            SetBoardHeight(minHeightPixels);
            quad.SetActive(false);
        }

        static ThemeStyleSheet FindTheme()
        {
            foreach (var other in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                if (other.panelSettings != null && other.panelSettings.themeStyleSheet != null) return other.panelSettings.themeStyleSheet;
            return null;
        }
    }
}
