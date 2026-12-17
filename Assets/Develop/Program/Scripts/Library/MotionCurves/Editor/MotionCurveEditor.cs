using System;
using System.IO;
using OverGrind.EditorUI;
using Tone = OverGrind.EditorUI.EditorUi.Tone;
using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>XYZ移動・回転カーブの編集、Mayaインポート、独立プレビューを行います。</summary>
    public sealed class MotionCurveEditor : EditorWindow
    {
        private const string MENU_PATH = "Tools/Animation/Motion Curve Editor";
        private const string SESSION_DRAFT = "MotionCurve.Editor.ReloadDraft";
        private const string LAST_IMPORT_DIR = "MotionCurve.Editor.LastImportDirectory";
        private const float MIN_DURATION = 0.001f;
        private static readonly string[] AXIS_NAMES = { "移動 X", "移動 Y", "移動 Z", "回転 X", "回転 Y", "回転 Z" };
        // 保存済みの対象と、未保存の作業コピー
        [SerializeField] private MotionCurveAsset m_source;
        private MotionCurveAsset m_draft;
        // UI状態
        [SerializeField] private int m_tab;
        [SerializeField] private int m_timeUnit = 2;
        [SerializeField] private int m_axisIndex;
        private int m_keyIndex;
        private Vector2 m_scroll;
        [SerializeField] private bool m_snapFrames = true;
        private bool m_previewSettingsOpen;
        private bool m_curveAdvancedOpen;
        private readonly MotionCurveTimelineEditor m_timeline = new MotionCurveTimelineEditor();
        private bool m_keyFoldout = true;
        // Maya軸対応（個別設定）
        [SerializeField] private MotionCurveImportAxis[] m_positionMapping =
            { MotionCurveImportAxis.X, MotionCurveImportAxis.Y, MotionCurveImportAxis.Z };
        [SerializeField] private MotionCurveImportAxis[] m_rotationMapping =
            { MotionCurveImportAxis.X, MotionCurveImportAxis.Y, MotionCurveImportAxis.Z };
        // プレビュー入力と再生状態
        [SerializeField] private GameObject m_modelSource;
        [SerializeField] private AnimationClip m_clip;
        [SerializeField] private Vector3 m_targetTranslation = new Vector3(0f, 0f, 1f);
        [SerializeField] private Vector3 m_targetEuler;
        [SerializeField] private Vector3 m_positionScale = Vector3.one;
        [SerializeField] private Vector3 m_rotationScale = Vector3.one;
        [SerializeField] private float m_progress;
        [SerializeField] private float m_playSpeed = 1f;
        [SerializeField] private bool m_loop = true;
        [SerializeField] private bool m_follow;
        [SerializeField] private bool m_grid = true;
        [SerializeField] private bool m_path = true;
        private bool m_playing;
        private double m_lastPlayTime;
        // 変更時のみ生成するプレビュー・曲線キャッシュ
        private MotionCurveVisualPreview m_preview;
        private bool m_sourceDirty = true;
        private bool m_pathDirty = true;
        private bool m_poseDirty = true;
        private AnimationCurve m_displayCurve;
        private int m_cachedAxis = -1;
        private float m_cachedTimeScale;
        private float m_rangeMin;
        private float m_rangeMax;
        private bool m_isValid;
        private bool m_validationDirty = true;
        private readonly string[] m_axisErrors = new string[MotionCurveAsset.AXIS_COUNT];
        private readonly Vector2[] m_axisRanges = new Vector2[MotionCurveAsset.AXIS_COUNT];
        private string m_validationError = string.Empty;
        private string m_message = string.Empty;
        private MessageType m_messageType = MessageType.Info;

        /// <summary>ツールウィンドウを開きます。</summary>
        [MenuItem(MENU_PATH)]
        public static void Open()
        {
            var window = GetWindow<MotionCurveEditor>();
            window.titleContent = new GUIContent("Motion Curve");
            window.minSize = new Vector2(900f, 620f);
        }

        /// <summary>Inspectorから指定Assetの編集を開始します。未保存の作業は確認してから切り替えます。</summary>
        public static void OpenAsset(MotionCurveAsset asset)
        {
            if (asset == null) return;
            var window = GetWindow<MotionCurveEditor>();
            if (window.m_source != asset && window.ConfirmDiscard()) window.LoadDraft(asset);
            window.m_tab = 0;
            window.Show();
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Motion Curve");
            minSize = new Vector2(900f, 620f);
            saveChangesMessage = "Motion Curveの編集内容が保存されていません。";
            if (m_positionMapping == null || m_positionMapping.Length != 3) m_positionMapping = NewIdentityMapping();
            if (m_rotationMapping == null || m_rotationMapping.Length != 3) m_rotationMapping = NewIdentityMapping();
            m_axisIndex = Mathf.Clamp(m_axisIndex, 0, 5);
            m_tab = Mathf.Clamp(m_tab, 0, 3);
            m_timeUnit = Mathf.Clamp(m_timeUnit, 0, 2);
            m_draft = MotionCurveEditorUtility.CloneDraft(m_source);
            string checkpoint = SessionState.GetString(SESSION_DRAFT, string.Empty);
            if (!string.IsNullOrEmpty(checkpoint))
            {
                try
                {
                    EditorJsonUtility.FromJsonOverwrite(checkpoint, m_draft);
                    m_draft.hideFlags = HideFlags.HideAndDontSave;
                    hasUnsavedChanges = true;
                    SetMessage("スクリプト再読み込み前の作業コピーを復元しました。", MessageType.Info);
                }
                catch (Exception exception)
                {
                    SetMessage("作業コピーの復元失敗: " + exception.Message, MessageType.Error);
                }
                SessionState.EraseString(SESSION_DRAFT);
            }
            ValidateDraft();
            AssemblyReloadEvents.beforeAssemblyReload += SaveReloadCheckpoint;
            Undo.undoRedoPerformed += HandleUndoRedo;
            EditorApplication.playModeStateChanged += HandlePlayModeChange;
        }

        private void OnLostFocus() => m_timeline.FinishDrag();

        private void OnDisable()
        {
            StopPlayback();
            m_timeline.FinishDrag();
            AssemblyReloadEvents.beforeAssemblyReload -= SaveReloadCheckpoint;
            Undo.undoRedoPerformed -= HandleUndoRedo;
            EditorApplication.playModeStateChanged -= HandlePlayModeChange;
            DisposePreview();
            if (m_draft != null) DestroyImmediate(m_draft);
            m_draft = null;
        }

        /// <summary>データ、編集、読込、検証、マニュアルを分類して描画します。</summary>
        private void OnGUI()
        {
            if (m_draft == null) return;
            EditorUi.Title("Motion Curve Editor", "アニメーションに合わせて移動・回転を調整");
            DrawAssetControls();
            int nextTab = GUILayout.Toolbar(m_tab, new[] { "編集 / プレビュー", "Maya読込", "検証", "マニュアル" });
            if (nextTab != m_tab)
            {
                m_timeline.FinishDrag();
                m_tab = nextTab;
                if (m_tab != 0) StopPlayback();
                m_scroll = Vector2.zero;
            }
            if (!string.IsNullOrEmpty(m_message)) EditorGUILayout.HelpBox(m_message, m_messageType);
            if (!m_isValid) EditorGUILayout.HelpBox(m_validationError, MessageType.Error);

            m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
            try
            {
                switch (m_tab)
                {
                    case 0:
                        DrawEditWorkspace();
                        break;
                    case 1:
                        DrawImportMapping();
                        break;
                    case 2:
                        DrawValidation();
                        break;
                    default:
                        MotionCurveEditorManual.Draw();
                        break;
                }
            }
            finally { EditorGUILayout.EndScrollView(); }
            DrawSaveControls();
        }

        private void DrawEditWorkspace()
        {
            // 幅が狭い場合は縦に並べ、どちらもスクロールできるようにします。
            bool wide = position.width >= 900f;
            if (wide) EditorGUILayout.BeginHorizontal();
            try
            {
                EditorGUILayout.BeginVertical(wide ? GUILayout.Width(position.width * .49f) : GUILayout.ExpandWidth(true));
                try
                {
                    DrawTimingControls();
                    using (EditorUi.Card("カーブ編集 · 6軸", Tone.BASIC)) DrawCurveControls();
                }
                finally { EditorGUILayout.EndVertical(); }
                EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                try { using (EditorUi.Card("動作プレビュー", Tone.REFERENCE)) DrawPreviewControls(); }
                finally { EditorGUILayout.EndVertical(); }
            }
            finally { if (wide) EditorGUILayout.EndHorizontal(); }
        }

        /// <summary>作業コピーの出典と現在の保存状況を常時表示します。</summary>
        private void DrawAssetControls()
        {
            using (EditorUi.Card("操作対象", Tone.REFERENCE))
            {
                EditorGUI.BeginChangeCheck();
                var selected = (MotionCurveAsset)EditorGUILayout.ObjectField(
                    new GUIContent("対象Asset", "保存済みAssetを作業コピーへ読み込みます。"),
                    m_source, typeof(MotionCurveAsset), false);
                if (EditorGUI.EndChangeCheck() && selected != m_source && ConfirmDiscard())
                    LoadDraft(selected);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (EditorUi.Button("新規データ", Tone.BASIC) && ConfirmDiscard())
                    {
                        LoadDraft(null);
                        hasUnsavedChanges = true;
                    }
                    if (EditorUi.Button("Maya JSON読込へ", Tone.DETAIL))
                    { m_tab = 1; StopPlayback(); }
                    if (m_source != null && EditorUi.Button("Projectで表示", Tone.REFERENCE))
                        EditorGUIUtility.PingObject(m_source);
                }
                EditorUi.Note((hasUnsavedChanges ? "未保存の変更あり" : m_source == null ? "新規作業データ" : "保存済み・変更なし") +
                    (string.IsNullOrEmpty(m_draft.SourceLabel) ? "" : "  /  " + m_draft.SourceLabel));
            }
        }

        /// <summary>保存操作を常に画面下部に置きます。</summary>
        private void DrawSaveControls()
        {
            using (EditorUi.Card("保存 / 作業コピー", hasUnsavedChanges ? Tone.WARNING : Tone.SUCCESS))
            {
                if (!m_isValid) EditorUi.Note("保存するには検証タブのエラーを修正してください。");
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!m_isValid))
                    {
                        if (EditorUi.Button("新規Asset保存", Tone.SUCCESS)) TrySave(true);
                        using (new EditorGUI.DisabledScope(m_source == null || !hasUnsavedChanges))
                            if (EditorUi.Button("既存Assetへ適用", Tone.SUCCESS)) TrySave(false);
                    }
                    using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                        if (EditorUi.Button("変更取消", Tone.ERROR) && ConfirmDiscard()) LoadDraft(m_source);
                }
            }
        }

        /// <summary>実Clipの時間と保存用の基準時間を区別して表示します。</summary>
        private void DrawTimingControls()
        {
            using (EditorUi.Card("時間 · フレーム / 秒", Tone.BASIC))
            {
                bool clipTiming = HasClipTiming();
                EditorUi.Note(clipTiming ? "表示・再生基準: 選択中AnimationClip（実時間）" : "表示・再生基準: Assetの基準時間 / FPS");
                float duration = ActiveDuration();
                float fps = ActiveFrameRate();
                EditorGUILayout.LabelField("時間 / FPS / フレーム", $"{duration:0.###} s  /  {fps:0.###} fps  /  {duration * fps:0.###} f");
                EditorGUI.BeginChangeCheck();
                float referenceDuration = EditorGUILayout.DelayedFloatField("Asset基準時間 (s)", m_draft.DurationSeconds);
                float referenceFps = EditorGUILayout.DelayedFloatField("Asset基準FPS", m_draft.FrameRate);
                if (EditorGUI.EndChangeCheck())
                {
                    if (!MotionCurveAxis.IsFinite(referenceDuration) || referenceDuration < MIN_DURATION ||
                        !MotionCurveAxis.IsFinite(referenceFps) || referenceFps <= 0f ||
                        !MotionCurveAxis.IsFinite(referenceDuration * referenceFps))
                        SetMessage("基準時間とFPSは有限の正数にしてください。", MessageType.Error);
                    else
                    {
                        Undo.RecordObject(m_draft, "Motion Curve Timing");
                        m_draft.SetTiming(referenceDuration, referenceFps);
                        MarkChanged();
                    }
                }
                using (new EditorGUI.DisabledScope(!clipTiming))
                    if (EditorUi.Button("選択Clipの時間 / FPSをAssetに反映", Tone.REFERENCE))
                    {
                        Undo.RecordObject(m_draft, "Motion Curve Clip Timing");
                        m_draft.SetTiming(m_clip.length, m_clip.frameRate);
                        MarkChanged();
                    }
                if (clipTiming && (!Mathf.Approximately(m_clip.length, m_draft.DurationSeconds) ||
                    !Mathf.Approximately(m_clip.frameRate, m_draft.FrameRate)))
                    EditorUi.Note("ClipとAssetの基準時間が異なります。表示はClipに合わせ、保存用時間は明示操作で更新します。");
            }
        }

        private void DrawImportMapping()
        {
            using (EditorUi.Card("Maya JSONインポート", Tone.DETAIL))
            {
                EditorUi.Note("読み込む前に各Unity軸に対応するMaya軸と符号を指定してください。FBXの変換は自動推測しません。");
                if (m_positionMapping == null || m_positionMapping.Length != 3) m_positionMapping = NewIdentityMapping();
                if (m_rotationMapping == null || m_rotationMapping.Length != 3) m_rotationMapping = NewIdentityMapping();
                string[] labels = { "X", "Y", "Z" };
                EditorUi.Header("移動 · m", Tone.REFERENCE);
                for (int index = 0; index < 3; ++index)
                    m_positionMapping[index] = (MotionCurveImportAxis)EditorGUILayout.EnumPopup("移動 " + labels[index], m_positionMapping[index]);
                EditorUi.Header("回転 · 度", Tone.DETAIL);
                for (int index = 0; index < 3; ++index)
                    m_rotationMapping[index] = (MotionCurveImportAxis)EditorGUILayout.EnumPopup("回転 " + labels[index], m_rotationMapping[index]);
                if (EditorUi.Button("軸対応を初期化", Tone.NEUTRAL))
                { m_positionMapping = NewIdentityMapping(); m_rotationMapping = NewIdentityMapping(); }
                bool mappingValid = IsMappingValid(m_positionMapping) && IsMappingValid(m_rotationMapping);
                if (!mappingValid) EditorGUILayout.HelpBox("同じ元軸を重複して指定できません。", MessageType.Error);
                using (new EditorGUI.DisabledScope(!mappingValid))
                    if (EditorUi.Button("JSONを読み込む", Tone.REFERENCE, GUILayout.Height(32f)) && ConfirmDiscard())
                        ImportJson();
            }
        }

        private static bool IsMappingValid(MotionCurveImportAxis[] mapping)
        {
            if (mapping == null || mapping.Length != 3) return false;
            int mask = 0;
            foreach (var axis in mapping)
            {
                int value = (int)axis;
                if (value < 0 || value >= 6) return false;
                int bit = 1 << (value % 3);
                if ((mask & bit) != 0) return false;
                mask |= bit;
            }
            return mask == 7;
        }

        private void DrawValidation()
        {
            if (m_validationDirty) RefreshValidationRows();
            using (EditorUi.Card("編集中のカーブ検証", Tone.BASIC))
            {
                EditorUi.Status(m_isValid ? "✓ 保存可能" : "設定エラーあり", m_isValid ? Tone.SUCCESS : Tone.ERROR);
                for (int i = 0; i < MotionCurveAsset.AXIS_COUNT; ++i)
                {
                    string error = m_axisErrors[i];
                    bool valid = string.IsNullOrEmpty(error);
                    EditorGUILayout.LabelField(AXIS_NAMES[i], valid ? "設定済み" : "要修正");
                    if (!valid) EditorGUILayout.HelpBox(error, MessageType.Error);
                    else
                    {
                        float min = m_axisRanges[i].x;
                        float max = m_axisRanges[i].y;
                        if (min < MotionCurveAxis.RECOMMENDED_MIN || max > MotionCurveAxis.RECOMMENDED_MAX)
                            EditorGUILayout.HelpBox($"推奨Y範囲外（推定 {min:0.###}〜{max:0.###}）。値は切り捨てません。", MessageType.Warning);
                    }
                    if (EditorUi.Button(AXIS_NAMES[i] + "を編集", i < 3 ? Tone.REFERENCE : Tone.DETAIL))
                    {
                        m_axisIndex = i;
                        m_keyIndex = 0;
                        m_tab = 0;
                        InvalidateDisplayCurve();
                        return;
                    }
                }
                if (EditorUi.Button("Motion Curveロジックチェックを実行", Tone.BASIC)) MotionCurveCheckEditor.Run();
            }
        }

        /// <summary>検証タブの詳細は変更時だけ再計算します。</summary>
        private void RefreshValidationRows()
        {
            for (int i = 0; i < MotionCurveAsset.AXIS_COUNT; ++i)
            {
                var axis = m_draft.GetAxis(i);
                string error = "軸設定がありません。";
                if (axis != null && axis.TryValidate(out error))
                {
                    MotionCurveEditorUtility.GetEstimatedRange(axis.Curve, out float min, out float max);
                    m_axisRanges[i] = new Vector2(min, max);
                }
                m_axisErrors[i] = error;
            }
            m_validationDirty = false;
        }

        /// <summary>6軸と時間単位を切り替え、直接カーブ・キーを編集します。</summary>
        private void DrawCurveControls()
        {
            int group = GUILayout.Toolbar(m_axisIndex / 3, new[] { "移動 XYZ", "回転 XYZ" });
            if (group != m_axisIndex / 3) { m_timeline.FinishDrag(); m_axisIndex = group * 3 + m_axisIndex % 3; m_keyIndex = 0; InvalidateDisplayCurve(); }
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i = 0; i < 3; ++i)
                {
                    Color previous = GUI.backgroundColor;
                    GUI.backgroundColor = Color.Lerp(Color.white, EditorUi.AxisColor(i), m_axisIndex % 3 == i ? .75f : .3f);
                    if (GUILayout.Button((m_axisIndex % 3 == i ? "✓ " : "") + "XYZ"[i]))
                    { m_timeline.FinishDrag(); m_axisIndex = group * 3 + i; m_keyIndex = 0; InvalidateDisplayCurve(); }
                    GUI.backgroundColor = previous;
                }
            }
            int timeUnit = GUILayout.Toolbar(Mathf.Clamp(m_timeUnit, 0, 2), new[] { "正規化", "秒 (s)", "フレーム (f)" });
            if (timeUnit != m_timeUnit) { m_timeline.FinishDrag(); m_timeUnit = timeUnit; InvalidateDisplayCurve(); }
            m_snapFrames = EditorGUILayout.ToggleLeft("フレーム入力 / フレームモードでスナップ", m_snapFrames);

            var data = m_draft.GetAxis(m_axisIndex);
            if (data == null || data.Curve == null)
            {
                if (GUILayout.Button("軸を初期化"))
                    ChangeAxis(new MotionCurveAxis());
                return;
            }

            EditorGUI.BeginChangeCheck();
            var mode = (MotionCurveAxisMode)EditorGUILayout.EnumPopup("軸の評価方式", data.Mode);
            float amount = EditorGUILayout.DelayedFloatField(
                mode == MotionCurveAxisMode.PROGRESS ? "元の差分 (基準値)" : "往復変位の基準振幅", data.ReferenceAmount);
            if (EditorGUI.EndChangeCheck())
            {
                if (MotionCurveAxis.IsFinite(amount))
                    ChangeAxis(new MotionCurveAxis(data.Curve, mode, amount));
                else SetMessage("基準量は有限値にしてください。", MessageType.Error);
                data = m_draft.GetAxis(m_axisIndex);
            }

            float timeScale = GetTimeScale();
            EnsureDisplayCurve(data, timeScale);
            if (m_displayCurve == null) return;
            EditorUi.Note("キーをドラッグ: 時刻 / Y値を変更。空白をクリック: プレビューをシーク。");
            Rect graphRect = GUILayoutUtility.GetRect(100f, 260f, GUILayout.ExpandWidth(true));
            m_timeline.Draw(graphRect, data, m_axisIndex, timeScale, m_timeUnit == 0 ? "" : GetUnitLabel(),
                ActiveFrameCount(), SnapEnabled(), m_progress, m_rangeMin, m_rangeMax, ref m_keyIndex,
                SeekFromGraph, SelectKeyTime, curve => ChangeAxis(new MotionCurveAxis(curve, data.Mode, data.ReferenceAmount)));
            if (m_displayCurve == null) EnsureDisplayCurve(m_draft.GetAxis(m_axisIndex), timeScale);
            data = m_draft.GetAxis(m_axisIndex);
            EditorUi.Note("接線・補間の詳細編集（クリックしてUnity標準カーブエディタを開く）");
            var ranges = new Rect(0f, Mathf.Min(MotionCurveAxis.RECOMMENDED_MIN, m_rangeMin),
                timeScale, Mathf.Max(MotionCurveAxis.RECOMMENDED_MAX, m_rangeMax) -
                Mathf.Min(MotionCurveAxis.RECOMMENDED_MIN, m_rangeMin));
            EditorGUI.BeginChangeCheck();
            AnimationCurve edited = EditorGUILayout.CurveField(new GUIContent(AXIS_NAMES[m_axisIndex]),
                m_displayCurve, EditorUi.AxisColor(m_axisIndex), ranges, GUILayout.Height(60f));
            if (EditorGUI.EndChangeCheck() && edited != null)
            {
                AnimationCurve normalized = MotionCurveEditorUtility.ScaleTime(edited, 1f / timeScale);
                if (normalized != null)
                {
                    // Popupは表示用カーブだけを編集。Undo登録後に作業コピーへ反映。
                    ChangeAxis(new MotionCurveAxis(normalized, data.Mode, data.ReferenceAmount));
                    m_displayCurve = MotionCurveAxis.CloneCurve(edited);
                    m_cachedAxis = m_axisIndex;
                    m_cachedTimeScale = timeScale;
                    data = m_draft.GetAxis(m_axisIndex);
                    MotionCurveEditorUtility.GetEstimatedRange(data.Curve, out m_rangeMin, out m_rangeMax);
                }
            }
            EditorGUILayout.LabelField($"Y範囲（推定）: {m_rangeMin:0.###} ～ {m_rangeMax:0.###}", EditorStyles.miniLabel);
            if (m_rangeMin < MotionCurveAxis.RECOMMENDED_MIN - 0.0001f ||
                m_rangeMax > MotionCurveAxis.RECOMMENDED_MAX + 0.0001f)
                EditorGUILayout.HelpBox("推奨Y範囲外です。値は無断で丸めません。必要に応じて均一縮尺を選択してください。", MessageType.Warning);
            m_curveAdvancedOpen = EditorGUILayout.Foldout(m_curveAdvancedOpen, "詳細操作・修復", true);
            if (m_curveAdvancedOpen)
            using (new EditorGUILayout.HorizontalScope())
            {
                if (EditorUi.Button("均一縮尺 (-1～2)", Tone.DETAIL))
                {
                    var fitted = MotionCurveEditorUtility.FitRecommendedRange(data, out float divisor);
                    if (fitted != null && fitted.TryValidate(out string _))
                    {
                        ChangeAxis(fitted);
                        SetMessage($"均一縮尺 {divisor:0.###}。実際の変位形状を維持します。", MessageType.Info);
                    }
                    else SetMessage("縮尺調整後の設定が不正です。カーブを確認してください。", MessageType.Error);
                }
                if (EditorUi.Button("端点を補完", Tone.WARNING))
                    ChangeAxis(new MotionCurveAxis(MotionCurveEditorUtility.EnsureEndpoints(data.Curve), data.Mode, data.ReferenceAmount));
                if (EditorUi.Button("初期化", Tone.ERROR) && EditorUtility.DisplayDialog("軸の初期化",
                    AXIS_NAMES[m_axisIndex] + " のカーブを初期化しますか？", "初期化", "キャンセル"))
                    ChangeAxis(new MotionCurveAxis());
            }

            m_keyFoldout = EditorGUILayout.Foldout(m_keyFoldout, "キー編集（数値入力）", true);
            if (m_keyFoldout) DrawKeyControls(m_draft.GetAxis(m_axisIndex), timeScale);
        }

        /// <summary>表示単位で選択キーを編集します。巨大なキーリストを毎フレーム展開しません。</summary>
        private void DrawKeyControls(MotionCurveAxis data, float timeScale)
        {
            if (data?.Curve == null || data.Curve.length == 0) return;
            int keyCount = data.Curve.length;
            m_keyIndex = Mathf.Clamp(m_keyIndex, 0, keyCount - 1);
            m_keyIndex = EditorGUILayout.IntSlider("キー番号", m_keyIndex, 0, keyCount - 1);
            Keyframe key = data.Curve[m_keyIndex];
            bool boundary = m_keyIndex == 0 || m_keyIndex == keyCount - 1;
            EditorUi.Note($"選択キー: {key.time * ActiveFrameCount():0.###}f / {key.time * ActiveDuration():0.###}s");
            EditorGUI.BeginChangeCheck();
            float displayTime = key.time * timeScale;
            using (new EditorGUI.DisabledScope(boundary))
                displayTime = EditorGUILayout.DelayedFloatField("時刻 (" + GetUnitLabel() + ")", displayTime);
            bool timeEdited = EditorGUI.EndChangeCheck();
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.DelayedFloatField("Y値", key.value);
            bool valueEdited = EditorGUI.EndChangeCheck();
            if (timeEdited || valueEdited)
            {
                // Y値だけ変更した場合は元のサブフレーム時刻を維持する。
                float newTime = boundary || !timeEdited ? key.time : MotionCurveTimelineEditor.SnapTime(displayTime / timeScale,
                    ActiveFrameCount(), SnapEnabled());
                if (MotionCurveAxis.IsFinite(displayTime) && MotionCurveAxis.IsFinite(newTime) && MotionCurveAxis.IsFinite(value) &&
                    (boundary || (newTime > data.Curve[m_keyIndex - 1].time && newTime < data.Curve[m_keyIndex + 1].time)))
                {
                    key.time = newTime;
                    key.value = value;
                    var curve = MotionCurveAxis.CloneCurve(data.Curve);
                    int newIndex = curve.MoveKey(m_keyIndex, key);
                    if (newIndex >= 0)
                    {
                        ChangeAxis(new MotionCurveAxis(curve, data.Mode, data.ReferenceAmount));
                        m_keyIndex = newIndex;
                    }
                }
                else SetMessage("時刻は前後キーの間、Y値は有限値にしてください。", MessageType.Warning);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("選択キーへシーク"))
                {
                    StopPlayback();
                    SetProgress(key.time);
                }
                if (GUILayout.Button("再生位置にキー追加"))
                {
                    var curve = MotionCurveAxis.CloneCurve(data.Curve);
                    float time = MotionCurveTimelineEditor.SnapTime(m_progress, ActiveFrameCount(), SnapEnabled());
                    int index = curve.AddKey(time, curve.Evaluate(time));
                    if (index >= 0)
                    {
                        ChangeAxis(new MotionCurveAxis(curve, data.Mode, data.ReferenceAmount));
                        m_keyIndex = index;
                    }
                    else SetMessage("その時刻にキーが存在します。", MessageType.Info);
                }
                using (new EditorGUI.DisabledScope(boundary || keyCount <= 2))
                {
                    if (EditorUi.Button("キー削除", Tone.ERROR) &&
                        EditorUtility.DisplayDialog("キー削除", "選択キーを作業コピーから削除しますか？", "削除", "キャンセル"))
                    {
                        var curve = MotionCurveAxis.CloneCurve(data.Curve);
                        curve.RemoveKey(m_keyIndex);
                        ChangeAxis(new MotionCurveAxis(curve, data.Mode, data.ReferenceAmount));
                        m_keyIndex = Mathf.Max(0, m_keyIndex - 1);
                    }
                }
            }
        }

        /// <summary>実モデルプレビューの入力、再生、カメラ表示を描画します。</summary>
        private void DrawPreviewControls()
        {
            EditorUi.Header("モデルとAnimationClip", Tone.REFERENCE);
            EditorGUI.BeginChangeCheck();
            m_modelSource = (GameObject)EditorGUILayout.ObjectField("モデルルート", m_modelSource, typeof(GameObject), true);
            m_clip = (AnimationClip)EditorGUILayout.ObjectField("Animation Clip", m_clip, typeof(AnimationClip), false);
            if (EditorGUI.EndChangeCheck())
            {
                m_sourceDirty = true; m_pathDirty = true; m_poseDirty = true;
                InvalidateDisplayCurve();
                Repaint();
            }
            if (m_clip == null) EditorUi.Note("AnimationClipを指定すると実際のフレーム・秒で調整できます。");

            m_previewSettingsOpen = EditorGUILayout.Foldout(m_previewSettingsOpen, "目標変位 / 往復倍率", true);
            if (m_previewSettingsOpen)
            {
                EditorGUI.BeginChangeCheck();
                var translation = EditorGUILayout.Vector3Field("移動差分 (m)", m_targetTranslation);
                var euler = EditorGUILayout.Vector3Field("回転差分 (deg)", m_targetEuler);
                var positionScale = EditorGUILayout.Vector3Field("移動往復倍率", m_positionScale);
                var rotationScale = EditorGUILayout.Vector3Field("回転往復倍率", m_rotationScale);
                if (EditorGUI.EndChangeCheck())
                {
                    if (MotionCurveEvaluator.IsFinite(translation) && MotionCurveEvaluator.IsFinite(euler) &&
                        MotionCurveEvaluator.IsFinite(positionScale) && MotionCurveEvaluator.IsFinite(rotationScale))
                    {
                        m_targetTranslation = translation; m_targetEuler = euler;
                        m_positionScale = positionScale; m_rotationScale = rotationScale;
                        m_pathDirty = true; m_poseDirty = true;
                    }
                }
                using (new EditorGUI.DisabledScope(!m_isValid))
                    if (EditorUi.Button("元データの基準移動 / 回転量を適用", Tone.REFERENCE)) ApplyReferenceAmounts();
            }
            EditorUi.Note($"目標移動 {m_targetTranslation:F2} m  /  回転 {m_targetEuler:F1}°");

            float timeScale = GetTimeScale();
            using (new EditorGUI.DisabledScope(!m_isValid))
            {
                EditorGUI.BeginChangeCheck();
                float displayed = EditorGUILayout.Slider("再生位置 (" + GetUnitLabel() + ")", m_progress * timeScale, 0f, timeScale);
                if (EditorGUI.EndChangeCheck())
                {
                    StopPlayback();
                    SetProgress(MotionCurveTimelineEditor.SnapTime(displayed / timeScale, ActiveFrameCount(), SnapEnabled()));
                }
                EditorGUI.BeginChangeCheck();
                float frame = EditorGUILayout.DelayedFloatField("現在フレーム (f)", m_progress * ActiveFrameCount());
                if (EditorGUI.EndChangeCheck() && MotionCurveAxis.IsFinite(frame))
                { StopPlayback(); SetProgress(MotionCurveTimelineEditor.SnapTime(frame / ActiveFrameCount(), ActiveFrameCount(), m_snapFrames)); }
                EditorGUI.BeginChangeCheck();
                float seconds = EditorGUILayout.DelayedFloatField("現在時間 (s)", m_progress * ActiveDuration());
                if (EditorGUI.EndChangeCheck() && MotionCurveAxis.IsFinite(seconds))
                { StopPlayback(); SetProgress(seconds / ActiveDuration()); }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (EditorUi.Button(m_playing ? "一時停止" : "再生", Tone.SUCCESS))
                    {
                        if (m_playing) StopPlayback();
                        else StartPlayback();
                    }
                    if (GUILayout.Button("停止 / 先頭")) { StopPlayback(); SetProgress(0f); }
                    if (GUILayout.Button("◀ 1f")) StepFrame(-1);
                    if (GUILayout.Button("1f ▶")) StepFrame(1);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                m_loop = EditorGUILayout.ToggleLeft("ループ", m_loop, GUILayout.Width(76f));
                m_playSpeed = EditorGUILayout.Slider("再生倍率", m_playSpeed, 0.1f, 3f);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                m_follow = EditorGUILayout.ToggleLeft("カメラ追従", m_follow);
                m_grid = EditorGUILayout.ToggleLeft("グリッド", m_grid);
                m_path = EditorGUILayout.ToggleLeft("軌跡", m_path);
                if (GUILayout.Button("視点リセット", GUILayout.Width(88f))) m_preview?.ResetCamera();
            }

            Rect rect = GUILayoutUtility.GetRect(100f, Mathf.Clamp(position.height * .47f, 260f, 580f), GUILayout.ExpandWidth(true));
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorGUI.HelpBox(rect, "Play Mode中はEditorプレビューを停止します。", MessageType.Info);
                return;
            }
            if (!m_isValid)
            {
                EditorGUI.HelpBox(rect, "不正なカーブを修正するとプレビューできます。", MessageType.Warning);
                return;
            }
            try
            {
                if (m_preview == null) { m_preview = new MotionCurveVisualPreview(); m_sourceDirty = true; }
                if (m_sourceDirty)
                {
                    m_preview.SetSource(m_modelSource, m_clip);
                    m_sourceDirty = false; m_pathDirty = true; m_poseDirty = true;
                }
                if (m_pathDirty)
                {
                    m_preview.UpdatePath(m_draft, m_targetTranslation, m_targetEuler, m_positionScale, m_rotationScale);
                    m_pathDirty = false;
                }
                if (m_poseDirty)
                {
                    m_preview.Sample(m_draft, m_targetTranslation, m_targetEuler, m_positionScale, m_rotationScale, m_progress);
                    m_poseDirty = false;
                }
                m_preview.Draw(rect, m_follow, m_grid, m_path);
                if (GUI.changed) Repaint();
                if (!string.IsNullOrEmpty(m_preview.Warning))
                    EditorGUILayout.HelpBox(m_preview.Warning, MessageType.Warning);
                EditorGUILayout.LabelField($"座標 {m_preview.CurrentPose.position:F3}  /  Euler {m_preview.CurrentPose.rotation.eulerAngles:F1}", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField($"正規化 {m_progress:F3} | {m_progress * ActiveDuration():F3}s | {m_progress * ActiveFrameCount():F2}f", EditorStyles.miniLabel);
            }
            catch (Exception exception)
            {
                StopPlayback();
                EditorGUI.HelpBox(rect, "プレビュー失敗: " + exception.Message, MessageType.Error);
            }
        }

        /// <summary>表示用カーブを単位・軸変更時のみ生成します。</summary>
        private void EnsureDisplayCurve(MotionCurveAxis data, float timeScale)
        {
            if (m_displayCurve != null && m_cachedAxis == m_axisIndex && m_cachedTimeScale == timeScale)
                return;
            m_displayCurve = MotionCurveEditorUtility.ScaleTime(data.Curve, timeScale);
            m_cachedAxis = m_axisIndex;
            m_cachedTimeScale = timeScale;
            MotionCurveEditorUtility.GetEstimatedRange(data.Curve, out m_rangeMin, out m_rangeMax);
        }

        /// <summary>有効なClipがある場合は実際の再生時間・FPSを使用します。</summary>
        private bool HasClipTiming() => m_clip != null && MotionCurveAxis.IsFinite(m_clip.length) &&
            m_clip.length >= MIN_DURATION && MotionCurveAxis.IsFinite(m_clip.frameRate) && m_clip.frameRate > 0f;

        private float ActiveDuration()
        {
            float value = HasClipTiming() ? m_clip.length : m_draft.DurationSeconds;
            return MotionCurveAxis.IsFinite(value) && value >= MIN_DURATION ? value : 1f;
        }

        private float ActiveFrameRate()
        {
            float value = HasClipTiming() ? m_clip.frameRate : m_draft.FrameRate;
            return MotionCurveAxis.IsFinite(value) && value > 0f ? value : 60f;
        }

        private float ActiveFrameCount()
        {
            float value = ActiveDuration() * ActiveFrameRate();
            return MotionCurveAxis.IsFinite(value) && value > 0f ? value : 1f;
        }

        private float GetTimeScale()
        {
            float scale = m_timeUnit == 1 ? ActiveDuration() : m_timeUnit == 2 ? ActiveFrameCount() : 1f;
            return MotionCurveAxis.IsFinite(scale) && scale >= 0.000001f ? scale : 1f;
        }

        private string GetUnitLabel() => m_timeUnit == 1 ? "s" : m_timeUnit == 2 ? "f" : "0〜1";
        private bool SnapEnabled() => m_timeUnit == 2 && m_snapFrames;

        private void SeekFromGraph(float time) { StopPlayback(); SetProgress(time); }
        private void SelectKeyTime(float time) { if (!m_playing) SetProgress(time); }

        private void ChangeAxis(MotionCurveAxis data)
        {
            Undo.RecordObject(m_draft, "Edit Motion Curve Axis");
            m_draft.SetAxis(m_axisIndex, data);
            MarkChanged();
        }

        private void MarkChanged()
        {
            hasUnsavedChanges = true;
            ValidateDraft();
            InvalidateDisplayCurve();
            m_pathDirty = true;
            m_poseDirty = true;
            Repaint();
        }

        private void ValidateDraft()
        {
            m_validationDirty = true;
            m_isValid = m_draft != null && m_draft.TryValidate(out m_validationError);
            if (!m_isValid) StopPlayback();
        }

        private void InvalidateDisplayCurve() { m_displayCurve = null; m_cachedAxis = -1; }

        private void ApplyReferenceAmounts()
        {
            if (!m_isValid) return;
            m_targetTranslation = m_draft.ReferenceTranslation;
            m_targetEuler = m_draft.ReferenceEuler;
            m_pathDirty = true; m_poseDirty = true;
        }

        private void SetProgress(float progress)
        {
            m_progress = Mathf.Clamp01(progress);
            m_poseDirty = true;
            Repaint();
        }

        private void StepFrame(int direction)
        {
            StopPlayback();
            float frameCount = ActiveFrameCount();
            float currentFrame = m_progress * frameCount;
            float nextFrame = direction > 0 ? Mathf.Floor(currentFrame + 0.00001f) + 1f :
                Mathf.Ceil(currentFrame - 0.00001f) - 1f;
            SetProgress(nextFrame / frameCount);
        }

        private void StartPlayback()
        {
            if (!m_isValid || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (m_progress >= 1f) SetProgress(0f);
            StopPlayback();
            m_playing = true;
            m_lastPlayTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += TickPlayback;
        }

        private void StopPlayback()
        {
            m_playing = false;
            EditorApplication.update -= TickPlayback;
        }

        /// <summary>再生時だけ更新し、シーク/一時停止時には更新登録を解除します。</summary>
        private void TickPlayback()
        {
            if (!m_playing || !m_isValid || EditorApplication.isPlayingOrWillChangePlaymode)
            { StopPlayback(); return; }
            double now = EditorApplication.timeSinceStartup;
            float next = m_progress + (float)(now - m_lastPlayTime) * m_playSpeed / ActiveDuration();
            m_lastPlayTime = now;
            if (next >= 1f)
            {
                // Loopでも終端を1フレーム表示してから次の周回へ進めます。
                if (m_loop) SetProgress(m_progress >= 1f ? 0f : 1f);
                else { SetProgress(1f); StopPlayback(); }
            }
            else SetProgress(next);
        }

        private void HandleUndoRedo()
        {
            if (m_draft == null) return;
            MarkChanged();
        }

        private void HandlePlayModeChange(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                StopPlayback();
                DisposePreview();
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                m_sourceDirty = true;
                Repaint();
            }
        }

        private void DisposePreview()
        {
            m_preview?.Dispose();
            m_preview = null;
            m_sourceDirty = true;
        }

        private void SaveReloadCheckpoint()
        {
            if (m_draft != null && hasUnsavedChanges)
                SessionState.SetString(SESSION_DRAFT, EditorJsonUtility.ToJson(m_draft));
        }

        private bool ConfirmDiscard()
        {
            return !hasUnsavedChanges || EditorUtility.DisplayDialog("未保存の変更",
                "現在の作業コピーを破棄して続けますか？（保存済みAssetは変更しません）", "続ける", "キャンセル");
        }

        private void LoadDraft(MotionCurveAsset source)
        {
            StopPlayback();
            if (m_draft != null) DestroyImmediate(m_draft);
            m_source = source;
            m_draft = MotionCurveEditorUtility.CloneDraft(source);
            hasUnsavedChanges = false;
            ValidateDraft();
            if (source != null && m_isValid) ApplyReferenceAmounts();
            m_progress = 0f; m_keyIndex = 0;
            InvalidateDisplayCurve();
            m_pathDirty = true; m_poseDirty = true;
        }

        private void ImportJson()
        {
            string path = EditorUtility.OpenFilePanel("Maya Motion Curve JSON", EditorPrefs.GetString(LAST_IMPORT_DIR, ""), "json");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string json = File.ReadAllText(path);
                if (!MotionCurveJsonImporter.TryImport(json, m_positionMapping, m_rotationMapping, out var imported, out string warning))
                {
                    SetMessage(warning, MessageType.Error);
                    return;
                }
                StopPlayback();
                if (m_draft != null) DestroyImmediate(m_draft);
                m_source = null;
                m_draft = imported;
                m_progress = 0f;
                m_keyIndex = 0;
                MarkChanged();
                ApplyReferenceAmounts();
                EditorPrefs.SetString(LAST_IMPORT_DIR, Path.GetDirectoryName(path));
                SetMessage(warning, warning.StartsWith("6軸") ? MessageType.Info : MessageType.Warning);
                m_tab = 0;
            }
            catch (Exception exception)
            {
                SetMessage("JSON読込失敗: " + exception.Message, MessageType.Error);
            }
        }

        /// <summary>作業コピーを保存します。既存Assetの適用には明示確認を要求します。</summary>
        private bool TrySave(bool saveNew)
        {
            if (!m_isValid) { SetMessage(m_validationError, MessageType.Error); return false; }
            try
            {
                if (saveNew || m_source == null)
                {
                    string path = EditorUtility.SaveFilePanelInProject("MotionCurve Asset保存", "MotionCurve", "asset", "保存先を指定");
                    if (string.IsNullOrEmpty(path)) return false;
                    if (AssetDatabase.LoadMainAssetAtPath(path) != null || File.Exists(path))
                    {
                        SetMessage("既存Assetを上書きできません。別名を指定してください。", MessageType.Error);
                        return false;
                    }
                    var asset = MotionCurveEditorUtility.CloneDraft(m_draft);
                    asset.hideFlags = HideFlags.None;
                    AssetDatabase.CreateAsset(asset, path);
                    AssetDatabase.SaveAssetIfDirty(asset);
                    m_source = asset;
                    EditorGUIUtility.PingObject(asset);
                }
                else
                {
                    if (!EditorUtility.DisplayDialog("既存Assetへ適用", AssetDatabase.GetAssetPath(m_source) +
                        "\n作業コピーの内容で変更します。Undo可能です。", "適用", "キャンセル")) return false;
                    MotionCurveEditorUtility.ApplyDraft(m_draft, m_source);
                }
                hasUnsavedChanges = false;
                SetMessage("Assetを保存しました。", MessageType.Info);
                return true;
            }
            catch (Exception exception)
            {
                SetMessage("保存失敗: " + exception.Message, MessageType.Error);
                return false;
            }
        }

        /// <summary>未保存編集のあるウィンドウを閉じる際の保存処理です。</summary>
        public override void SaveChanges()
        {
            if (TrySave(m_source == null)) base.SaveChanges();
        }

        /// <summary>閉じる際に作業コピーを破棄します。</summary>
        public override void DiscardChanges()
        {
            LoadDraft(m_source);
            base.DiscardChanges();
        }

        private void SetMessage(string message, MessageType type)
        {
            m_message = message;
            m_messageType = type;
            Repaint();
        }

        private static MotionCurveImportAxis[] NewIdentityMapping() =>
            new[] { MotionCurveImportAxis.X, MotionCurveImportAxis.Y, MotionCurveImportAxis.Z };
    }
}
