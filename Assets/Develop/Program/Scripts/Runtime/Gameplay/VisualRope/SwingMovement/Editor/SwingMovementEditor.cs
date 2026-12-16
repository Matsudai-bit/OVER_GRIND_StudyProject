// SwingMovementEditor.cs
// Unity 6.3 / Clipとルート軌道のSceneViewプレビュー
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>ボスの既存Clipと振り子移動を同じ時刻でプレビューします。</summary>
public sealed class SwingMovementEditor : EditorWindow
{
    private const int PATH_SAMPLES = 96;
    private const float MARKER_SCALE = 0.08f;
    private const float MIN_PLAY_SPEED = 0.1f;
    private const float MAX_PLAY_SPEED = 2f;
    // 履歴再計算はClipの60Hzサンプリングを基本とし、Editorの停止を防ぐため上限を設ける。
    private const float HISTORY_SAMPLE_INTERVAL = 1f / 60f;
    private const int MAX_HISTORY_SAMPLES = 240;
    private const float MAX_HISTORY_STEP = 0.1f;
    private static readonly string[] TABS = { "シーン設定", "カーブ調整" };
    private static readonly string[] TIME_MODES = { "正規化", "フレーム", "秒" };
    private static readonly string[] DESTINATION_TOOLS = { "移動", "回転" };

    // シーン参照。プレビュー中は参照の差し替えを禁止し、Destinationの姿勢のみ変更可能。
    [SerializeField] private SwingMovementParameterAsset m_parameters;
    [SerializeField] private Transform m_bossRoot;
    [SerializeField] private Transform m_modelRoot;
    [SerializeField] private Transform m_swingPivot;
    [SerializeField] private Transform m_anchor;
    [SerializeField] private Transform m_destination;
    [SerializeField] private Transform m_ropeAttachment;
    [SerializeField] private RopeController m_rope;
    [SerializeField] private float m_manualMaxDistance = 21f;
    [SerializeField] private Vector3 m_preferredAxis = Vector3.forward;
    // 表示・再生設定
    [SerializeField] private int m_tab;
    [SerializeField] private int m_timeMode = 1;
    [SerializeField] private bool m_loop;
    [SerializeField] private bool m_drawPath = true;
    // 実行時と共通のXPBDをEditModeでプレビューする。
    [SerializeField] private bool m_drawRope = true;
    // Editorの軌道生成だけで最大距離制約を無視する。実行時の設定には影響しない。
    [SerializeField] private bool m_allowOverlengthPreview = true;
    // SceneViewにDestination専用ハンドルを表示するかどうか。
    [SerializeField] private bool m_drawDestinationHandle = true;
    // 0：移動、1：回転。
    [SerializeField] private int m_destinationTool;
    [SerializeField] private float m_playSpeed = 1f;
    private Vector2 m_scroll;
    private float m_progress;
    private bool m_playing;
    private double m_lastTime;
    private string m_error;
    // プレビュー開始時の固定データと専用AnimationModeロック
    private AnimationModeDriver m_driver;
    private AnimationClip m_rootClip;
    private AnimationClip m_sampledClip;
    private SwingMovementPlan m_plan;
    private Vector3 m_anchorPosition;
    private float m_maxDistance;
    // プレビュー開始時の姿勢と計算用Pivot。再生中の姿勢から再取得しない。
    private Pose m_startPose;
    private Vector3 m_startPivot;
    // 最後に検証したDestinationの世界姿勢（到達不能な場合も保持）。
    private Pose m_lastDestinationPose;
    // 軌道生成失敗による待機理由。通常のサンプリングエラーとは分離する。
    private string m_destinationError;
    private bool m_lastPlanParametersValid;
    private Editor m_assetEditor;
    // 一時描画と物理履歴。実行時のRopeControllerとは別インスタンス。
    private readonly RopePreviewEditor m_ropePreview = new RopePreviewEditor();
    private float m_lastRopeTime = -1f;
    private bool m_refreshPreview;
    private bool m_resetRopePreview;
    private int m_lastParameterDirtyCount;
    private int m_lastRopeDirtyCount;
    private RopeParameterAsset m_lastRopeParameters;
    private float m_lastRestLength;
    private string m_ropeNotice;

    [MenuItem("Tools/Rope/Swing Movement Editor")]
    private static void OpenWindow() => Open(null);

    /// <summary>指定された設定アセットの調整ウィンドウを開きます。</summary>
    /// <param name="parameters">調整対象。nullの場合は現在の選択を維持します。</param>
    public static void Open(SwingMovementParameterAsset parameters)
    {
        SwingMovementEditor window = GetWindow<SwingMovementEditor>("Swing Movement");
        window.minSize = new Vector2(420f, 610f);
        if (parameters != null && window.m_parameters != parameters)
        {
            window.StopPreview();
            window.m_parameters = parameters;
        }
        window.Show();
    }

    private bool IsPreviewing => m_driver != null && AnimationMode.InAnimationMode(m_driver);

    private void OnEnable()
    {
        EditorApplication.update += UpdatePlayback;
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorSceneManager.sceneSaving += OnSceneSaving;
        EditorSceneManager.sceneClosing += OnSceneClosing;
        AssemblyReloadEvents.beforeAssemblyReload += StopPreview;
        SceneView.duringSceneGui += DrawScene;
    }

    private void OnDisable()
    {
        StopPreview();
        EditorApplication.update -= UpdatePlayback;
        Undo.undoRedoPerformed -= OnUndoRedo;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneClosing -= OnSceneClosing;
        AssemblyReloadEvents.beforeAssemblyReload -= StopPreview;
        SceneView.duringSceneGui -= DrawScene;
        if (m_assetEditor != null) DestroyImmediate(m_assetEditor);
    }

    private void OnUndoRedo() { if (IsPreviewing) m_refreshPreview = true; }
    private void OnPlayModeChanged(PlayModeStateChange state) => StopPreview();
    private void OnSceneSaving(Scene scene, string path) => StopPreview();
    private void OnSceneClosing(Scene scene, bool removingScene) => StopPreview();

    private void OnGUI()
    {
        EditorGUILayout.LabelField("SWING MOVEMENT / CLIP SYNC", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Clip全体の時間を共有して移動・姿勢を確認", EditorStyles.miniLabel);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("EditMode専用のプレビューです。", MessageType.Info);
            return;
        }
        DrawPlayback();
        if (!string.IsNullOrEmpty(m_error)) EditorGUILayout.HelpBox(m_error, MessageType.Warning);
        if (IsPreviewing && !string.IsNullOrEmpty(m_destinationError))
            EditorGUILayout.HelpBox(m_destinationError, MessageType.Error);
        m_tab = GUILayout.Toolbar(m_tab, TABS);
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        if (m_tab == 0) DrawSceneSettings();
        else DrawAssetSettings();
        EditorGUILayout.EndScrollView();
    }

    /// <summary>シーン参照と軌道の到達可能性を表示します。</summary>
    private void DrawSceneSettings()
    {
        using (new EditorGUI.DisabledScope(IsPreviewing))
        {
            m_parameters = (SwingMovementParameterAsset)EditorGUILayout.ObjectField("移動設定", m_parameters, typeof(SwingMovementParameterAsset), false);
            m_bossRoot = DrawTransform("Boss Root", m_bossRoot);
            m_modelRoot = DrawTransform("Model Root / Animator", m_modelRoot);
            m_swingPivot = DrawTransform("Swing Pivot", m_swingPivot);
            m_anchor = DrawTransform("Anchor", m_anchor);
            m_destination = DrawTransform("Destination / Root姿勢", m_destination);
            m_ropeAttachment = DrawTransform("実際の紐接続点（任意）", m_ropeAttachment);
            m_rope = (RopeController)EditorGUILayout.ObjectField("Rope Controller（任意）", m_rope, typeof(RopeController), true);
            if (m_rope == null || m_rope.Parameters == null) m_manualMaxDistance = Mathf.Max(0f, EditorGUILayout.FloatField("最大接続距離 (m)", m_manualMaxDistance));
            m_preferredAxis = EditorGUILayout.Vector3Field("退化時の回転軸（世界）", m_preferredAxis);
        }
        DrawDestinationSettings();
        m_drawPath = EditorGUILayout.Toggle("SceneViewに軌道を表示", m_drawPath);
        if (m_rope != null && m_rope.Anchor != null && m_rope.Anchor != m_anchor)
            EditorGUILayout.HelpBox("RopeControllerとEditorのAnchorが異なります。プレビューではEditor側のAnchorを使用します。", MessageType.Warning);
        if (m_ropeAttachment != null && m_rope != null && m_rope.Attachment != null && m_ropeAttachment != m_rope.Attachment)
            EditorGUILayout.HelpBox("実際の紐接続点がRopeControllerの設定と異なります。プレビューではEditor側の指定を優先します。", MessageType.Warning);
        EditorGUILayout.HelpBox("Destinationは着地時のBossRootの座標・回転です。SwingPivotはBossRoot直下などの非アニメーション点を設定します。", MessageType.Info);
        if (!IsPreviewing && !TryBuildPlan(out _, out _, out _, out string reason))
            EditorGUILayout.HelpBox(reason, MessageType.Warning);
        SceneView.RepaintAll();
    }

    /// <summary>プレビュー中も変更可能なDestinationの位置・回転を表示します。</summary>
    private void DrawDestinationSettings()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("目的地のライブ調整", EditorStyles.boldLabel);
        if (!CanEditDestination())
        {
            EditorGUILayout.HelpBox("BossRoot・Anchorから独立したシーン上のDestinationを設定してください。", MessageType.Info);
            return;
        }

        // 世界座標で操作することで、親Transformが存在していても着地姿勢を直接指定できる。
        EditorGUI.BeginChangeCheck();
        Vector3 position = EditorGUILayout.Vector3Field("位置（World）", m_destination.position);
        if (EditorGUI.EndChangeCheck())
            ApplyDestinationPose(position, m_destination.rotation);

        EditorGUI.BeginChangeCheck();
        Vector3 euler = EditorGUILayout.Vector3Field("回転（World / 度）", m_destination.eulerAngles);
        if (EditorGUI.EndChangeCheck())
            ApplyDestinationPose(m_destination.position, Quaternion.Euler(euler));

        m_drawDestinationHandle = EditorGUILayout.Toggle("SceneView操作ハンドル", m_drawDestinationHandle);
        using (new EditorGUI.DisabledScope(!m_drawDestinationHandle))
            m_destinationTool = GUILayout.Toolbar(m_destinationTool, DESTINATION_TOOLS);
        EditorGUILayout.HelpBox("再生・一時停止中も目的地を移動できます。プレビュー中は専用ハンドル、またはHierarchyでDestinationを選択して通常の移動・回転ツールを使用してください。調整したDestinationは終了後も保持されます。", MessageType.Info);
    }

    /// <summary>目的地がプレビュー対象と独立しているか確認します。</summary>
    private bool CanEditDestination()
    {
        return m_destination != null && m_bossRoot != null && m_anchor != null &&
            !EditorUtility.IsPersistent(m_destination) && m_destination.gameObject.scene.IsValid() &&
            m_destination.gameObject.scene.isLoaded &&
            !m_destination.IsChildOf(m_bossRoot) && !m_bossRoot.IsChildOf(m_destination) &&
            m_destination != m_anchor && !m_anchor.IsChildOf(m_destination);
    }

    /// <summary>Undo対応で目的地の世界姿勢を変更します。ボスの姿勢は直接変更しません。</summary>
    private void ApplyDestinationPose(Vector3 position, Quaternion rotation)
    {
        if (!CanEditDestination()) return;
        if (m_destination.position.Equals(position) && m_destination.rotation.Equals(rotation)) return;
        Undo.RecordObject(m_destination, "Adjust Swing Destination");
        m_destination.SetPositionAndRotation(position, rotation);
        PrefabUtility.RecordPrefabInstancePropertyModifications(m_destination);
        EditorSceneManager.MarkSceneDirty(m_destination.gameObject.scene);
        // 軌道更新はEditorApplication.updateで実施し、SceneViewのGUI処理と分離する。
        SceneView.RepaintAll();
        Repaint();
    }

    private static Transform DrawTransform(string label, Transform value)
        => (Transform)EditorGUILayout.ObjectField(label, value, typeof(Transform), true);

    /// <summary>アセットの専用Inspectorをウィンドウ内にも表示します。</summary>
    private void DrawAssetSettings()
    {
        if (m_parameters == null)
        {
            EditorGUILayout.HelpBox("シーン設定で移動設定アセットを選択してください。", MessageType.Info);
            return;
        }
        Editor.CreateCachedEditor(m_parameters, typeof(SwingMovementParameterAssetEditor), ref m_assetEditor);
        if (m_assetEditor is SwingMovementParameterAssetEditor editor &&
            editor.DrawForPreview(m_timeMode, m_progress, IsPreviewing, SeekProgress))
        {
            // カーブ編集操作で再生を停止せず、次のEditor更新で現在時刻に反映する。
            m_refreshPreview = true;
            m_resetRopePreview = true;
            SceneView.RepaintAll();
        }
    }

    /// <summary>明示的なシークは停止し、選択時刻で紐の初期形状を再生成します。</summary>
    private void SeekProgress(float progress)
    {
        m_playing = false;
        m_progress = Mathf.Clamp01(progress);
        m_ropeNotice = string.Empty;
        m_resetRopePreview = true;
        if (IsPreviewing) SamplePose();
        Repaint();
    }

    /// <summary>実際の描画接続点を選択します。</summary>
    private Transform GetPreviewAttachment()
    {
        if (m_ropeAttachment != null) return m_ropeAttachment;
        if (m_rope != null && m_rope.Attachment != null) return m_rope.Attachment;
        return m_swingPivot;
    }

    /// <summary>カーブ調整タブからも利用できるローププレビュー設定です。</summary>
    private void DrawRopePlayback()
    {
        EditorGUI.BeginChangeCheck();
        m_drawRope = EditorGUILayout.ToggleLeft("紐を描画（XPBD）", m_drawRope);
        if (EditorGUI.EndChangeCheck())
        {
            m_ropePreview.Dispose();
            m_resetRopePreview = true;
            if (IsPreviewing && m_drawRope) SamplePose();
            SceneView.RepaintAll();
        }
        if (!m_drawRope) return;
        if (m_rope == null || m_rope.Parameters == null)
        {
            EditorGUILayout.HelpBox("XPBD描画にはRopeControllerとRopeParameterAssetが必要です。未設定時は接続線のみ表示します。", MessageType.Info);
            return;
        }
        if (!IsPreviewing) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField($"描画長 {m_ropePreview.RenderedLength:0.##} m / 自然長 {m_rope.RestLength:0.##} m", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(m_plan == null || GetPreviewAttachment() == null))
                if (GUILayout.Button("紐の履歴再計算", GUILayout.Width(105f))) RecalculateRopeHistory();
        }
        if (!m_ropePreview.HasRenderer && m_plan != null)
            EditorGUILayout.LabelField("マテリアルなし：物理中心線で表示", EditorStyles.miniLabel);
        if (!string.IsNullOrEmpty(m_ropeNotice)) EditorGUILayout.LabelField(m_ropeNotice, EditorStyles.wordWrappedMiniLabel);
    }

    /// <summary>再生・停止・時間のスクラブを表示します。</summary>
    private void DrawPlayback()
    {
        float duration = m_parameters != null ? m_parameters.Duration : 0f;
        float frames = m_parameters != null ? m_parameters.EndFrame : 0f;
        EditorGUILayout.LabelField($"{m_progress * duration:0.000} / {duration:0.000} s    |    {m_progress * frames:0.##} / {frames:0.##} F");
        m_timeMode = GUILayout.Toolbar(m_timeMode, TIME_MODES);
        float scale = m_timeMode == 1 ? frames : m_timeMode == 2 ? duration : 1f;
        using (new EditorGUI.DisabledScope(scale <= 0f || duration <= 0f))
        {
            EditorGUI.BeginChangeCheck();
            float time = EditorGUILayout.Slider("再生位置", m_progress * scale, 0f, Mathf.Max(scale, 0.001f));
            if (EditorGUI.EndChangeCheck())
            {
                if (m_timeMode == 1) time = Mathf.Round(time);
                SeekProgress(scale > 0f ? time / scale : 0f);
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(IsPreviewing))
                if (GUILayout.Button("プレビュー開始")) StartPreview();
            using (new EditorGUI.DisabledScope(!IsPreviewing))
            {
                if (GUILayout.Button(m_playing ? "一時停止" : "再生"))
                {
                    if (m_playing) m_playing = false;
                    else
                    {
                        if (m_progress >= 1f) { m_progress = 0f; m_resetRopePreview = true; }
                        m_lastTime = EditorApplication.timeSinceStartup;
                        m_playing = true;
                        SamplePose();
                    }
                }
                if (GUILayout.Button("終了・復元")) StopPreview();
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(frames <= 0f))
            {
                if (GUILayout.Button("◀ 1F")) StepFrame(-1);
                if (GUILayout.Button("1F ▶")) StepFrame(1);
                if (GUILayout.Button("先頭")) SeekProgress(0f);
            }
            m_loop = GUILayout.Toggle(m_loop, "ループ", GUILayout.Width(75f));
        }
        m_playSpeed = EditorGUILayout.Slider("再生速度", m_playSpeed, MIN_PLAY_SPEED, MAX_PLAY_SPEED);
        DrawLengthPreviewSettings();
        DrawRopePlayback();
        Transform attachment = GetPreviewAttachment();
        if (IsPreviewing && attachment != null)
        {
            float distance = Vector3.Distance(m_anchorPosition, attachment.position);
            EditorGUILayout.LabelField("実際の紐接続距離", $"{distance:0.###} / {m_maxDistance:0.###} m");
            if (!RopeLengthConstraint.IsReachable(m_anchorPosition, attachment.position, m_maxDistance))
            {
                float shortage = Mathf.Max(0f, distance - m_maxDistance);
                string notice = m_drawRope && m_rope != null && m_rope.Parameters != null
                    ? "XPBD描画は超過中のみ直線表示に切り替わります。"
                    : "接続点と軌道を調整してください。";
                EditorGUILayout.HelpBox($"実接続点の最大長超過：{shortage:0.###} m。" + notice,
                    MessageType.Warning);
            }
        }
    }

    /// <summary>長さ制約のプレビュー設定と、開始・着地時の距離を表示します。</summary>
    private void DrawLengthPreviewSettings()
    {
        EditorGUI.BeginChangeCheck();
        m_allowOverlengthPreview = EditorGUILayout.ToggleLeft("長さ不足でもプレビューする", m_allowOverlengthPreview);
        if (EditorGUI.EndChangeCheck())
        {
            // 再生時刻は維持し、次回のEditor更新で軌道を再生成する。
            m_refreshPreview = true;
            m_resetRopePreview = true;
            SceneView.RepaintAll();
        }

        if (m_allowOverlengthPreview)
            EditorGUILayout.LabelField("Editorのみ距離制約を解除（実行時の最大長は維持）", EditorStyles.wordWrappedMiniLabel);

        if (m_anchor == null || m_swingPivot == null || !CanEditDestination()) return;
        Vector3 anchor = IsPreviewing ? m_anchorPosition : m_anchor.position;
        Pose start = IsPreviewing ? m_startPose : new Pose(m_bossRoot.position, m_bossRoot.rotation);
        Vector3 startPivot = IsPreviewing ? m_startPivot : m_swingPivot.position;
        Pose destination = new Pose(m_destination.position, m_destination.rotation);
        float maxDistance = IsPreviewing ? m_maxDistance : GetConfiguredMaxDistance();
        Vector3 targetPivot = CalculateDestinationPivot(start, startPivot, destination);
        float startDistance = Vector3.Distance(anchor, startPivot);
        float targetDistance = Vector3.Distance(anchor, targetPivot);
        EditorGUILayout.LabelField("開始 / 着地 Pivot距離", $"{startDistance:0.##} / {targetDistance:0.##} m");
        EditorGUILayout.LabelField("設定上の最大接続距離", $"{maxDistance:0.##} m");
        if (!RopeLengthConstraint.IsReachable(anchor, startPivot, maxDistance) ||
            !RopeLengthConstraint.IsReachable(anchor, targetPivot, maxDistance))
        {
            float shortage = Mathf.Max(0f, Mathf.Max(startDistance, targetDistance) - maxDistance);
            EditorGUILayout.HelpBox($"移動計算用Pivotの最大長超過：{shortage:0.###} m。" +
                (m_allowOverlengthPreview ? "制約を無視して再生します。" : "長さ不足を許可するか、開始・着地位置または紐長を調整してください。"),
                MessageType.Warning);
        }
    }

    /// <summary>実際のロープ設定から最大接続距離を取得します。</summary>
    private float GetConfiguredMaxDistance()
        => m_rope != null && m_rope.Parameters != null ? m_rope.MaxDistance : m_manualMaxDistance;

    /// <summary>Editorの軌道生成にだけ渡す距離上限を取得します。</summary>
    /// <param name="maxDistance">設定上の最大接続距離（m）。</param>
    /// <returns>長さ不足を許可する場合は正の無限大。それ以外は設定値。</returns>
    private float GetPreviewPlanMaxDistance(float maxDistance)
        => m_allowOverlengthPreview ? float.PositiveInfinity : maxDistance;

    /// <summary>開始時の固定オフセットから着地時のPivotを求めます。</summary>
    private static Vector3 CalculateDestinationPivot(Pose start, Vector3 startPivot, Pose destination)
    {
        // SwingMovementPlanと同じ座標変換を使用する。
        Vector3 offset = Quaternion.Inverse(start.rotation) * (startPivot - start.position);
        return destination.position + destination.rotation * offset;
    }

    private void StepFrame(int direction)
    {
        float frames = m_parameters != null ? m_parameters.EndFrame : 0f;
        if (frames <= 0f) return;
        m_playing = false;
        float frame = m_progress * frames;
        const float frameTolerance = 0.0001f;
        float nextFrame = direction > 0 ? Mathf.Floor(frame + frameTolerance) + 1f : Mathf.Ceil(frame - frameTolerance) - 1f;
        SeekProgress(nextFrame / frames);
    }

    /// <summary>固定アンカー・開始姿勢・目的姿勢から軌道を作成します。</summary>
    private bool TryBuildPlan(out SwingMovementPlan plan, out Vector3 anchor, out float maxDistance, out string reason)
    {
        plan = null;
        anchor = Vector3.zero;
        maxDistance = 0f;
        if (m_parameters == null) { reason = "移動設定アセットが必要です。"; return false; }
        if (!m_parameters.TryValidate(out reason)) return false;
        if (m_bossRoot == null || m_modelRoot == null || m_swingPivot == null || m_anchor == null || m_destination == null)
        { reason = "BossRoot・ModelRoot・SwingPivot・Anchor・Destinationを設定してください。"; return false; }
        // シーンのオブジェクトのみ許容し、アセットや自己参照を避ける。
        if (EditorUtility.IsPersistent(m_bossRoot) || !m_bossRoot.gameObject.scene.IsValid() || !m_bossRoot.gameObject.scene.isLoaded ||
            !m_modelRoot.IsChildOf(m_bossRoot) || m_modelRoot == m_bossRoot ||
            !m_swingPivot.IsChildOf(m_bossRoot) || m_swingPivot.IsChildOf(m_modelRoot) ||
            m_anchor.IsChildOf(m_bossRoot) || !CanEditDestination())
        { reason = "ModelRootはBossRootの子、SwingPivotはModelRootの外、AnchorとDestinationはBossRootの外に配置してください。DestinationをBossRoot・Anchorの親またはAnchor自身にしないでください。"; return false; }
        if (m_bossRoot.GetComponent<Animator>() != null || m_bossRoot.GetComponent<Animation>() != null)
        { reason = "BossRootにAnimator/Animationを置かず、ModelRoot側に配置してください。"; return false; }
        Animator animator = m_modelRoot.GetComponent<Animator>();
        if (animator != null && animator.runtimeAnimatorController == null)
        { reason = "ModelRootのAnimatorにControllerを設定してください（サンプリングの安全対策）。"; return false; }
        anchor = m_anchor.position;
        maxDistance = GetConfiguredMaxDistance();
        Pose start = new Pose(m_bossRoot.position, m_bossRoot.rotation);
        Pose destination = new Pose(m_destination.position, m_destination.rotation);
        if (!SwingMovementPlan.TryCreate(m_parameters, anchor, start, destination, m_swingPivot.position,
            GetPreviewPlanMaxDistance(maxDistance), m_preferredAxis, out plan))
        {
            reason = m_allowOverlengthPreview
                ? "軌道を生成できません。SwingPivotとAnchorが同一位置でないか、カーブ設定を確認してください。"
                : "軌道を生成できません。開始・着地時のSwingPivotが最大距離内か、Anchorと同一位置でないか確認してください。";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    /// <summary>専用AnimationModeを開始し、開始姿勢を保持します。</summary>
    private void StartPreview()
    {
        if (AnimationMode.InAnimationMode())
        { m_error = "Animationウィンドウなどのプレビューを先に終了してください。"; return; }
        if (!TryBuildPlan(out m_plan, out m_anchorPosition, out m_maxDistance, out m_error)) return;
        // AnimationModeで姿勢を上書きする前に、軌道の起点を固定する。
        m_startPose = new Pose(m_bossRoot.position, m_bossRoot.rotation);
        m_startPivot = m_swingPivot.position;
        m_lastDestinationPose = new Pose(m_destination.position, m_destination.rotation);
        m_destinationError = string.Empty;
        m_lastPlanParametersValid = true;
        m_lastParameterDirtyCount = EditorUtility.GetDirtyCount(m_parameters);
        CacheRopeSettings();
        m_resetRopePreview = true;
        m_refreshPreview = false;
        try
        {
            m_driver = CreateInstance<AnimationModeDriver>();
            m_driver.hideFlags = HideFlags.HideAndDontSave;
            m_rootClip = new AnimationClip { hideFlags = HideFlags.HideAndDontSave };
            m_sampledClip = m_parameters.AnimationClip;
            AnimationMode.StartAnimationMode(m_driver);
            if (!IsPreviewing) { m_error = "AnimationModeを開始できませんでした。"; StopPreview(); return; }
            SamplePose();
        }
        catch (Exception exception)
        {
            m_error = exception.Message;
            StopPreview();
        }
    }

    /// <summary>Destinationの変化を検出し、開始時の姿勢を基準に軌道を再生成します。</summary>
    /// <param name="force">目的地が同一でも再生成するかどうか。</param>
    /// <returns>true：再生成を試行しました。false：変更はありません。</returns>
    private bool RefreshDestinationPlan(bool force = false)
    {
        if (!CanEditDestination()) return false;
        Pose destination = new Pose(m_destination.position, m_destination.rotation);
        // 無効なカーブを修正したときは、目的地が同じでも再生成する。
        bool parametersValid = m_parameters != null && m_parameters.TryValidate(out _);
        bool validityChanged = parametersValid != m_lastPlanParametersValid;
        m_lastPlanParametersValid = parametersValid;
        if (!force && !validityChanged && destination.position.Equals(m_lastDestinationPose.position) &&
            destination.rotation.Equals(m_lastDestinationPose.rotation)) return false;

        m_lastDestinationPose = destination;
        m_resetRopePreview = true;
        // 開始時の固定データを利用する。再生中のBossRootを起点にすると軌道が崩れる。
        if (SwingMovementPlan.TryCreate(m_parameters, m_anchorPosition, m_startPose,
            destination, m_startPivot, GetPreviewPlanMaxDistance(m_maxDistance), m_preferredAxis, out SwingMovementPlan plan))
        {
            m_plan = plan;
            m_destinationError = string.Empty;
        }
        else
        {
            m_plan = null;
            m_destinationError = (m_allowOverlengthPreview
                ? "軌道を生成できません。SwingPivotとAnchorの重複、カーブ設定を確認してください。"
                : "軌道を生成できません。最大接続距離・カーブ設定を確認してください。") +
                "再生時刻は待機し、設定の修正後に再開します。";
        }
        SceneView.RepaintAll();
        Repaint();
        return true;
    }

    /// <summary>Clipとルート姿勢を同一の正規化時刻でサンプリングします。</summary>
    private void SamplePose()
    {
        if (!IsPreviewing) return;
        if (m_parameters == null || m_parameters.AnimationClip != m_sampledClip || m_bossRoot == null || m_modelRoot == null)
        { m_error = "参照が変更されました。プレビューを再開始してください。"; StopPreview(); return; }
        if (!CanEditDestination())
        { m_error = "Destinationの参照またはHierarchyが無効になりました。"; StopPreview(); return; }
        RefreshDestinationPlan();
        if (m_plan == null) return;
        try
        {
            SampleModelPose(m_progress);
            UpdateRopePreview(m_progress, true);
            m_error = string.Empty;
            SceneView.RepaintAll();
            Repaint();
        }
        catch (Exception exception)
        {
            m_error = "プレビュー失敗: " + exception.Message;
            StopPreview();
        }
    }

    /// <summary>指定したClip時刻でルートとモデルをサンプリングします。</summary>
    private void SampleModelPose(float progress)
    {
        Pose pose = m_plan.Evaluate(progress);
        // ルートも一時Clipとしてサンプリングし、AnimationModeの復元対象にする。
        Transform parent = m_bossRoot.parent;
        Vector3 localPosition = parent != null ? parent.InverseTransformPoint(pose.position) : pose.position;
        Quaternion localRotation = parent != null ? Quaternion.Inverse(parent.rotation) * pose.rotation : pose.rotation;
        SetRootCurve("m_LocalPosition.x", localPosition.x);
        SetRootCurve("m_LocalPosition.y", localPosition.y);
        SetRootCurve("m_LocalPosition.z", localPosition.z);
        SetRootCurve("m_LocalRotation.x", localRotation.x);
        SetRootCurve("m_LocalRotation.y", localRotation.y);
        SetRootCurve("m_LocalRotation.z", localRotation.z);
        SetRootCurve("m_LocalRotation.w", localRotation.w);
        AnimationMode.BeginSampling();
        try
        {
            AnimationMode.SampleAnimationClip(m_bossRoot.gameObject, m_rootClip, 0f);
            AnimationMode.SampleAnimationClip(m_modelRoot.gameObject, m_sampledClip, progress * m_sampledClip.length);
        }
        finally { AnimationMode.EndSampling(); }
    }

    /// <summary>アニメーション後の実接続点を使って独立したXPBDを更新します。</summary>
    private void UpdateRopePreview(float progress, bool draw)
    {
        Transform attachment = GetPreviewAttachment();
        if (!m_drawRope || m_rope == null || m_rope.Parameters == null || attachment == null) return;
        float clipTime = progress * m_sampledClip.length;
        float deltaTime = m_lastRopeTime >= 0f ? clipTime - m_lastRopeTime : 0f;
        if (m_resetRopePreview || deltaTime < 0f || m_lastRopeTime < 0f)
        {
            m_ropeNotice = string.Empty;
            // シーク・ループ・軌道の編集で旧軌道の慣性を持ち越さない。
            m_ropePreview.ResetSimulation();
            deltaTime = 0f;
            m_resetRopePreview = false;
        }
        m_ropePreview.Update(m_anchorPosition, attachment.position, m_rope, deltaTime, draw);
        m_lastRopeTime = clipTime;
    }

    /// <summary>Clip先頭から現在時刻まで物理履歴を再計算します。</summary>
    private void RecalculateRopeHistory()
    {
        if (!IsPreviewing || !m_drawRope || m_plan == null || m_rope == null || m_rope.Parameters == null) return;
        m_playing = false;
        float targetTime = m_progress * m_sampledClip.length;
        int steps = Mathf.Clamp(Mathf.CeilToInt(targetTime / HISTORY_SAMPLE_INTERVAL), 1, MAX_HISTORY_SAMPLES);
        // 非常に長いClipでは停止時間を抑え、初期たわみに戻す。
        if (targetTime / steps > MAX_HISTORY_STEP)
        {
            m_resetRopePreview = true;
            SamplePose();
            m_ropeNotice = "履歴が長いため現在フレームの初期形状を表示しています。";
            return;
        }
        try
        {
            m_resetRopePreview = true;
            for (int i = 0; i <= steps; i++)
            {
                float progress = m_progress * i / steps;
                SampleModelPose(progress);
                UpdateRopePreview(progress, i == steps);
            }
            m_ropeNotice = "先頭からの履歴を再計算しました。";
            SceneView.RepaintAll();
            Repaint();
        }
        catch (Exception exception)
        {
            m_error = "紐プレビュー失敗: " + exception.Message;
            StopPreview();
        }
    }

    /// <summary>ロープ設定の変更検出用に現在値を保存します。</summary>
    private void CacheRopeSettings()
    {
        m_lastRopeParameters = m_rope != null ? m_rope.Parameters : null;
        m_lastRopeDirtyCount = m_lastRopeParameters != null ? EditorUtility.GetDirtyCount(m_lastRopeParameters) : 0;
        m_lastRestLength = m_rope != null ? m_rope.RestLength : 0f;
    }

    /// <summary>アセットの変更やUndoを検知し、停止中も軌道と紐を更新します。</summary>
    private bool CheckParameterChanges()
    {
        int dirtyCount = EditorUtility.GetDirtyCount(m_parameters);
        RopeParameterAsset ropeParameters = m_rope != null ? m_rope.Parameters : null;
        int ropeDirty = ropeParameters != null ? EditorUtility.GetDirtyCount(ropeParameters) : 0;
        float restLength = m_rope != null ? m_rope.RestLength : 0f;
        bool ropeChanged = ropeParameters != m_lastRopeParameters || ropeDirty != m_lastRopeDirtyCount || !Mathf.Approximately(restLength, m_lastRestLength);
        bool changed = m_refreshPreview || dirtyCount != m_lastParameterDirtyCount || ropeChanged;
        if (!changed) return false;
        m_refreshPreview = false;
        m_lastParameterDirtyCount = dirtyCount;
        if (ropeChanged)
        {
            m_maxDistance = GetConfiguredMaxDistance();
            m_ropePreview.Dispose();
        }
        CacheRopeSettings();
        m_resetRopePreview = true;
        m_ropeNotice = string.Empty;
        return true;
    }

    private void SetRootCurve(string property, float value)
    {
        EditorCurveBinding binding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform), property);
        AnimationUtility.SetEditorCurve(m_rootClip, binding, AnimationCurve.Constant(0f, 1f, value));
    }

    /// <summary>再生中の時刻更新と、停止中も含めた目的地のライブ更新を行います。</summary>
    private void UpdatePlayback()
    {
        if (m_driver == null) return;
        if (!IsPreviewing) { StopPreview(); return; }
        if (m_parameters == null || m_parameters.AnimationClip != m_sampledClip || m_bossRoot == null || m_modelRoot == null)
        { m_error = "参照が変更されました。プレビューを再開始してください。"; StopPreview(); return; }
        if (!CanEditDestination())
        { m_error = "Destinationの参照またはHierarchyが無効になりました。"; StopPreview(); return; }
        bool wasWaiting = m_plan == null;
        bool parametersChanged = CheckParameterChanges();
        bool destinationChanged = RefreshDestinationPlan(parametersChanged);
        // 一時停止中も現在の時刻のまま、新しい軌道で姿勢を再計算する。
        if (!m_playing)
        {
            if (destinationChanged && m_plan != null) SamplePose();
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        float delta = (float)Math.Max(0d, now - m_lastTime);
        m_lastTime = now;
        // 軌道が無効な間は時刻を進めない。復帰時に経過時間をまとめて加算しない。
        if (m_plan == null) return;
        if (wasWaiting)
        {
            SamplePose();
            return;
        }
        if (m_sampledClip == null || m_sampledClip.length <= 0f) { StopPreview(); return; }
        m_progress += delta * m_playSpeed / m_sampledClip.length;
        if (m_progress >= 1f)
        {
            if (m_loop) { m_progress = Mathf.Repeat(m_progress, 1f); m_resetRopePreview = true; }
            else { m_progress = 1f; m_playing = false; }
        }
        SamplePose();
    }

    /// <summary>所有するAnimationModeだけを終了して元の姿勢へ戻します。</summary>
    private void StopPreview()
    {
        m_playing = false;
        m_ropePreview.Dispose();
        m_lastRopeTime = -1f;
        m_ropeNotice = string.Empty;
        m_refreshPreview = false;
        m_resetRopePreview = true;
        if (IsPreviewing) AnimationMode.StopAnimationMode(m_driver);
        if (m_rootClip != null) DestroyImmediate(m_rootClip);
        if (m_driver != null) DestroyImmediate(m_driver);
        m_driver = null;
        m_rootClip = null;
        m_sampledClip = null;
        m_plan = null;
        m_destinationError = string.Empty;
        SceneView.RepaintAll();
        Repaint();
    }

    /// <summary>未選択のDestinationをSceneViewで直接操作するハンドルを表示します。</summary>
    private void DrawDestinationHandle()
    {
        if (!m_drawDestinationHandle || !CanEditDestination()) return;
        // Destinationを選択している場合は、Unity標準のTransformツールを使用する。
        if (Selection.activeTransform != m_destination)
        {
            // HandlesはLayout・MouseDragなどでも呼び出す必要があるため、Repaint限定にしない。
            EditorGUI.BeginChangeCheck();
            Vector3 position = m_destination.position;
            Quaternion rotation = m_destination.rotation;
            if (m_destinationTool == 0)
                position = Handles.PositionHandle(position, Quaternion.identity);
            else
                rotation = Handles.RotationHandle(rotation, position);
            if (EditorGUI.EndChangeCheck()) ApplyDestinationPose(position, rotation);
        }
        if (Event.current.type != EventType.Repaint) return;
        Color previous = Handles.color;
        Pose destination = new Pose(m_destination.position, m_destination.rotation);
        Vector3 targetPivot = CalculateDestinationPivot(m_startPose, m_startPivot, destination);
        bool exceedsMaxDistance = !RopeLengthConstraint.IsReachable(m_anchorPosition, targetPivot, m_maxDistance);
        Handles.color = exceedsMaxDistance || !string.IsNullOrEmpty(m_destinationError) ? Color.red : Color.magenta;
        Vector3 target = m_destination.position;
        Handles.SphereHandleCap(0, target, Quaternion.identity,
            HandleUtility.GetHandleSize(target) * MARKER_SCALE, EventType.Repaint);
        Handles.Label(target, exceedsMaxDistance ? "Destination（最大長超過）" : "Destination");
        Handles.color = previous;
    }

    /// <summary>SceneViewに操作ハンドルと移動軌道を表示します。</summary>
    private void DrawScene(SceneView view)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (IsPreviewing) DrawDestinationHandle();
        if (Event.current.type != EventType.Repaint) return;
        if (IsPreviewing && m_drawRope)
        {
            // 実際の描画は一時オブジェクト。マテリアルが使えない場合のみ中心線を描く。
            m_ropePreview.DrawFallback();
            if (m_rope == null || m_rope.Parameters == null)
            {
                Transform attachment = GetPreviewAttachment();
                if (attachment != null)
                {
                    Color previousLineColor = Handles.color;
                    Handles.color = Color.yellow;
                    Handles.DrawLine(m_anchorPosition, attachment.position);
                    Handles.color = previousLineColor;
                }
            }
        }
        if (!m_drawPath) return;
        SwingMovementPlan plan = m_plan;
        Vector3 anchor = m_anchorPosition;
        float maxDistance = m_maxDistance;
        if (!IsPreviewing && !TryBuildPlan(out plan, out anchor, out maxDistance, out _)) return;
        if (plan == null || m_parameters == null || !m_parameters.TryValidate(out _)) return;
        Color previousColor = Handles.color;
        Vector3 previous = plan.Evaluate(0f).position;
        bool previousReachable = RopeLengthConstraint.IsReachable(anchor, plan.EvaluatePivot(0f), maxDistance);
        Color reachableColor = new Color(0.25f, 0.9f, 0.5f);
        for (int i = 1; i <= PATH_SAMPLES; i++)
        {
            float progress = (float)i / PATH_SAMPLES;
            Vector3 current = plan.Evaluate(progress).position;
            // 軌道はRoot位置で描画し、長さの判定はSwingPivotで行う。
            bool currentReachable = RopeLengthConstraint.IsReachable(anchor, plan.EvaluatePivot(progress), maxDistance);
            Handles.color = previousReachable && currentReachable ? reachableColor : Color.red;
            Handles.DrawLine(previous, current);
            previous = current;
            previousReachable = currentReachable;
        }
        Vector3 pivot = plan.EvaluatePivot(m_progress);
        Vector3 root = plan.Evaluate(m_progress).position;
        Handles.color = RopeLengthConstraint.IsReachable(anchor, pivot, maxDistance) ? Color.cyan : Color.red;
        // XPBD描画時に直線のガイドを重ねない。
        if (!IsPreviewing || !m_drawRope) Handles.DrawLine(anchor, pivot);
        Handles.SphereHandleCap(0, root, Quaternion.identity, HandleUtility.GetHandleSize(root) * MARKER_SCALE, EventType.Repaint);
        Transform actualAttachment = GetPreviewAttachment();
        if (IsPreviewing && !m_drawRope && actualAttachment != null)
        {
            Vector3 actual = actualAttachment.position;
            Handles.color = RopeLengthConstraint.IsReachable(anchor, actual, maxDistance) ? Color.yellow : Color.red;
            Handles.DrawLine(anchor, actual);
        }
        Handles.color = previousColor;
    }
}
