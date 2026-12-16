#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// 砂山シミュレーション用のハイトマップテクスチャを、2D キャンバスおよびシーンビュー上の配置オブジェクトへ
/// 直接ペイントして作成・書き出しできる EditorWindow ツール。
/// </summary>
public class SandHeightmapCreatorWindow : EditorWindow
{
    // ---- 定数 ----
    private const float MIN_WINDOW_WIDTH = 920f;              // ウィンドウの最小幅
    private const float MIN_WINDOW_HEIGHT = 600f;             // ウィンドウの最小高さ
    private const float RIGHT_PANEL_WIDTH = 340f;             // 右側コントロールパネルの幅
    private const float CANVAS_PADDING = 12f;                 // 2Dキャンバス周囲の余白
    private const float STROKE_STEP_RATIO = 0.25f;            // ドラッグ補間間隔（ブラシ半径に対する割合）
    private const float BRUSH_RADIUS_MIN = 0.02f;             // ブラシ半径の最小値（UV比）
    private const float BRUSH_RADIUS_MAX = 0.4f;              // ブラシ半径の最大値（UV比）

    private static readonly int[] RESOLUTION_OPTIONS = { 64, 128, 256, 512 };
    private static readonly string[] RESOLUTION_LABELS = { "64 x 64", "128 x 128", "256 x 256", "512 x 512" };
    private static readonly string[] TOOL_LABELS = { "盛る", "削る", "滑らか", "平坦化", "崩す", "スポイト" };
    private static readonly string[] VIEW_MODE_LABELS = { "立体陰影", "白黒(出力)", "等高線" };
    private static readonly string[] SYMMETRY_LABELS = { "なし", "X対称", "Z対称", "4方向" };

    // ---- メンバー変数 ----
    private SandHeightmapCanvasData m_canvasData;             // ハイトマップデータ本体
    private SandHeightmapVisualizer m_visualizer;             // 2D視覚化担当
    private SandHeightmapSceneCanvas m_sceneCanvas;           // シーンビューオブジェクト・レイキャスト担当

    // 編集設定
    private int m_resolutionIndex = 2;                        // 選択中の解像度インデックス（デフォルト 256）
    private SandHeightmapCanvasData.SandBrushTool m_currentTool = SandHeightmapCanvasData.SandBrushTool.TOOL_RAISE;
    private SandHeightmapCanvasData.SandSymmetryMode m_symmetryMode = SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_NONE;
    private SandHeightmapVisualizer.SandViewMode m_viewMode = SandHeightmapVisualizer.SandViewMode.VIEW_SHADED;
    private bool m_enableScenePaint = true;                   // シーンビュー上での直接ペイントを有効にするか

    // ブラシ設定
    private float m_brushRadius = 0.12f;                      // ブラシ半径（UV比）
    private float m_brushStrength = 0.5f;                     // ブラシ強さ（0〜1）
    private float m_brushHardness = 0.25f;                    // ブラシ硬さ（0〜1）
    private float m_flattenTargetHeight = 0.5f;               // 平坦化ツールの目標高さ

    // シーン配置サイズ・砂の性質
    private Vector2 m_areaSizeXZ = new Vector2(10f, 10f);     // シーン上のサイズ（X幅, Z奥行き）(m)
    private float m_maxHeight = 3.0f;                         // シーン上の最大高さ(m)
    private float m_reposeAngle = 33f;                        // 安息角(度)

    // プリセット・加工設定
    private float m_noiseFrequency = 3.0f;                    // 砂丘ノイズの周波数
    private float m_noiseSeed = 12.3f;                        // 砂丘ノイズのシード値
    private float m_edgeFadeMargin = 0.15f;                   // 外周フェード幅
    private Texture2D m_importTexture;                        // 読み込み対象の既存テクスチャ
    private string m_exportFileName = "SandHeightmap";        // 書き出しファイル名

    // 入力・UI状態
    private bool m_isPainting2D;                              // 2Dキャンバスでドラッグ描画中か
    private Vector2 m_lastPaintUv2D;                          // 2Dキャンバス前フレームの描画UV座標
    private bool m_isPaintingScene;                           // シーンビューでドラッグ描画中か
    private Vector2 m_lastPaintUvScene;                       // シーンビュー前フレームの描画UV座標
    private bool m_hasSceneHover;                             // シーンビューカーソルが砂山上にあるか
    private Vector2 m_sceneHoverUv;                           // シーンビューカーソル位置のUV座標
    private Vector2 m_rightScrollPos;                         // 右パネルのスクロール位置
    private bool m_isVisualDirty = true;                      // 2D・シーンメッシュ更新フラグ
    private float m_hoveredHeight = -1f;                      // カーソル下の現在高さ（表示用）

    /// <summary>
    /// メニュー（Tools/Haruki）から Sand Heightmap Creator ウィンドウを開きます。
    /// </summary>
    [MenuItem("Tools/Haruki/Sand Heightmap Creator")]
    public static void OpenWindow()
    {
        SandHeightmapCreatorWindow window = GetWindow<SandHeightmapCreatorWindow>("Sand Heightmap Creator");
        window.minSize = new Vector2(MIN_WINDOW_WIDTH, MIN_WINDOW_HEIGHT);
        window.Show();
    }

    // ---- Unity Editor ライフサイクル ----
    private void OnEnable()
    {
        wantsMouseMove = true;

        if (m_canvasData == null)
        {
            m_canvasData = new SandHeightmapCanvasData(RESOLUTION_OPTIONS[m_resolutionIndex]);
            m_canvasData.GenerateConePreset(0.85f, 0.42f);
        }

        if (m_visualizer == null)
        {
            m_visualizer = new SandHeightmapVisualizer();
        }

        if (m_sceneCanvas == null)
        {
            m_sceneCanvas = new SandHeightmapSceneCanvas();
        }

        SceneView.duringSceneGui -= OnSceneGUI;
        SceneView.duringSceneGui += OnSceneGUI;

        m_isVisualDirty = true;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        m_visualizer?.Dispose();
        m_sceneCanvas?.ReleaseEditorHandles();
    }

    private void OnGUI()
    {
        if (m_canvasData == null)
        {
            OnEnable();
        }

        HandleKeyboardShortcuts(Event.current);

        if (m_isVisualDirty)
        {
            RefreshVisuals();
        }

        DrawTopToolbar();

        EditorGUILayout.BeginHorizontal();
        DrawLeftCanvasPane();
        DrawRightInspectorPane();
        EditorGUILayout.EndHorizontal();
    }

    // ---- シーンビュー直接スカルプト ----
    /// <summary>
    /// SceneView 上でのオブジェクト直接ペイントと 3D ブラシカーソル表示を行います。
    /// </summary>
    private void OnSceneGUI(SceneView sceneView)
    {
        if (m_canvasData == null || m_sceneCanvas == null || !m_sceneCanvas.HasValidTarget)
        {
            return;
        }

        Event evt = Event.current;
        HandleKeyboardShortcuts(evt);

        // 非再生時のみシーンビュー直接編集を許可する
        bool canPaintInScene = m_enableScenePaint && !Application.isPlaying;

        if (canPaintInScene)
        {
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (evt.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(controlId);
            }

            // Alt 押下中は Unity 標準のカメラ操作を優先する
            if (!evt.alt)
            {
                Ray worldRay = HandleUtility.GUIPointToWorldRay(evt.mousePosition);
                m_hasSceneHover = m_sceneCanvas.TryRaycastSurface(
                    worldRay,
                    m_canvasData,
                    m_areaSizeXZ,
                    m_maxHeight,
                    out m_sceneHoverUv,
                    out _
                );

                if (m_hasSceneHover)
                {
                    m_hoveredHeight = m_canvasData.SampleBilinear(m_sceneHoverUv.x, m_sceneHoverUv.y);
                }

                HandleSceneMousePaint(evt, sceneView);

                if (evt.type == EventType.MouseMove)
                {
                    sceneView.Repaint();
                    Repaint();
                }
            }
            else
            {
                m_hasSceneHover = false;
                m_isPaintingScene = false;
            }
        }
        else
        {
            m_hasSceneHover = false;
            m_isPaintingScene = false;
        }

        m_sceneCanvas.DrawSceneGuides(
            m_canvasData,
            m_areaSizeXZ,
            m_maxHeight,
            m_symmetryMode,
            canPaintInScene && m_hasSceneHover,
            m_sceneHoverUv,
            m_brushRadius,
            evt.shift
        );

        if (canPaintInScene)
        {
            DrawSceneOverlayInfo(sceneView);
        }
    }

    /// <summary>
    /// シーンビュー上の左クリック・ドラッグによるペイント入力を処理します。
    /// </summary>
    private void HandleSceneMousePaint(Event evt, SceneView sceneView)
    {
        if (evt.type == EventType.MouseDown && evt.button == 0 && m_hasSceneHover)
        {
            if (m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_EYEDROPPER || evt.control)
            {
                m_flattenTargetHeight = m_canvasData.SampleBilinear(m_sceneHoverUv.x, m_sceneHoverUv.y);
                m_currentTool = SandHeightmapCanvasData.SandBrushTool.TOOL_FLATTEN;
                evt.Use();
                Repaint();
                return;
            }

            m_canvasData.RecordUndoSnapshot();
            m_isPaintingScene = true;
            m_lastPaintUvScene = m_sceneHoverUv;
            ApplyStrokeAt(m_sceneHoverUv, evt.shift);
            RefreshVisuals();
            sceneView.Repaint();
            evt.Use();
        }
        else if (evt.type == EventType.MouseDrag && evt.button == 0 && m_isPaintingScene)
        {
            if (m_hasSceneHover)
            {
                ApplyInterpolatedStroke(m_lastPaintUvScene, m_sceneHoverUv, evt.shift);
                m_lastPaintUvScene = m_sceneHoverUv;
                RefreshVisuals();
                sceneView.Repaint();
            }
            evt.Use();
        }
        else if (evt.type == EventType.MouseUp && evt.button == 0 && m_isPaintingScene)
        {
            m_isPaintingScene = false;
            evt.Use();
            sceneView.Repaint();
            Repaint();
        }
    }

    /// <summary>
    /// シーンビュー左上に簡易操作ガイドを表示します。
    /// </summary>
    private void DrawSceneOverlayInfo(SceneView sceneView)
    {
        Handles.BeginGUI();
        Rect boxRect = new Rect(12f, 12f, 360f, 44f);
        GUI.Box(boxRect, GUIContent.none, EditorStyles.helpBox);
        GUI.Label(
            new Rect(boxRect.x + 8f, boxRect.y + 4f, boxRect.width - 16f, 18f),
            $"Sand Heightmap 編集モード [{TOOL_LABELS[(int)m_currentTool]}]  (Alt: カメラ操作)",
            EditorStyles.boldLabel
        );
        GUI.Label(
            new Rect(boxRect.x + 8f, boxRect.y + 22f, boxRect.width - 16f, 18f),
            "左ドラッグ: 造形 | Shift: 盛る/削る反転 | Ctrl+クリック: スポイト | [ / ]: サイズ",
            EditorStyles.miniLabel
        );
        Handles.EndGUI();
    }

    // ---- ウィンドウ UI 描画 ----
    /// <summary>
    /// 上部のツールバー（ツール選択・2D表示切替・Undo/Redo・書き出し）を描画します。
    /// </summary>
    private void DrawTopToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        int newTool = GUILayout.Toolbar((int)m_currentTool, TOOL_LABELS, EditorStyles.toolbarButton, GUILayout.Width(350f));
        m_currentTool = (SandHeightmapCanvasData.SandBrushTool)newTool;

        GUILayout.Space(10f);

        EditorGUI.BeginChangeCheck();
        int newViewMode = GUILayout.Toolbar((int)m_viewMode, VIEW_MODE_LABELS, EditorStyles.toolbarButton, GUILayout.Width(205f));
        if (EditorGUI.EndChangeCheck())
        {
            m_viewMode = (SandHeightmapVisualizer.SandViewMode)newViewMode;
            MarkDirty();
        }

        GUILayout.FlexibleSpace();

        using (new EditorGUI.DisabledScope(!m_canvasData.CanUndo))
        {
            if (GUILayout.Button("Undo", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                ExecuteUndo();
            }
        }

        using (new EditorGUI.DisabledScope(!m_canvasData.CanRedo))
        {
            if (GUILayout.Button("Redo", EditorStyles.toolbarButton, GUILayout.Width(50f)))
            {
                ExecuteRedo();
            }
        }

        GUILayout.Space(8f);

        if (GUILayout.Button("PNG 書き出し", EditorStyles.toolbarButton, GUILayout.Width(92f)))
        {
            SandHeightmapExporter.ExportHeightmapPng(m_canvasData, m_exportFileName);
        }

        EditorGUILayout.EndHorizontal();
    }

    /// <summary>
    /// 左ペインの 2D ハイトマップ編集キャンバスとステータスバーを描画します。
    /// </summary>
    private void DrawLeftCanvasPane()
    {
        EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        Rect areaRect = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        float squareSize = Mathf.Max(64f, Mathf.Min(areaRect.width, areaRect.height) - CANVAS_PADDING * 2f);
        Rect canvasRect = new Rect(
            areaRect.x + (areaRect.width - squareSize) * 0.5f,
            areaRect.y + (areaRect.height - squareSize) * 0.5f,
            squareSize,
            squareSize
        );

        EditorGUI.DrawRect(new Rect(canvasRect.x - 2f, canvasRect.y - 2f, canvasRect.width + 4f, canvasRect.height + 4f), new Color(0.1f, 0.1f, 0.1f, 1f));

        if (m_visualizer.PreviewTexture != null)
        {
            GUI.DrawTexture(canvasRect, m_visualizer.PreviewTexture, ScaleMode.StretchToFill, false);
        }

        DrawSymmetryGuides2D(canvasRect);
        HandleCanvas2DMouseInput(canvasRect);
        DrawBrushCursor2D(canvasRect);

        EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
        string heightInfo = m_hoveredHeight >= 0f
            ? $"カーソル高さ: {m_hoveredHeight:F2} ({m_hoveredHeight * m_maxHeight:F2}m)"
            : "2D/SceneView 両方で直接編集可能 | Shift: 反転 | [ / ]: ブラシサイズ";
        GUILayout.Label(heightInfo, EditorStyles.miniLabel);
        GUILayout.FlexibleSpace();
        GUILayout.Label($"解像度: {m_canvasData.Resolution}x{m_canvasData.Resolution}", EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// 右ペインのシーンオブジェクト設定・ブラシ設定・加工・書き出しパネルを描画します。
    /// </summary>
    private void DrawRightInspectorPane()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(RIGHT_PANEL_WIDTH), GUILayout.ExpandHeight(true));
        m_rightScrollPos = EditorGUILayout.BeginScrollView(m_rightScrollPos);

        DrawSceneTargetSection();
        DrawBrushSettingsSection();
        DrawPresetAndFilterSection();
        DrawImportExportSection();

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// シーンビュー上の編集対象オブジェクトとサイズ設定セクションを描画します。
    /// </summary>
    private void DrawSceneTargetSection()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("シーンビュー直接編集", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        // 対象オブジェクト指定
        EditorGUI.BeginChangeCheck();
        GameObject nextTarget = (GameObject)EditorGUILayout.ObjectField(
            "対象オブジェクト",
            m_sceneCanvas.TargetObject,
            typeof(GameObject),
            true
        );
        if (EditorGUI.EndChangeCheck())
        {
            m_sceneCanvas.SetTargetObject(nextTarget);
            MarkDirty();
        }

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("シーンに新規作成"))
        {
            m_sceneCanvas.CreateSceneTargetObject(m_canvasData, m_areaSizeXZ, m_maxHeight);
            MarkDirty();
        }
        using (new EditorGUI.DisabledScope(!m_sceneCanvas.HasValidTarget))
        {
            if (GUILayout.Button("シーンでフォーカス", GUILayout.Width(120f)))
            {
                m_sceneCanvas.FocusSceneCameraOnTarget(m_areaSizeXZ, m_maxHeight);
            }
        }
        EditorGUILayout.EndHorizontal();

        // シーン直接ペイント切替
        EditorGUI.BeginChangeCheck();
        m_enableScenePaint = EditorGUILayout.Toggle("シーンビュー直接ペイント", m_enableScenePaint);
        if (EditorGUI.EndChangeCheck())
        {
            SceneView.RepaintAll();
        }

        if (!m_sceneCanvas.HasValidTarget)
        {
            EditorGUILayout.HelpBox("「シーンに新規作成」を押すか、シーン上の GameObject を割り当てるとシーンビュー上で直接描けます。", MessageType.Info);
        }
        else if (Application.isPlaying)
        {
            EditorGUILayout.HelpBox("プレイモード中はシーンビュー直接ペイントが一時停止します。", MessageType.Warning);
        }

        // サイズ（X / Z）と最大高さ（Y）
        EditorGUILayout.Space(4f);
        EditorGUI.BeginChangeCheck();
        m_areaSizeXZ = EditorGUILayout.Vector2Field("サイズ X / Z (m)", m_areaSizeXZ);
        m_areaSizeXZ.x = Mathf.Max(1f, m_areaSizeXZ.x);
        m_areaSizeXZ.y = Mathf.Max(1f, m_areaSizeXZ.y);
        m_maxHeight = EditorGUILayout.Slider("最大高さ (m)", m_maxHeight, 0.5f, 30f);
        if (EditorGUI.EndChangeCheck())
        {
            MarkDirty();
        }

        m_reposeAngle = EditorGUILayout.Slider("安息角 (度)", m_reposeAngle, 10f, 60f);

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// ブラシ設定セクションを描画します。
    /// </summary>
    private void DrawBrushSettingsSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("ブラシ設定", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        m_brushRadius = EditorGUILayout.Slider("半径", m_brushRadius, BRUSH_RADIUS_MIN, BRUSH_RADIUS_MAX);
        m_brushStrength = EditorGUILayout.Slider("強さ", m_brushStrength, 0.05f, 1.0f);
        m_brushHardness = EditorGUILayout.Slider("硬さ (輪郭)", m_brushHardness, 0.0f, 0.95f);

        if (m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_FLATTEN ||
            m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_EYEDROPPER)
        {
            m_flattenTargetHeight = EditorGUILayout.Slider("平坦化の目標高さ", m_flattenTargetHeight, 0f, 1f);
        }

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("対称描画", GUILayout.Width(64f));
        EditorGUI.BeginChangeCheck();
        m_symmetryMode = (SandHeightmapCanvasData.SandSymmetryMode)GUILayout.Toolbar((int)m_symmetryMode, SYMMETRY_LABELS);
        if (EditorGUI.EndChangeCheck())
        {
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// プリセット生成および全体加工セクションを描画します。
    /// </summary>
    private void DrawPresetAndFilterSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("プリセット生成", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("クリア (高さ0)"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.FillAll(0f);
            MarkDirty();
        }
        if (GUILayout.Button("円錐プリセット"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.GenerateConePreset(0.85f, 0.42f);
            MarkDirty();
        }
        EditorGUILayout.EndHorizontal();

        m_noiseFrequency = EditorGUILayout.Slider("砂丘ノイズ密度", m_noiseFrequency, 1f, 8f);
        EditorGUILayout.BeginHorizontal();
        m_noiseSeed = EditorGUILayout.FloatField("シード", m_noiseSeed);
        if (GUILayout.Button("ランダム", GUILayout.Width(64f)))
        {
            m_noiseSeed = Random.Range(0f, 999f);
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("砂丘ノイズを生成"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.GenerateDunesPreset(m_noiseFrequency, 0.85f, m_noiseSeed, true);
            MarkDirty();
        }

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("全体加工", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("全体を滑らかに"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.ApplyGlobalSmooth(2);
            MarkDirty();
        }
        if (GUILayout.Button("安息角で自然に崩す"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.ApplyGlobalSettle(m_reposeAngle, m_areaSizeXZ, m_maxHeight, 40);
            MarkDirty();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        m_edgeFadeMargin = EditorGUILayout.Slider("外周フェード幅", m_edgeFadeMargin, 0.02f, 0.35f);
        if (GUILayout.Button("適用", GUILayout.Width(48f)))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.ApplyEdgeFade(m_edgeFadeMargin);
            MarkDirty();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("高さ正規化 (最大1.0)"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.NormalizeHeights();
            MarkDirty();
        }
        if (GUILayout.Button("高さを反転"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.InvertHeights();
            MarkDirty();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// 解像度変更・既存テクスチャ読み込み・PNG書き出しセクションを描画します。
    /// </summary>
    private void DrawImportExportSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("テクスチャ読み込み・書き出し", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUI.BeginChangeCheck();
        int newResIndex = EditorGUILayout.Popup("出力解像度", m_resolutionIndex, RESOLUTION_LABELS);
        if (EditorGUI.EndChangeCheck())
        {
            m_resolutionIndex = newResIndex;
            m_canvasData.ResizeResolution(RESOLUTION_OPTIONS[m_resolutionIndex]);
            MarkDirty();
        }

        EditorGUILayout.Space(4f);
        m_importTexture = (Texture2D)EditorGUILayout.ObjectField("既存ハイトマップ", m_importTexture, typeof(Texture2D), false);
        using (new EditorGUI.DisabledScope(m_importTexture == null))
        {
            if (GUILayout.Button("既存テクスチャをキャンバスへ読み込む"))
            {
                if (SandHeightmapExporter.ImportHeightmapTexture(m_importTexture, m_canvasData))
                {
                    MarkDirty();
                }
            }
        }

        EditorGUILayout.Space(6f);
        m_exportFileName = EditorGUILayout.TextField("出力ファイル名", m_exportFileName);
        if (GUILayout.Button("ハイトマップを PNG 書き出し", GUILayout.Height(30f)))
        {
            SandHeightmapExporter.ExportHeightmapPng(m_canvasData, m_exportFileName);
        }

        EditorGUILayout.EndVertical();
    }

    // ---- 2D キャンバス入力・ガイド描画 ----
    /// <summary>
    /// 2D キャンバス上のマウス操作（描画・スポイト・ホバー高さ取得）を処理します。
    /// </summary>
    private void HandleCanvas2DMouseInput(Rect canvasRect)
    {
        Event evt = Event.current;
        bool isInside = canvasRect.Contains(evt.mousePosition);

        if (isInside)
        {
            Vector2 uv = ConvertMouseToUv(evt.mousePosition, canvasRect);
            m_hoveredHeight = m_canvasData.SampleBilinear(uv.x, uv.y);

            if (evt.type == EventType.MouseMove)
            {
                Repaint();
            }
        }
        else if (!m_isPainting2D && !m_hasSceneHover)
        {
            m_hoveredHeight = -1f;
        }

        if (evt.type == EventType.MouseDown && evt.button == 0 && isInside)
        {
            Vector2 uv = ConvertMouseToUv(evt.mousePosition, canvasRect);

            if (m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_EYEDROPPER || evt.alt || evt.control)
            {
                m_flattenTargetHeight = m_canvasData.SampleBilinear(uv.x, uv.y);
                m_currentTool = SandHeightmapCanvasData.SandBrushTool.TOOL_FLATTEN;
                evt.Use();
                Repaint();
                return;
            }

            m_canvasData.RecordUndoSnapshot();
            m_isPainting2D = true;
            m_lastPaintUv2D = uv;
            ApplyStrokeAt(uv, evt.shift);
            evt.Use();
        }
        else if (evt.type == EventType.MouseDrag && evt.button == 0 && m_isPainting2D)
        {
            Vector2 currentUv = ConvertMouseToUv(evt.mousePosition, canvasRect);
            ApplyInterpolatedStroke(m_lastPaintUv2D, currentUv, evt.shift);
            m_lastPaintUv2D = currentUv;
            evt.Use();
        }
        else if ((evt.type == EventType.MouseUp && evt.button == 0) || evt.type == EventType.Ignore)
        {
            if (m_isPainting2D)
            {
                m_isPainting2D = false;
                Repaint();
            }
        }
    }

    /// <summary>
    /// ドラッグ間の距離を補間しながら滑らかにブラシを適用します。
    /// </summary>
    private void ApplyInterpolatedStroke(Vector2 fromUv, Vector2 toUv, bool invertTool)
    {
        float dist = Vector2.Distance(fromUv, toUv);
        float step = Mathf.Max(0.004f, m_brushRadius * STROKE_STEP_RATIO);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dist / step));

        for (int i = 1; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(fromUv, toUv, (float)i / steps);
            ApplyStrokeAt(p, invertTool);
        }
    }

    /// <summary>
    /// 指定 UV 位置に現在のツール（Shift押下時は盛る/削る反転）を適用します。
    /// </summary>
    private void ApplyStrokeAt(Vector2 uv, bool invertTool)
    {
        SandHeightmapCanvasData.SandBrushTool tool = m_currentTool;
        if (invertTool)
        {
            if (tool == SandHeightmapCanvasData.SandBrushTool.TOOL_RAISE)
            {
                tool = SandHeightmapCanvasData.SandBrushTool.TOOL_LOWER;
            }
            else if (tool == SandHeightmapCanvasData.SandBrushTool.TOOL_LOWER)
            {
                tool = SandHeightmapCanvasData.SandBrushTool.TOOL_RAISE;
            }
        }

        m_canvasData.ApplyBrush(
            uv,
            tool,
            m_symmetryMode,
            m_brushRadius,
            m_brushStrength,
            m_brushHardness,
            m_flattenTargetHeight,
            m_reposeAngle,
            m_areaSizeXZ,
            m_maxHeight
        );

        MarkDirty();
    }

    /// <summary>
    /// 2D キャンバス上に対称軸のガイド線を描画します。
    /// </summary>
    private void DrawSymmetryGuides2D(Rect canvasRect)
    {
        if (Event.current.type != EventType.Repaint || m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_NONE)
        {
            return;
        }

        Color guideColor = new Color(0.2f, 0.9f, 1.0f, 0.45f);
        if (m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_X ||
            m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
        {
            EditorGUI.DrawRect(new Rect(canvasRect.center.x - 0.5f, canvasRect.y, 1f, canvasRect.height), guideColor);
        }

        if (m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_Z ||
            m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
        {
            EditorGUI.DrawRect(new Rect(canvasRect.x, canvasRect.center.y - 0.5f, canvasRect.width, 1f), guideColor);
        }
    }

    /// <summary>
    /// 2D キャンバス上にブラシ範囲の円カーソルを描画します。
    /// </summary>
    private void DrawBrushCursor2D(Rect canvasRect)
    {
        Event evt = Event.current;
        if (evt.type != EventType.Repaint || !canvasRect.Contains(evt.mousePosition))
        {
            return;
        }

        float radiusPx = m_brushRadius * canvasRect.width;
        Vector2 uv = ConvertMouseToUv(evt.mousePosition, canvasRect);

        Handles.BeginGUI();
        Handles.color = evt.shift ? new Color(1f, 0.4f, 0.3f, 0.9f) : new Color(1f, 1f, 1f, 0.9f);
        DrawSingleCursorDisc(canvasRect, uv, radiusPx);

        Handles.color = new Color(0.3f, 0.9f, 1f, 0.6f);
        if (m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_X ||
            m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
        {
            DrawSingleCursorDisc(canvasRect, new Vector2(1f - uv.x, uv.y), radiusPx);
        }
        if (m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_Z ||
            m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
        {
            DrawSingleCursorDisc(canvasRect, new Vector2(uv.x, 1f - uv.y), radiusPx);
        }
        if (m_symmetryMode == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
        {
            DrawSingleCursorDisc(canvasRect, new Vector2(1f - uv.x, 1f - uv.y), radiusPx);
        }
        Handles.EndGUI();
    }

    /// <summary>
    /// 指定 UV 座標の位置にカーソル円を描画します。
    /// </summary>
    private static void DrawSingleCursorDisc(Rect canvasRect, Vector2 uv, float radiusPx)
    {
        Vector3 center = new Vector3(
            canvasRect.x + uv.x * canvasRect.width,
            canvasRect.y + (1f - uv.y) * canvasRect.height,
            0f
        );
        Handles.DrawWireDisc(center, Vector3.forward, radiusPx);
    }

    /// <summary>
    /// キーボードショートカット（Undo/Redo、ブラシサイズ変更）を処理します。
    /// </summary>
    private void HandleKeyboardShortcuts(Event evt)
    {
        if (evt == null || evt.type != EventType.KeyDown)
        {
            return;
        }

        if ((evt.control || evt.command) && evt.keyCode == KeyCode.Z)
        {
            if (evt.shift)
            {
                ExecuteRedo();
            }
            else
            {
                ExecuteUndo();
            }
            evt.Use();
        }
        else if ((evt.control || evt.command) && evt.keyCode == KeyCode.Y)
        {
            ExecuteRedo();
            evt.Use();
        }
        else if (evt.keyCode == KeyCode.LeftBracket)
        {
            m_brushRadius = Mathf.Clamp(m_brushRadius - 0.02f, BRUSH_RADIUS_MIN, BRUSH_RADIUS_MAX);
            evt.Use();
            Repaint();
            SceneView.RepaintAll();
        }
        else if (evt.keyCode == KeyCode.RightBracket)
        {
            m_brushRadius = Mathf.Clamp(m_brushRadius + 0.02f, BRUSH_RADIUS_MIN, BRUSH_RADIUS_MAX);
            evt.Use();
            Repaint();
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// Undo を実行して2D・シーンビュー両方を更新します。
    /// </summary>
    private void ExecuteUndo()
    {
        if (m_canvasData.TryUndo())
        {
            MarkDirty();
        }
    }

    /// <summary>
    /// Redo を実行して2D・シーンビュー両方を更新します。
    /// </summary>
    private void ExecuteRedo()
    {
        if (m_canvasData.TryRedo())
        {
            MarkDirty();
        }
    }

    /// <summary>
    /// 2D テクスチャとシーンオブジェクトのメッシュ更新を予約して再描画します。
    /// </summary>
    private void MarkDirty()
    {
        m_isVisualDirty = true;
        Repaint();
        SceneView.RepaintAll();
    }

    /// <summary>
    /// 2D 視覚化テクスチャとシーン上の対象オブジェクトのメッシュを最新データへ更新します。
    /// </summary>
    private void RefreshVisuals()
    {
        m_visualizer.UpdateTexture(m_canvasData, m_viewMode);
        if (m_sceneCanvas != null && m_sceneCanvas.HasValidTarget)
        {
            m_sceneCanvas.UpdateMesh(m_canvasData, m_areaSizeXZ, m_maxHeight);
        }
        m_isVisualDirty = false;
    }

    /// <summary>
    /// マウスの GUI 座標をテクスチャ UV 座標（左下原点・0〜1）へ変換します。
    /// </summary>
    private static Vector2 ConvertMouseToUv(Vector2 mousePosition, Rect canvasRect)
    {
        float u = Mathf.Clamp01((mousePosition.x - canvasRect.x) / canvasRect.width);
        float v = Mathf.Clamp01(1f - ((mousePosition.y - canvasRect.y) / canvasRect.height));
        return new Vector2(u, v);
    }
}
#endif