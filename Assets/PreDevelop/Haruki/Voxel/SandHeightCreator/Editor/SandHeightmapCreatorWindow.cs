#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// 砂山シミュレーション用のハイトマップテクスチャを、2D キャンバスおよびシーンビュー上の配置オブジェクトへ
/// 直接ペイントして作成・書き出し・ボクセルオブジェクト変換できる EditorWindow ツール。
/// </summary>
public class SandHeightmapCreatorWindow : EditorWindow
{
    /// <summary>
    /// シーンビュー上での操作モード。
    /// </summary>
    public enum SceneInteractionMode
    {
        /// <summary>砂山オブジェクトへ直接ペイント造形するモード。</summary>
        MODE_PAINT,
        /// <summary>Unity標準の移動・回転・スケールギズモで配置調整するモード。</summary>
        MODE_TRANSFORM
    }

    // ---- 定数 ----
    private const float MIN_WINDOW_WIDTH = 920f;              // ウィンドウの最小幅
    private const float MIN_WINDOW_HEIGHT = 600f;             // ウィンドウの最小高さ
    private const float RIGHT_PANEL_WIDTH = 340f;             // 右側コントロールパネルの幅
    private const float CANVAS_PADDING = 12f;                 // 2Dキャンバス周囲の余白
    private const float STROKE_STEP_RATIO = 0.25f;            // ドラッグ補間間隔（ブラシ半径に対する割合）
    private const float BRUSH_RADIUS_MIN = 0.02f;             // ブラシ半径の最小値（UV比）
    private const float BRUSH_RADIUS_MAX = 0.4f;              // ブラシ半径の最大値（UV比）
    private const float BRUSH_STRENGTH_MIN = 0.05f;           // ブラシ強さの最小値
    private const float BRUSH_STRENGTH_MAX = 1.0f;            // ブラシ強さの最大値
    private const float BRUSH_RESIZE_SENSITIVITY = 0.0012f;   // 横ドラッグによるブラシ半径変更感度
    private const float BRUSH_STRENGTH_SENSITIVITY = 0.004f;  // 縦ドラッグによるブラシ強さ変更感度
    private const float DRAG_START_THRESHOLD_PX = 4f;         // クリックとドラッグを区別する移動量閾値(px)
    private const double AUTO_SETTLE_INTERVAL = 0.025;        // 自動安息角崩しの更新間隔(秒)
    private const int AUTO_SETTLE_SWEEP_PAIRS = 2;            // 自動安息角崩し1回あたりの往復スイープ数
    private const int MANUAL_SETTLE_SWEEP_PAIRS = 12;         // 手動「安息角で崩す」1回の往復スイープ数
    private const double GLOBAL_SMOOTH_INTERVAL = 0.06;       // 全体滑らか長押し時の連続適用間隔(秒)

    private static readonly int[] RESOLUTION_OPTIONS = { 64, 128, 256, 512 };
    private static readonly string[] RESOLUTION_LABELS = { "64 x 64", "128 x 128", "256 x 256", "512 x 512" };
    private static readonly string[] TOOL_LABELS = { "盛る", "削る", "滑らか", "平坦化", "崩す", "スポイト" };
    private static readonly string[] VIEW_MODE_LABELS = { "立体陰影", "白黒(出力)", "等高線" };
    private static readonly string[] SYMMETRY_LABELS = { "なし", "X対称", "Z対称", "4方向" };
    private static readonly string[] SCENE_MODE_LABELS = { "ペイントモード", "移動・回転モード" };

    // ---- メンバー変数 ----
    private SandHeightmapCanvasData m_canvasData;             // ハイトマップデータ本体
    private SandHeightmapVisualizer m_visualizer;             // 2D視覚化担当
    private SandHeightmapSceneCanvas m_sceneCanvas;           // シーンビューオブジェクト・レイキャスト担当
    private float[] m_saveBuffer;                             // Holder へ保存する際の一時コピー配列

    // 編集設定
    private int m_resolutionIndex = 2;                        // 選択中の解像度インデックス（デフォルト 256）
    private SandHeightmapCanvasData.SandBrushTool m_currentTool = SandHeightmapCanvasData.SandBrushTool.TOOL_RAISE;
    private SandHeightmapCanvasData.SandSymmetryMode m_symmetryMode = SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_NONE;
    private SandHeightmapVisualizer.SandViewMode m_viewMode = SandHeightmapVisualizer.SandViewMode.VIEW_SHADED;
    private SceneInteractionMode m_sceneMode = SceneInteractionMode.MODE_PAINT; // シーン操作モード
    private bool m_autoSettle = false;                        // 常に安息角へ自動崩しを行うトグル
    private bool m_syncWithHierarchySelection = true;         // ヒエラルキー選択で保持済みオブジェクトを自動切替するか

    // ブラシ設定
    private float m_brushRadius = 0.12f;                      // ブラシ半径（UV比）
    private float m_brushStrength = 0.5f;                     // ブラシ強さ（0.05〜1.0）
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

    // ボクセルオブジェクト変換設定
    private float m_convertVoxelDensity = 6.5f;               // 変換時の1mあたりボクセル分割数
    private Material m_convertSandMaterial;                   // 変換後オブジェクトへ割り当てる砂山マテリアル
    private bool m_convertAddSandEffects = true;              // SandEffects コンポーネントも追加するか
    private bool m_convertHideSourceObject = true;            // 変換後に元の編集用オブジェクトを非表示にするか

    // 2D キャンバス入力状態
    private bool m_isPainting2D;                              // 2Dキャンバスでドラッグ描画中か
    private bool m_isAltSmoothing2D;                          // 2DキャンバスでAlt滑らか中か
    private Vector2 m_lastPaintUv2D;                          // 2Dキャンバス前フレームの描画UV座標
    private bool m_isResizingBrush2D;                         // 2DキャンバスでCtrlドラッグ調整中か

    // シーンビュー入力状態
    private bool m_isPaintingScene;                           // シーンビューでドラッグ描画中か
    private bool m_isAltSmoothingScene;                       // シーンビューでAlt滑らか中か
    private Vector2 m_lastPaintUvScene;                       // シーンビュー前フレームの描画UV座標
    private bool m_hasSceneHover;                             // シーンビューカーソルが砂山上にあるか
    private Vector2 m_sceneHoverUv;                           // シーンビューカーソル位置のUV座標
    private bool m_isResizingBrushScene;                      // シーンビューでCtrlドラッグ調整中か

    // ドラッグサイズ・強さ調整共通状態
    private Vector2 m_resizeStartMousePos;                    // 調整開始時のマウス座標
    private float m_resizeStartRadius;                        // 調整開始時のブラシ半径
    private float m_resizeStartStrength;                      // 調整開始時のブラシ強さ
    private Vector2 m_resizeAnchorUv;                         // 調整中の固定アンカーUV座標
    private bool m_resizeHasDragged;                          // 閾値以上ドラッグしたか

    // 連続処理・UI状態
    private bool m_isAutoSettling;                            // 自動安息角崩しが進行中か
    private double m_nextAutoSettleTime;                      // 次回の自動崩し実行時刻
    private bool m_isHoldingGlobalSmooth;                     // 「全体を滑らかに」ボタンを長押し中か
    private double m_nextGlobalSmoothTime;                    // 次回の連続スムース実行時刻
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

        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;

        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;

        if (!m_sceneCanvas.HasValidTarget && Selection.activeGameObject != null)
        {
            SandHeightmapCanvasHolder selectedHolder = Selection.activeGameObject.GetComponent<SandHeightmapCanvasHolder>();
            if (selectedHolder != null)
            {
                SwitchTargetObject(Selection.activeGameObject);
            }
        }

        m_isVisualDirty = true;
    }

    private void OnDisable()
    {
        SaveStateToTargetHolder();

        SceneView.duringSceneGui -= OnSceneGUI;
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;

        Tools.hidden = false;

        m_isHoldingGlobalSmooth = false;
        m_isAutoSettling = false;
        m_isPainting2D = false;
        m_isPaintingScene = false;
        m_isResizingBrush2D = false;
        m_isResizingBrushScene = false;

        m_visualizer?.Dispose();
        m_sceneCanvas?.ReleaseEditorHandles();
    }

    private void OnLostFocus()
    {
        if (m_isHoldingGlobalSmooth)
        {
            m_isHoldingGlobalSmooth = false;
            SaveStateToTargetHolder();
        }
    }

    /// <summary>
    /// ヒエラルキー上で保持済みオブジェクトを選択した際、自動的に読み込み・メッシュ復元を行います。
    /// </summary>
    private void OnSelectionChange()
    {
        if (!m_syncWithHierarchySelection || Application.isPlaying || m_sceneCanvas == null)
        {
            return;
        }

        GameObject selected = Selection.activeGameObject;
        if (selected == null)
        {
            return;
        }

        if (selected == m_sceneCanvas.TargetObject)
        {
            if (m_sceneCanvas.NeedsMeshRestore())
            {
                MarkDirty(false);
            }
            return;
        }

        if (selected.GetComponent<SandHeightmapCanvasHolder>() != null)
        {
            SwitchTargetObject(selected);
        }
    }

    /// <summary>
    /// プレイモード移行時に状態を保存し、Edit Mode 復帰時にメッシュを自動復元します。
    /// </summary>
    private void HandlePlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            SaveStateToTargetHolder();
            Tools.hidden = false;
            m_isHoldingGlobalSmooth = false;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            MarkDirty(false);
        }
    }

    /// <summary>
    /// エディタ更新ループで連続スムージングと高速自動安息角崩しを処理します。
    /// </summary>
    private void OnEditorUpdate()
    {
        if (m_canvasData == null)
        {
            return;
        }

        double now = EditorApplication.timeSinceStartup;
        bool updated = false;

        if (m_isHoldingGlobalSmooth && now >= m_nextGlobalSmoothTime)
        {
            m_canvasData.ApplyGlobalSmooth(1);
            m_nextGlobalSmoothTime = now + GLOBAL_SMOOTH_INTERVAL;
            if (m_autoSettle)
            {
                m_isAutoSettling = true;
            }
            updated = true;
        }

        if (m_autoSettle && m_isAutoSettling && now >= m_nextAutoSettleTime)
        {
            bool moved = m_canvasData.ApplyFastSettle(
                m_reposeAngle,
                m_areaSizeXZ,
                m_maxHeight,
                AUTO_SETTLE_SWEEP_PAIRS,
                false
            );
            m_nextAutoSettleTime = now + AUTO_SETTLE_INTERVAL;

            if (moved)
            {
                updated = true;
            }
            else
            {
                m_isAutoSettling = false;
                SaveStateToTargetHolder();
            }
        }

        if (updated)
        {
            RefreshVisuals();
            Repaint();
            SceneView.RepaintAll();
        }
    }

    private void OnGUI()
    {
        if (m_canvasData == null)
        {
            OnEnable();
        }

        HandleKeyboardShortcuts(Event.current);

        if (m_isVisualDirty || (m_sceneCanvas != null && m_sceneCanvas.NeedsMeshRestore()))
        {
            RefreshVisuals();
        }

        DrawTopToolbar();

        EditorGUILayout.BeginHorizontal();
        DrawLeftCanvasPane();
        DrawRightInspectorPane();
        EditorGUILayout.EndHorizontal();
    }

    // ---- オブジェクト設定の保存・復元 ----
    /// <summary>
    /// 編集対象オブジェクトを安全に切り替えます。切り替え前に現対象へ保存し、新対象から復元します。
    /// </summary>
    private void SwitchTargetObject(GameObject nextTarget)
    {
        if (m_sceneCanvas == null)
        {
            return;
        }

        if (m_sceneCanvas.TargetObject == nextTarget)
        {
            if (m_sceneCanvas.NeedsMeshRestore())
            {
                MarkDirty(false);
            }
            return;
        }

        SaveStateToTargetHolder();

        m_sceneCanvas.SetTargetObject(nextTarget);
        m_isAutoSettling = false;

        if (m_sceneCanvas.HasValidTarget)
        {
            SandHeightmapCanvasHolder holder = m_sceneCanvas.GetHolder();
            if (holder != null && holder.HasSavedData)
            {
                LoadStateFromHolder(holder);
            }
            else
            {
                SaveStateToTargetHolder();
            }
        }

        MarkDirty(false);
    }

    /// <summary>
    /// 現在の設定とハイトマップデータを対象オブジェクトの SandHeightmapCanvasHolder へ保存します。
    /// </summary>
    private void SaveStateToTargetHolder()
    {
        if (m_sceneCanvas == null || !m_sceneCanvas.HasValidTarget || m_canvasData == null)
        {
            return;
        }

        SandHeightmapCanvasHolder holder = m_sceneCanvas.GetOrAddHolder();
        if (holder == null)
        {
            return;
        }

        m_canvasData.CopyHeightsTo(ref m_saveBuffer);
        holder.SaveCanvasState(
            m_canvasData.Resolution,
            m_saveBuffer,
            m_areaSizeXZ,
            m_maxHeight,
            m_reposeAngle,
            m_autoSettle,
            m_noiseFrequency,
            m_noiseSeed,
            m_edgeFadeMargin,
            m_exportFileName
        );

        EditorUtility.SetDirty(holder);
    }

    /// <summary>
    /// 指定された SandHeightmapCanvasHolder から設定とハイトマップデータをウィンドウへ復元します。
    /// </summary>
    /// <returns>
    /// true：保存済みデータを正常に復元しました。
    /// false：有効な保存データがありません。
    /// </returns>
    private bool LoadStateFromHolder(SandHeightmapCanvasHolder holder)
    {
        if (holder == null || !holder.HasSavedData || m_canvasData == null)
        {
            return false;
        }

        if (!m_canvasData.LoadFromHeightArray(holder.Heights, holder.Resolution))
        {
            return false;
        }

        m_resolutionIndex = FindResolutionIndex(holder.Resolution);
        m_areaSizeXZ = holder.AreaSizeXZ;
        m_maxHeight = holder.MaxHeight;
        m_reposeAngle = holder.ReposeAngle;
        m_autoSettle = holder.AutoSettle;
        m_noiseFrequency = holder.NoiseFrequency;
        m_noiseSeed = holder.NoiseSeed;
        m_edgeFadeMargin = holder.EdgeFadeMargin;
        m_exportFileName = string.IsNullOrEmpty(holder.ExportFileName) ? "SandHeightmap" : holder.ExportFileName;
        m_isAutoSettling = false;
        return true;
    }

    /// <summary>
    /// 解像度に対応するプルダウンインデックスを検索します。
    /// </summary>
    private static int FindResolutionIndex(int resolution)
    {
        for (int i = 0; i < RESOLUTION_OPTIONS.Length; i++)
        {
            if (RESOLUTION_OPTIONS[i] == resolution)
            {
                return i;
            }
        }

        return 2;
    }

    // ---- シーンビュー直接スカルプト ----
    /// <summary>
    /// SceneView 上でのペイントモード／移動・回転モード制御と3Dガイド描画を行います。
    /// </summary>
    private void OnSceneGUI(SceneView sceneView)
    {
        if (m_canvasData == null || m_sceneCanvas == null || !m_sceneCanvas.HasValidTarget || !m_sceneCanvas.TargetObject.activeInHierarchy)
        {
            Tools.hidden = false;
            return;
        }

        // 非表示からの再表示直後などでメッシュが欠損していれば即座に復元する
        if (!Application.isPlaying && m_sceneCanvas.NeedsMeshRestore())
        {
            RefreshVisuals();
        }

        Event evt = Event.current;
        HandleKeyboardShortcuts(evt);

        bool canPaintInScene = (m_sceneMode == SceneInteractionMode.MODE_PAINT) && !Application.isPlaying;

        bool isTargetSelected = Selection.activeGameObject == m_sceneCanvas.TargetObject;
        Tools.hidden = canPaintInScene && isTargetSelected;

        Rect overlayRect = new Rect(12f, 12f, 470f, 58f);
        bool isMouseOverOverlay = overlayRect.Contains(evt.mousePosition);

        if (canPaintInScene)
        {
            if (m_isResizingBrushScene)
            {
                m_hasSceneHover = true;
                m_sceneHoverUv = m_resizeAnchorUv;
            }
            else if (isMouseOverOverlay)
            {
                m_hasSceneHover = false;
            }
            else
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
            }

            bool captureDefaultControl = !isMouseOverOverlay
                && (!evt.alt || m_hasSceneHover || m_isPaintingScene || m_isResizingBrushScene);
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (evt.type == EventType.Layout && captureDefaultControl)
            {
                HandleUtility.AddDefaultControl(controlId);
            }

            if (m_hasSceneHover)
            {
                m_hoveredHeight = m_canvasData.SampleBilinear(m_sceneHoverUv.x, m_sceneHoverUv.y);
            }

            if (!isMouseOverOverlay || m_isPaintingScene || m_isResizingBrushScene)
            {
                HandleSceneMouseInput(evt, sceneView);
            }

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
            m_isResizingBrushScene = false;
        }

        SandHeightmapSceneCanvas.BrushCursorVisualState cursorState = ResolveSceneCursorState(evt);

        m_sceneCanvas.DrawSceneGuides(
            m_canvasData,
            m_areaSizeXZ,
            m_maxHeight,
            m_symmetryMode,
            canPaintInScene && m_hasSceneHover,
            m_sceneHoverUv,
            m_brushRadius,
            m_brushStrength,
            cursorState
        );

        if (!Application.isPlaying)
        {
            DrawSceneOverlayInfo(overlayRect);
        }
    }

    /// <summary>
    /// シーンビュー上の左クリック・ドラッグ（ペイント / Alt滑らか / Ctrl半径・強さ調整・スポイト）を処理します。
    /// </summary>
    private void HandleSceneMouseInput(Event evt, SceneView sceneView)
    {
        if (evt.type == EventType.MouseDown && evt.button == 0 && m_hasSceneHover)
        {
            if (evt.control || evt.command)
            {
                BeginBrushResize(evt.mousePosition, m_sceneHoverUv, true);
                evt.Use();
                sceneView.Repaint();
                Repaint();
                return;
            }

            if (evt.alt)
            {
                m_canvasData.RecordUndoSnapshot();
                m_isPaintingScene = true;
                m_isAltSmoothingScene = true;
                m_lastPaintUvScene = m_sceneHoverUv;
                ApplyStrokeAt(m_sceneHoverUv, false, true);
                RefreshVisuals();
                sceneView.Repaint();
                evt.Use();
                return;
            }

            if (m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_EYEDROPPER)
            {
                PickHeightAt(m_sceneHoverUv);
                evt.Use();
                Repaint();
                return;
            }

            m_canvasData.RecordUndoSnapshot();
            m_isPaintingScene = true;
            m_isAltSmoothingScene = false;
            m_lastPaintUvScene = m_sceneHoverUv;
            ApplyStrokeAt(m_sceneHoverUv, evt.shift, false);
            RefreshVisuals();
            sceneView.Repaint();
            evt.Use();
        }
        else if (evt.type == EventType.MouseDrag && evt.button == 0)
        {
            if (m_isResizingBrushScene)
            {
                UpdateBrushResize(evt.mousePosition);
                sceneView.Repaint();
                Repaint();
                evt.Use();
                return;
            }

            if (m_isPaintingScene)
            {
                if (m_hasSceneHover)
                {
                    bool forceSmooth = m_isAltSmoothingScene || evt.alt;
                    ApplyInterpolatedStroke(m_lastPaintUvScene, m_sceneHoverUv, evt.shift, forceSmooth);
                    m_lastPaintUvScene = m_sceneHoverUv;
                    RefreshVisuals();
                    sceneView.Repaint();
                }
                evt.Use();
            }
        }
        else if (evt.rawType == EventType.MouseUp && evt.button == 0)
        {
            if (m_isResizingBrushScene)
            {
                EndBrushResize(true);
                evt.Use();
                sceneView.Repaint();
                Repaint();
            }
            else if (m_isPaintingScene)
            {
                m_isPaintingScene = false;
                m_isAltSmoothingScene = false;
                SaveStateToTargetHolder();
                evt.Use();
                sceneView.Repaint();
                Repaint();
            }
        }
    }

    /// <summary>
    /// シーンビューのブラシカーソル色を現在の入力状態から決定します。
    /// </summary>
    private SandHeightmapSceneCanvas.BrushCursorVisualState ResolveSceneCursorState(Event evt)
    {
        if (m_isResizingBrushScene)
        {
            return SandHeightmapSceneCanvas.BrushCursorVisualState.CURSOR_RESIZING;
        }

        if (m_isAltSmoothingScene || evt.alt || m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_SMOOTH)
        {
            return SandHeightmapSceneCanvas.BrushCursorVisualState.CURSOR_SMOOTH;
        }

        if (evt.shift)
        {
            return SandHeightmapSceneCanvas.BrushCursorVisualState.CURSOR_INVERTED;
        }

        return SandHeightmapSceneCanvas.BrushCursorVisualState.CURSOR_NORMAL;
    }

    /// <summary>
    /// シーンビュー左上に操作ガイドとモード切替ボタンを表示します。
    /// </summary>
    private void DrawSceneOverlayInfo(Rect boxRect)
    {
        Handles.BeginGUI();
        GUI.Box(boxRect, GUIContent.none, EditorStyles.helpBox);

        bool isPaintMode = m_sceneMode == SceneInteractionMode.MODE_PAINT;
        string title;
        if (m_isResizingBrushScene)
        {
            title = $"ブラシ調整中  半径(横): {m_brushRadius:F2}  /  強さ(縦): {m_brushStrength:F2}";
        }
        else if (isPaintMode)
        {
            title = $"ペイント中 [{TOOL_LABELS[(int)m_currentTool]}]" + (m_autoSettle ? " [自動安息角ON]" : string.Empty);
        }
        else
        {
            title = "移動・回転モード（W/E/R でオブジェクトを配置調整）";
        }

        GUI.Label(new Rect(boxRect.x + 8f, boxRect.y + 6f, boxRect.width - 146f, 18f), title, EditorStyles.boldLabel);

        string switchLabel = isPaintMode ? "移動・回転へ切替" : "ペイントへ切替";
        if (GUI.Button(new Rect(boxRect.xMax - 134f, boxRect.y + 4f, 126f, 22f), switchLabel))
        {
            SetSceneMode(isPaintMode ? SceneInteractionMode.MODE_TRANSFORM : SceneInteractionMode.MODE_PAINT);
        }

        string hint = isPaintMode
            ? "左ドラッグ:造形 | Shift:反転 | Alt+左:滑らか | Ctrl+左ドラッグ:横=半径 縦=強さ"
            : "通常のUnityギズモで移動・回転できます。造形に戻るには右上のボタンを押してください。";
        GUI.Label(new Rect(boxRect.x + 8f, boxRect.y + 32f, boxRect.width - 16f, 18f), hint, EditorStyles.miniLabel);

        Handles.EndGUI();
    }

    /// <summary>
    /// シーンビュー操作モード（ペイント / 移動・回転）を切り替えます。
    /// </summary>
    private void SetSceneMode(SceneInteractionMode mode)
    {
        m_sceneMode = mode;

        if (m_sceneMode == SceneInteractionMode.MODE_TRANSFORM)
        {
            Tools.hidden = false;
            m_isPaintingScene = false;
            m_isResizingBrushScene = false;
            if (m_sceneCanvas != null && m_sceneCanvas.HasValidTarget)
            {
                Selection.activeGameObject = m_sceneCanvas.TargetObject;
                if (Tools.current == Tool.None || Tools.current == Tool.View)
                {
                    Tools.current = Tool.Move;
                }
            }
        }
        else if (m_sceneCanvas != null && m_sceneCanvas.HasValidTarget && Selection.activeGameObject == m_sceneCanvas.TargetObject)
        {
            Tools.hidden = true;
        }

        Repaint();
        SceneView.RepaintAll();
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
            MarkDirty(false);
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
            SaveStateToTargetHolder();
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
        string statusInfo;
        if (m_isResizingBrush2D || m_isResizingBrushScene)
        {
            statusInfo = $"ブラシ調整中: 半径(横) {m_brushRadius:F2} / 強さ(縦) {m_brushStrength:F2}";
        }
        else if (m_hoveredHeight >= 0f)
        {
            statusInfo = $"カーソル高さ: {m_hoveredHeight:F2} ({m_hoveredHeight * m_maxHeight:F2}m)";
        }
        else
        {
            statusInfo = "Alt+左:滑らか | Shift+左:反転 | Ctrl+左ドラッグ:横=半径 縦=強さ";
        }

        GUILayout.Label(statusInfo, EditorStyles.miniLabel);
        GUILayout.FlexibleSpace();
        GUILayout.Label($"解像度: {m_canvasData.Resolution}x{m_canvasData.Resolution}", EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// 右ペインのシーンオブジェクト設定・ブラシ設定・加工・書き出し・ボクセル変換パネルを描画します。
    /// </summary>
    private void DrawRightInspectorPane()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(RIGHT_PANEL_WIDTH), GUILayout.ExpandHeight(true));
        m_rightScrollPos = EditorGUILayout.BeginScrollView(m_rightScrollPos);

        DrawSceneTargetSection();
        DrawBrushSettingsSection();
        DrawPresetAndFilterSection();
        DrawImportExportSection();
        DrawVoxelConvertSection();

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// シーンビュー上の編集対象オブジェクト・モード切替・サイズ・自動安息角設定セクションを描画します。
    /// </summary>
    private void DrawSceneTargetSection()
    {
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("シーンビュー編集・配置", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUI.BeginChangeCheck();
        int nextMode = GUILayout.Toolbar((int)m_sceneMode, SCENE_MODE_LABELS, GUILayout.Height(26f));
        if (EditorGUI.EndChangeCheck())
        {
            SetSceneMode((SceneInteractionMode)nextMode);
        }

        EditorGUILayout.Space(4f);

        EditorGUI.BeginChangeCheck();
        GameObject nextTarget = (GameObject)EditorGUILayout.ObjectField(
            "対象オブジェクト",
            m_sceneCanvas.TargetObject,
            typeof(GameObject),
            true
        );
        if (EditorGUI.EndChangeCheck())
        {
            SwitchTargetObject(nextTarget);
        }

        m_syncWithHierarchySelection = EditorGUILayout.Toggle("選択オブジェクトに自動連動", m_syncWithHierarchySelection);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("シーンに新規作成"))
        {
            SaveStateToTargetHolder();
            m_sceneCanvas.CreateSceneTargetObject(m_canvasData, m_areaSizeXZ, m_maxHeight);
            SaveStateToTargetHolder();
            MarkDirty(false);
        }
        using (new EditorGUI.DisabledScope(!m_sceneCanvas.HasValidTarget))
        {
            if (GUILayout.Button("シーンでフォーカス", GUILayout.Width(120f)))
            {
                m_sceneCanvas.FocusSceneCameraOnTarget(m_areaSizeXZ, m_maxHeight);
            }
        }
        EditorGUILayout.EndHorizontal();

        if (!m_sceneCanvas.HasValidTarget)
        {
            EditorGUILayout.HelpBox("「シーンに新規作成」を押すか、シーン上の GameObject を割り当てると設定と形状がそのオブジェクトに保存されます。", MessageType.Info);
        }
        else if (!m_sceneCanvas.TargetObject.activeInHierarchy)
        {
            EditorGUILayout.HelpBox("対象オブジェクトが現在非表示になっています。", MessageType.Info);
            if (GUILayout.Button("再表示して再編集する", GUILayout.Height(24f)))
            {
                GameObject target = m_sceneCanvas.TargetObject;
                Undo.RecordObject(target, "Show Sand Heightmap Canvas");
                target.SetActive(true);
                Selection.activeGameObject = target;
                SetSceneMode(SceneInteractionMode.MODE_PAINT);
                MarkDirty(false);
                m_sceneCanvas.FocusSceneCameraOnTarget(m_areaSizeXZ, m_maxHeight);
            }
        }
        else if (Application.isPlaying)
        {
            EditorGUILayout.HelpBox("プレイモード中はシーンビュー直接ペイントが一時停止します。", MessageType.Warning);
        }

        EditorGUILayout.Space(4f);
        EditorGUI.BeginChangeCheck();
        m_areaSizeXZ = EditorGUILayout.Vector2Field("サイズ X / Z (m)", m_areaSizeXZ);
        m_areaSizeXZ.x = Mathf.Max(1f, m_areaSizeXZ.x);
        m_areaSizeXZ.y = Mathf.Max(1f, m_areaSizeXZ.y);
        m_maxHeight = EditorGUILayout.Slider("最大高さ (m)", m_maxHeight, 0.5f, 30f);
        if (EditorGUI.EndChangeCheck())
        {
            m_canvasData.MarkAllDirtyForSettle();
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }

        EditorGUI.BeginChangeCheck();
        m_reposeAngle = EditorGUILayout.Slider("安息角 (度)", m_reposeAngle, 10f, 60f);
        if (EditorGUI.EndChangeCheck())
        {
            SaveStateToTargetHolder();
            if (m_autoSettle)
            {
                m_canvasData.MarkAllDirtyForSettle();
                m_isAutoSettling = true;
            }
        }

        EditorGUILayout.Space(2f);
        EditorGUI.BeginChangeCheck();
        bool nextAutoSettle = GUILayout.Toggle(m_autoSettle, "常に安息角で自動的に崩す", GUI.skin.button, GUILayout.Height(24f));
        if (EditorGUI.EndChangeCheck())
        {
            m_autoSettle = nextAutoSettle;
            if (m_autoSettle)
            {
                m_canvasData.RecordUndoSnapshot();
                m_canvasData.MarkAllDirtyForSettle();
                m_isAutoSettling = true;
            }
            else
            {
                m_isAutoSettling = false;
            }
            SaveStateToTargetHolder();
            SceneView.RepaintAll();
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// ブラシ設定セクションを描画します。
    /// </summary>
    private void DrawBrushSettingsSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("ブラシ設定 (Ctrl+左ドラッグ: 横=半径 / 縦=強さ)", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        m_brushRadius = EditorGUILayout.Slider("半径", m_brushRadius, BRUSH_RADIUS_MIN, BRUSH_RADIUS_MAX);
        m_brushStrength = EditorGUILayout.Slider("強さ", m_brushStrength, BRUSH_STRENGTH_MIN, BRUSH_STRENGTH_MAX);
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
    /// プリセット生成および全体加工セクション（長押し連続スムース含む）を描画します。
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
            m_isAutoSettling = false;
            SaveStateToTargetHolder();
            MarkDirty(false);
        }
        if (GUILayout.Button("円錐プリセット"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.GenerateConePreset(0.85f, 0.42f);
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUI.BeginChangeCheck();
        m_noiseFrequency = EditorGUILayout.Slider("砂丘ノイズ密度", m_noiseFrequency, 1f, 8f);
        EditorGUILayout.BeginHorizontal();
        m_noiseSeed = EditorGUILayout.FloatField("シード", m_noiseSeed);
        if (GUILayout.Button("ランダム", GUILayout.Width(64f)))
        {
            m_noiseSeed = Random.Range(0f, 999f);
        }
        EditorGUILayout.EndHorizontal();
        if (EditorGUI.EndChangeCheck())
        {
            SaveStateToTargetHolder();
        }

        if (GUILayout.Button("砂丘ノイズを生成"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.GenerateDunesPreset(m_noiseFrequency, 0.85f, m_noiseSeed, true);
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("全体加工", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        DrawContinuousGlobalSmoothButton();
        if (GUILayout.Button("安息角で崩す (一括)"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.ApplyFastSettle(m_reposeAngle, m_areaSizeXZ, m_maxHeight, MANUAL_SETTLE_SWEEP_PAIRS, true);
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginChangeCheck();
        m_edgeFadeMargin = EditorGUILayout.Slider("外周フェード幅", m_edgeFadeMargin, 0.02f, 0.35f);
        if (EditorGUI.EndChangeCheck())
        {
            SaveStateToTargetHolder();
        }
        if (GUILayout.Button("適用", GUILayout.Width(48f)))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.ApplyEdgeFade(m_edgeFadeMargin);
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("高さ正規化 (最大1.0)"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.NormalizeHeights();
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }
        if (GUILayout.Button("高さを反転"))
        {
            m_canvasData.RecordUndoSnapshot();
            m_canvasData.InvertHeights();
            SaveStateToTargetHolder();
            MarkDirty(m_autoSettle);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// 押している間ずっと連続で全体を滑らかにするボタンを描画・処理します。
    /// </summary>
    private void DrawContinuousGlobalSmoothButton()
    {
        GUIContent label = new GUIContent("全体を滑らかに (長押し)", "ボタンを押している間、連続的に全体を滑らかにします");
        Rect btnRect = GUILayoutUtility.GetRect(label, GUI.skin.button);
        Event evt = Event.current;

        if (evt.type == EventType.MouseDown && evt.button == 0 && btnRect.Contains(evt.mousePosition))
        {
            m_canvasData.RecordUndoSnapshot();
            m_isHoldingGlobalSmooth = true;
            m_canvasData.ApplyGlobalSmooth(1);
            m_nextGlobalSmoothTime = EditorApplication.timeSinceStartup + GLOBAL_SMOOTH_INTERVAL;
            MarkDirty(m_autoSettle);
            evt.Use();
        }
        else if (m_isHoldingGlobalSmooth && (evt.rawType == EventType.MouseUp || evt.type == EventType.Ignore))
        {
            m_isHoldingGlobalSmooth = false;
            SaveStateToTargetHolder();
            Repaint();
        }

        GUI.Toggle(btnRect, m_isHoldingGlobalSmooth, label, GUI.skin.button);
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
            SaveStateToTargetHolder();
            MarkDirty(false);
        }

        EditorGUILayout.Space(4f);
        m_importTexture = (Texture2D)EditorGUILayout.ObjectField("既存ハイトマップ", m_importTexture, typeof(Texture2D), false);
        using (new EditorGUI.DisabledScope(m_importTexture == null))
        {
            if (GUILayout.Button("既存テクスチャをキャンバスへ読み込む"))
            {
                if (SandHeightmapExporter.ImportHeightmapTexture(m_importTexture, m_canvasData))
                {
                    SaveStateToTargetHolder();
                    MarkDirty(m_autoSettle);
                }
            }
        }

        EditorGUILayout.Space(6f);
        EditorGUI.BeginChangeCheck();
        m_exportFileName = EditorGUILayout.TextField("出力ファイル名", m_exportFileName);
        if (EditorGUI.EndChangeCheck())
        {
            SaveStateToTargetHolder();
        }

        if (GUILayout.Button("ハイトマップを PNG 書き出し", GUILayout.Height(28f)))
        {
            SaveStateToTargetHolder();
            SandHeightmapExporter.ExportHeightmapPng(m_canvasData, m_exportFileName);
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// 作成した形状・サイズからボクセル砂山オブジェクトへ変換するセクションを描画します。
    /// </summary>
    private void DrawVoxelConvertSection()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("ボクセル砂山オブジェクトへ変換", EditorStyles.boldLabel);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        bool canConvert = SandHeightmapVoxelConverter.IsVoxelComponentAvailable();
        if (!canConvert)
        {
            EditorGUILayout.HelpBox("プロジェクト内に MarchingCubesMountain が見つからないため変換できません。", MessageType.Warning);
        }

        m_convertVoxelDensity = EditorGUILayout.Slider("ボクセル密度 (分割/m)", m_convertVoxelDensity, 1f, 20f);
        m_convertSandMaterial = (Material)EditorGUILayout.ObjectField("砂山マテリアル (任意)", m_convertSandMaterial, typeof(Material), false);
        m_convertAddSandEffects = EditorGUILayout.Toggle("SandEffects も追加", m_convertAddSandEffects);
        m_convertHideSourceObject = EditorGUILayout.Toggle("変換後に元オブジェクトを非表示", m_convertHideSourceObject);

        EditorGUILayout.Space(4f);
        using (new EditorGUI.DisabledScope(!canConvert))
        {
            if (GUILayout.Button("ハイト画像を保存してボクセルオブジェクトへ変換", GUILayout.Height(32f)))
            {
                ExecuteConvertToVoxelObject();
            }
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(8f);
    }

    /// <summary>
    /// 現在の編集状態を保存し、PNG 書き出し先を選択した上でボクセル砂山オブジェクトを生成します。
    /// </summary>
    private void ExecuteConvertToVoxelObject()
    {
        SaveStateToTargetHolder();

        var options = new SandHeightmapVoxelConverter.VoxelConvertOptions
        {
            m_areaSizeXZ = m_areaSizeXZ,
            m_maxHeight = m_maxHeight,
            m_voxelDensity = m_convertVoxelDensity,
            m_reposeAngle = m_reposeAngle,
            m_sandMaterial = m_convertSandMaterial,
            m_addSandEffects = m_convertAddSandEffects,
            m_hideSourceObject = m_convertHideSourceObject,
            m_exportFileName = m_exportFileName
        };

        GameObject sourceObj = m_sceneCanvas != null && m_sceneCanvas.HasValidTarget
            ? m_sceneCanvas.TargetObject
            : null;

        GameObject createdVoxel = SandHeightmapVoxelConverter.ConvertToVoxelObject(m_canvasData, sourceObj, options);
        if (createdVoxel != null)
        {
            Tools.hidden = false;
            m_isPaintingScene = false;
            m_isResizingBrushScene = false;
            Repaint();
            SceneView.RepaintAll();
        }
    }

    // ---- 2D キャンバス入力・ガイド描画 ----
    /// <summary>
    /// 2D キャンバス上のマウス操作（ペイント / Alt滑らか / Ctrl半径・強さ調整・スポイト）を処理します。
    /// </summary>
    private void HandleCanvas2DMouseInput(Rect canvasRect)
    {
        Event evt = Event.current;
        bool isInside = canvasRect.Contains(evt.mousePosition);

        if (isInside && !m_isResizingBrush2D)
        {
            Vector2 uv = ConvertMouseToUv(evt.mousePosition, canvasRect);
            m_hoveredHeight = m_canvasData.SampleBilinear(uv.x, uv.y);

            if (evt.type == EventType.MouseMove)
            {
                Repaint();
            }
        }
        else if (!m_isPainting2D && !m_isResizingBrush2D && !m_hasSceneHover)
        {
            m_hoveredHeight = -1f;
        }

        if (evt.type == EventType.MouseDown && evt.button == 0 && isInside)
        {
            Vector2 uv = ConvertMouseToUv(evt.mousePosition, canvasRect);

            if (evt.control || evt.command)
            {
                BeginBrushResize(evt.mousePosition, uv, false);
                evt.Use();
                Repaint();
                return;
            }

            if (evt.alt)
            {
                m_canvasData.RecordUndoSnapshot();
                m_isPainting2D = true;
                m_isAltSmoothing2D = true;
                m_lastPaintUv2D = uv;
                ApplyStrokeAt(uv, false, true);
                evt.Use();
                return;
            }

            if (m_currentTool == SandHeightmapCanvasData.SandBrushTool.TOOL_EYEDROPPER)
            {
                PickHeightAt(uv);
                evt.Use();
                Repaint();
                return;
            }

            m_canvasData.RecordUndoSnapshot();
            m_isPainting2D = true;
            m_isAltSmoothing2D = false;
            m_lastPaintUv2D = uv;
            ApplyStrokeAt(uv, evt.shift, false);
            evt.Use();
        }
        else if (evt.type == EventType.MouseDrag && evt.button == 0)
        {
            if (m_isResizingBrush2D)
            {
                UpdateBrushResize(evt.mousePosition);
                Repaint();
                SceneView.RepaintAll();
                evt.Use();
                return;
            }

            if (m_isPainting2D)
            {
                Vector2 currentUv = ConvertMouseToUv(evt.mousePosition, canvasRect);
                bool forceSmooth = m_isAltSmoothing2D || evt.alt;
                ApplyInterpolatedStroke(m_lastPaintUv2D, currentUv, evt.shift, forceSmooth);
                m_lastPaintUv2D = currentUv;
                evt.Use();
            }
        }
        else if ((evt.rawType == EventType.MouseUp && evt.button == 0) || evt.type == EventType.Ignore)
        {
            if (m_isResizingBrush2D)
            {
                EndBrushResize(false);
                Repaint();
                SceneView.RepaintAll();
            }
            else if (m_isPainting2D)
            {
                m_isPainting2D = false;
                m_isAltSmoothing2D = false;
                SaveStateToTargetHolder();
                Repaint();
            }
        }
    }

    // ---- 共通ブラシ・半径/強さ調整・スポイト処理 ----
    /// <summary>
    /// ドラッグによるブラシ半径（横）・強さ（縦）の調整を開始します。
    /// </summary>
    private void BeginBrushResize(Vector2 mousePos, Vector2 anchorUv, bool isSceneView)
    {
        m_resizeStartMousePos = mousePos;
        m_resizeStartRadius = m_brushRadius;
        m_resizeStartStrength = m_brushStrength;
        m_resizeAnchorUv = anchorUv;
        m_resizeHasDragged = false;

        if (isSceneView)
        {
            m_isResizingBrushScene = true;
        }
        else
        {
            m_isResizingBrush2D = true;
        }
    }

    /// <summary>
    /// 横方向ドラッグでブラシ半径、縦方向ドラッグ（上＝強・下＝弱）でブラシ強さを更新します。
    /// </summary>
    private void UpdateBrushResize(Vector2 currentMousePos)
    {
        Vector2 delta = currentMousePos - m_resizeStartMousePos;
        if (delta.magnitude >= DRAG_START_THRESHOLD_PX)
        {
            m_resizeHasDragged = true;
        }

        if (m_resizeHasDragged)
        {
            m_brushRadius = Mathf.Clamp(
                m_resizeStartRadius + delta.x * BRUSH_RESIZE_SENSITIVITY,
                BRUSH_RADIUS_MIN,
                BRUSH_RADIUS_MAX
            );

            m_brushStrength = Mathf.Clamp(
                m_resizeStartStrength - delta.y * BRUSH_STRENGTH_SENSITIVITY,
                BRUSH_STRENGTH_MIN,
                BRUSH_STRENGTH_MAX
            );
        }
    }

    /// <summary>
    /// ブラシ調整を終了します。ドラッグが発生しなかった場合はスポイトとして高さを取得します。
    /// </summary>
    private void EndBrushResize(bool isSceneView)
    {
        if (isSceneView)
        {
            m_isResizingBrushScene = false;
        }
        else
        {
            m_isResizingBrush2D = false;
        }

        if (!m_resizeHasDragged)
        {
            PickHeightAt(m_resizeAnchorUv);
        }
    }

    /// <summary>
    /// 指定 UV 位置の高さを平坦化の目標高さとして吸い取ります。
    /// </summary>
    private void PickHeightAt(Vector2 uv)
    {
        m_flattenTargetHeight = m_canvasData.SampleBilinear(uv.x, uv.y);
        m_currentTool = SandHeightmapCanvasData.SandBrushTool.TOOL_FLATTEN;
    }

    /// <summary>
    /// ドラッグ間の距離を補間しながら滑らかにブラシを適用します。
    /// </summary>
    private void ApplyInterpolatedStroke(Vector2 fromUv, Vector2 toUv, bool invertTool, bool forceSmooth)
    {
        float dist = Vector2.Distance(fromUv, toUv);
        float step = Mathf.Max(0.004f, m_brushRadius * STROKE_STEP_RATIO);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dist / step));

        for (int i = 1; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(fromUv, toUv, (float)i / steps);
            ApplyStrokeAt(p, invertTool, forceSmooth);
        }
    }

    /// <summary>
    /// 指定 UV 位置に現在のツール（Alt時は滑らか、Shift時は盛る/削る反転）を適用します。
    /// </summary>
    private void ApplyStrokeAt(Vector2 uv, bool invertTool, bool forceSmooth)
    {
        SandHeightmapCanvasData.SandBrushTool tool = m_currentTool;

        if (forceSmooth)
        {
            tool = SandHeightmapCanvasData.SandBrushTool.TOOL_SMOOTH;
        }
        else if (invertTool)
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

        if (m_autoSettle)
        {
            m_canvasData.ApplyFastSettle(m_reposeAngle, m_areaSizeXZ, m_maxHeight, 1, false);
        }

        MarkDirty(m_autoSettle);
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
    /// 2D キャンバス上にブラシ範囲（および調整中の強さ内側円）のカーソルを描画します。
    /// </summary>
    private void DrawBrushCursor2D(Rect canvasRect)
    {
        Event evt = Event.current;
        if (evt.type != EventType.Repaint)
        {
            return;
        }

        bool showCursor = m_isResizingBrush2D || canvasRect.Contains(evt.mousePosition);
        if (!showCursor)
        {
            return;
        }

        float radiusPx = m_brushRadius * canvasRect.width;
        Vector2 uv = m_isResizingBrush2D ? m_resizeAnchorUv : ConvertMouseToUv(evt.mousePosition, canvasRect);

        Color cursorColor;
        if (m_isResizingBrush2D)
        {
            cursorColor = new Color(1f, 0.88f, 0.2f, 0.95f);
        }
        else if (m_isAltSmoothing2D || evt.alt)
        {
            cursorColor = new Color(0.25f, 0.78f, 1f, 0.95f);
        }
        else if (evt.shift)
        {
            cursorColor = new Color(1f, 0.4f, 0.3f, 0.95f);
        }
        else
        {
            cursorColor = new Color(1f, 1f, 1f, 0.9f);
        }

        Handles.BeginGUI();
        Handles.color = cursorColor;
        DrawSingleCursorDisc(canvasRect, uv, radiusPx);

        if (m_isResizingBrush2D)
        {
            Handles.color = new Color(1f, 0.55f, 0.15f, 0.9f);
            DrawSingleCursorDisc(canvasRect, uv, radiusPx * Mathf.Clamp01(m_brushStrength));
        }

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
    /// Undo を実行して保存状態と2D・シーンビュー両方を更新します。
    /// </summary>
    private void ExecuteUndo()
    {
        if (m_canvasData.TryUndo())
        {
            m_isAutoSettling = false;
            SaveStateToTargetHolder();
            MarkDirty(false);
        }
    }

    /// <summary>
    /// Redo を実行して保存状態と2D・シーンビュー両方を更新します。
    /// </summary>
    private void ExecuteRedo()
    {
        if (m_canvasData.TryRedo())
        {
            m_isAutoSettling = false;
            SaveStateToTargetHolder();
            MarkDirty(false);
        }
    }

    /// <summary>
    /// 2D テクスチャとシーンオブジェクトのメッシュ更新を予約して再描画します。
    /// </summary>
    private void MarkDirty(bool triggerAutoSettle)
    {
        m_isVisualDirty = true;
        if (triggerAutoSettle)
        {
            m_isAutoSettling = true;
        }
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