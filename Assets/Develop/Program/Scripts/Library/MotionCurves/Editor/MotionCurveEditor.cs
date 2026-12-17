using System;
using System.IO;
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
        private static readonly Color[] AXIS_COLORS =
        {
            new Color(0.95f, 0.32f, 0.34f), new Color(0.30f, 0.80f, 0.39f), new Color(0.29f, 0.61f, 1f)
        };

        // 保存済みの対象と、未保存の作業コピー
        [SerializeField] private MotionCurveAsset m_source;
        private MotionCurveAsset m_draft;
        // UI状態
        [SerializeField] private int m_tab;
        [SerializeField] private int m_timeUnit = 2;
        [SerializeField] private int m_axisIndex;
        private int m_keyIndex;
        private Vector2 m_scroll;
        private bool m_mappingFoldout;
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
        private string m_validationError = string.Empty;
        private string m_message = string.Empty;
        private MessageType m_messageType = MessageType.Info;

        /// <summary>ツールウィンドウを開きます。</summary>
        [MenuItem(MENU_PATH)]
        public static void Open()
        {
            var window = GetWindow<MotionCurveEditor>();
            window.titleContent = new GUIContent("Motion Curve");
            window.minSize = new Vector2(650f, 520f);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Motion Curve");
            minSize = new Vector2(650f, 520f);
            saveChangesMessage = "Motion Curveの編集内容が保存されていません。";
            if (m_positionMapping == null || m_positionMapping.Length != 3) m_positionMapping = NewIdentityMapping();
            if (m_rotationMapping == null || m_rotationMapping.Length != 3) m_rotationMapping = NewIdentityMapping();
            m_axisIndex = Mathf.Clamp(m_axisIndex, 0, 5);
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

        private void OnDisable()
        {
            StopPlayback();
            AssemblyReloadEvents.beforeAssemblyReload -= SaveReloadCheckpoint;
            Undo.undoRedoPerformed -= HandleUndoRedo;
            EditorApplication.playModeStateChanged -= HandlePlayModeChange;
            DisposePreview();
            if (m_draft != null) DestroyImmediate(m_draft);
            m_draft = null;
        }

        private void OnGUI()
        {
            if (m_draft == null) return;
            m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
            try
            {
                EditorGUILayout.LabelField("Motion Curve Editor", EditorStyles.boldLabel);
                m_tab = GUILayout.Toolbar(m_tab, new[] { "カーブ編集 / プレビュー", "マニュアル" });
                if (m_tab == 1)
                {
                    StopPlayback();
                    MotionCurveEditorManual.Draw();
                    return;
                }
                DrawAssetControls();
                EditorGUILayout.Space(5f);
                DrawImportMapping();
                if (!string.IsNullOrEmpty(m_message))
                    EditorGUILayout.HelpBox(m_message, m_messageType);
                if (!m_isValid)
                    EditorGUILayout.HelpBox(m_validationError, MessageType.Error);

                bool wide = position.width >= 980f;
                if (wide) EditorGUILayout.BeginHorizontal();
                try
                {
                    EditorGUILayout.BeginVertical(wide ? GUILayout.Width(position.width * 0.43f) : GUILayout.ExpandWidth(true));
                    try { DrawCurveControls(); }
                    finally { EditorGUILayout.EndVertical(); }

                    EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    try { DrawPreviewControls(); }
                    finally { EditorGUILayout.EndVertical(); }
                }
                finally
                {
                    if (wide) EditorGUILayout.EndHorizontal();
                }
            }
            finally
            {
                EditorGUILayout.EndScrollView();
            }
        }

        /// <summary>作業コピー、保存、JSON読み込み操作を表示します。</summary>
        private void DrawAssetControls()
        {
            EditorGUILayout.LabelField("データ", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var selected = (MotionCurveAsset)EditorGUILayout.ObjectField(
                new GUIContent("対象Asset", "既存のMotionCurveアセットを作業コピーへ読み込みます。"),
                m_source, typeof(MotionCurveAsset), false);
            if (EditorGUI.EndChangeCheck() && selected != m_source && ConfirmDiscard())
                LoadDraft(selected);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("新規データ") && ConfirmDiscard())
                {
                    LoadDraft(null);
                    hasUnsavedChanges = true;
                }
                if (GUILayout.Button("Maya JSON読込") && ConfirmDiscard())
                    ImportJson();
                using (new EditorGUI.DisabledScope(!m_isValid))
                {
                    if (GUILayout.Button("新規Asset保存")) TrySave(true);
                    using (new EditorGUI.DisabledScope(m_source == null || !hasUnsavedChanges))
                        if (GUILayout.Button("既存Assetへ適用")) TrySave(false);
                }
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                    if (GUILayout.Button("変更取消") && ConfirmDiscard()) LoadDraft(m_source);
            }
            EditorGUILayout.LabelField("状態", hasUnsavedChanges ? "未保存の作業コピー" : "保存済み / 変更なし");
            if (!string.IsNullOrEmpty(m_draft.SourceLabel))
                EditorGUILayout.LabelField(m_draft.SourceLabel, EditorStyles.wordWrappedMiniLabel);

            EditorGUI.BeginChangeCheck();
            float duration = EditorGUILayout.DelayedFloatField("基準時間 (秒)", m_draft.DurationSeconds);
            float fps = EditorGUILayout.DelayedFloatField("基準FPS", m_draft.FrameRate);
            if (EditorGUI.EndChangeCheck())
            {
                if (!MotionCurveAxis.IsFinite(duration) || duration < MIN_DURATION ||
                    !MotionCurveAxis.IsFinite(fps) || fps <= 0)
                    SetMessage("基準時間とFPSは有限の正数にしてください。", MessageType.Error);
                else
                {
                    Undo.RecordObject(m_draft, "Motion Curve Timing");
                    m_draft.SetTiming(duration, fps);
                    MarkChanged();
                }
            }
            using (new EditorGUI.DisabledScope(m_clip == null || m_clip.length < MIN_DURATION))
            {
                if (GUILayout.Button("選択Clipから基準時間 / FPSを取得"))
                {
                    Undo.RecordObject(m_draft, "Motion Curve Clip Timing");
                    m_draft.SetTiming(m_clip.length, m_clip.frameRate);
                    MarkChanged();
                }
            }
        }

        private void DrawImportMapping()
        {
            m_mappingFoldout = EditorGUILayout.Foldout(m_mappingFoldout, "Maya XYZ対応（読み込み前に設定）", true);
            if (!m_mappingFoldout) return;
            EditorGUILayout.HelpBox("移動はm、回転は度へ変換。Unity側各軸に割り当てるMaya軸と符号を指定します。FBXの座標変換は自動推測しません。", MessageType.Info);
            if (m_positionMapping == null || m_positionMapping.Length != 3) m_positionMapping = NewIdentityMapping();
            if (m_rotationMapping == null || m_rotationMapping.Length != 3) m_rotationMapping = NewIdentityMapping();
            string[] labels = { "X", "Y", "Z" };
            for (int index = 0; index < 3; ++index)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    m_positionMapping[index] = (MotionCurveImportAxis)EditorGUILayout.EnumPopup("移動 " + labels[index], m_positionMapping[index]);
                    m_rotationMapping[index] = (MotionCurveImportAxis)EditorGUILayout.EnumPopup("回転 " + labels[index], m_rotationMapping[index]);
                }
            }
            if (GUILayout.Button("軸対応を初期化"))
            {
                m_positionMapping = NewIdentityMapping();
                m_rotationMapping = NewIdentityMapping();
            }
        }

        /// <summary>6軸と時間単位を切り替え、直接カーブ・キーを編集します。</summary>
        private void DrawCurveControls()
        {
            EditorGUILayout.LabelField("カーブ編集", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                int axis = GUILayout.SelectionGrid(Mathf.Clamp(m_axisIndex, 0, 5), AXIS_NAMES, 3);
                if (axis != m_axisIndex) { m_axisIndex = axis; m_keyIndex = 0; InvalidateDisplayCurve(); }
            }
            int timeUnit = GUILayout.Toolbar(Mathf.Clamp(m_timeUnit, 0, 2), new[] { "正規化", "秒", "フレーム" });
            if (timeUnit != m_timeUnit) { m_timeUnit = timeUnit; InvalidateDisplayCurve(); }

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
            EditorGUILayout.LabelField("クリックしてカーブを直接編集", EditorStyles.miniLabel);
            var ranges = new Rect(0f, Mathf.Min(MotionCurveAxis.RECOMMENDED_MIN, m_rangeMin),
                timeScale, Mathf.Max(MotionCurveAxis.RECOMMENDED_MAX, m_rangeMax) -
                Mathf.Min(MotionCurveAxis.RECOMMENDED_MIN, m_rangeMin));
            EditorGUI.BeginChangeCheck();
            AnimationCurve edited = EditorGUILayout.CurveField(new GUIContent(AXIS_NAMES[m_axisIndex]),
                m_displayCurve, AXIS_COLORS[m_axisIndex % 3], ranges, GUILayout.Height(108f));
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
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("均一縮尺 (-1～2)"))
                {
                    var fitted = MotionCurveEditorUtility.FitRecommendedRange(data, out float divisor);
                    if (fitted != null && fitted.TryValidate(out string _))
                    {
                        ChangeAxis(fitted);
                        SetMessage($"均一縮尺 {divisor:0.###}。実際の変位形状を維持します。", MessageType.Info);
                    }
                    else SetMessage("縮尺調整後の設定が不正です。カーブを確認してください。", MessageType.Error);
                }
                if (GUILayout.Button("端点0 / 1を補完"))
                    ChangeAxis(new MotionCurveAxis(MotionCurveEditorUtility.EnsureEndpoints(data.Curve), data.Mode, data.ReferenceAmount));
                if (GUILayout.Button("初期化") && EditorUtility.DisplayDialog("軸の初期化",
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
            EditorGUI.BeginChangeCheck();
            float displayTime = key.time * timeScale;
            using (new EditorGUI.DisabledScope(boundary))
                displayTime = EditorGUILayout.DelayedFloatField("時刻 (" + GetUnitLabel() + ")", displayTime);
            float value = EditorGUILayout.DelayedFloatField("Y値", key.value);
            if (EditorGUI.EndChangeCheck())
            {
                float newTime = displayTime / timeScale;
                if (MotionCurveAxis.IsFinite(newTime) && MotionCurveAxis.IsFinite(value) &&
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
                    int index = curve.AddKey(m_progress, curve.Evaluate(m_progress));
                    if (index >= 0)
                    {
                        ChangeAxis(new MotionCurveAxis(curve, data.Mode, data.ReferenceAmount));
                        m_keyIndex = index;
                    }
                    else SetMessage("その時刻にキーが存在します。", MessageType.Info);
                }
                using (new EditorGUI.DisabledScope(boundary || keyCount <= 2))
                {
                    if (GUILayout.Button("キー削除") &&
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
            EditorGUILayout.LabelField("動作プレビュー", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            m_modelSource = (GameObject)EditorGUILayout.ObjectField("モデルルート", m_modelSource, typeof(GameObject), true);
            m_clip = (AnimationClip)EditorGUILayout.ObjectField("Animation Clip", m_clip, typeof(AnimationClip), false);
            if (EditorGUI.EndChangeCheck()) { m_sourceDirty = true; m_pathDirty = true; m_poseDirty = true; }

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
                if (GUILayout.Button("元データの基準移動 / 回転量を適用")) ApplyReferenceAmounts();

            float timeScale = GetTimeScale();
            using (new EditorGUI.DisabledScope(!m_isValid))
            {
                EditorGUI.BeginChangeCheck();
                float displayed = EditorGUILayout.Slider("再生位置 (" + GetUnitLabel() + ")", m_progress * timeScale, 0f, timeScale);
                if (EditorGUI.EndChangeCheck())
                {
                    StopPlayback();
                    SetProgress(displayed / timeScale);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(m_playing ? "一時停止" : "再生"))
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

            Rect rect = GUILayoutUtility.GetRect(100f, 320f, GUILayout.ExpandWidth(true));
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
                EditorGUILayout.LabelField($"正規化 {m_progress:F3} | {m_progress * m_draft.DurationSeconds:F3}s | {m_progress * m_draft.DurationSeconds * m_draft.FrameRate:F2}f", EditorStyles.miniLabel);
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
            if (m_displayCurve != null && m_cachedAxis == m_axisIndex && Mathf.Approximately(m_cachedTimeScale, timeScale))
                return;
            m_displayCurve = MotionCurveEditorUtility.ScaleTime(data.Curve, timeScale);
            m_cachedAxis = m_axisIndex;
            m_cachedTimeScale = timeScale;
            MotionCurveEditorUtility.GetEstimatedRange(data.Curve, out m_rangeMin, out m_rangeMax);
        }

        private float GetTimeScale()
        {
            float scale = m_timeUnit == 1 ? m_draft.DurationSeconds :
                m_timeUnit == 2 ? m_draft.DurationSeconds * m_draft.FrameRate : 1f;
            return MotionCurveAxis.IsFinite(scale) && scale >= 0.000001f ? scale : 1f;
        }

        private string GetUnitLabel() => m_timeUnit == 1 ? "秒" : m_timeUnit == 2 ? "f" : "0〜1";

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
            float frameCount = m_draft.DurationSeconds * m_draft.FrameRate;
            if (frameCount > 0) SetProgress(m_progress + direction / frameCount);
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
            float next = m_progress + (float)(now - m_lastPlayTime) * m_playSpeed / m_draft.DurationSeconds;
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
