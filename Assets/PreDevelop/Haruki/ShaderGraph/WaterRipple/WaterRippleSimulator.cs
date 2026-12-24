using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ターゲット周辺に追従する2D波動方程式シミュレーションをGPUで実行し、
/// 水面シェーダーへ波紋ハイトマップを供給します。
/// </summary>
[DefaultExecutionOrder(200)]
public sealed class WaterRippleSimulator : MonoBehaviour
{
    // 1ステップあたりに処理できる最大スタンプ数
    private const int MAX_STAMPS_PER_STEP = 32;

    // シミュレーション用シェーダー名
    private const string SIMULATION_SHADER_NAME = "Hidden/WaterRippleSimulation";

    // RenderTexture の最小解像度
    private const int MIN_RESOLUTION = 64;

    // RenderTexture の最大解像度
    private const int MAX_RESOLUTION = 1024;

    // CFL安定条件を満たす波速度二乗の上限値
    private const float MAX_SAFE_WAVE_SPEED_SQ = 0.46f;

    // ゼロ除算防止用の最小正値
    private const float MIN_POSITIVE_VALUE = 0.001f;

    // スタンプ有効判定の最小しきい値
    private const float MIN_STAMP_EPSILON = 0.0001f;

    // シミュレーション領域外判定時の半径マージン倍率
    private const float STAMP_CULL_RADIUS_MULTIPLIER = 2.5f;

    // シミュレーション領域外判定時の追加UVマージン
    private const float STAMP_CULL_UV_MARGIN = 0.05f;

    // UV空間の中心オフセット
    private const float UV_CENTER_OFFSET = 0.5f;

    // ガウス型波紋モード値
    private const float MODE_GAUSSIAN = 0.0f;

    // リング型衝撃波モード値
    private const float MODE_RING = 1.0f;

    // デフォルトのリング幅比率
    private const float DEFAULT_RING_THICKNESS_RATIO = 0.25f;

    // リング幅比率の最小値
    private const float MIN_RING_THICKNESS_RATIO = 0.1f;

    // リング幅比率の最大値
    private const float MAX_RING_THICKNESS_RATIO = 1.0f;

    // ギズモ表示用の高さ厚み
    private const float GIZMO_BOX_HEIGHT = 0.05f;

    // グローバルシェーダープロパティID：波紋ハイトマップ
    private static readonly int WATER_RIPPLE_TEX_ID = Shader.PropertyToID("_WaterRippleTex");

    // グローバルシェーダープロパティID：シミュレーション領域情報
    private static readonly int WATER_RIPPLE_AREA_ID = Shader.PropertyToID("_WaterRippleArea");

    // グローバルシェーダープロパティID：水面高さ・フェード情報
    private static readonly int WATER_RIPPLE_PARAMS_ID = Shader.PropertyToID("_WaterRippleParams");

    // シミュレーションシェーダープロパティID：UVシフト量
    private static readonly int UV_SHIFT_ID = Shader.PropertyToID("_UvShift");

    // シミュレーションシェーダープロパティID：波速度の二乗
    private static readonly int WAVE_SPEED_SQ_ID = Shader.PropertyToID("_WaveSpeedSq");

    // シミュレーションシェーダープロパティID：エネルギー減衰率
    private static readonly int DAMPING_ID = Shader.PropertyToID("_Damping");

    // シミュレーションシェーダープロパティID：境界吸収幅
    private static readonly int BORDER_WIDTH_ID = Shader.PropertyToID("_BorderWidth");

    // シミュレーションシェーダープロパティID：スタンプ数
    private static readonly int STAMP_COUNT_ID = Shader.PropertyToID("_StampCount");

    // シミュレーションシェーダープロパティID：スタンプ線分配列
    private static readonly int STAMP_SEGMENTS_ID = Shader.PropertyToID("_StampSegments");

    // シミュレーションシェーダープロパティID：スタンプパラメータ配列
    private static readonly int STAMP_PARAMS_ID = Shader.PropertyToID("_StampParams");

    // ギズモ表示色
    private static readonly Color GIZMO_COLOR = new Color(0.2f, 0.85f, 1.0f, 0.8f);

    /// <summary>
    /// 1件分の波紋スタンプ入力データ。
    /// </summary>
    private struct RippleStamp
    {
        // 線分の開始ワールド座標
        public Vector3 m_startWorldPos;

        // 線分の終了ワールド座標
        public Vector3 m_endWorldPos;

        // 波紋の半径（メートル）
        public float m_radiusMeters;

        // 波紋の強度
        public float m_strength;

        // 波紋モード（0：ガウス、1：リング）
        public float m_mode;

        // リング型波紋の幅比率
        public float m_ringThicknessRatio;
    }

    // 現在アクティブなシミュレーターインスタンス
    private static WaterRippleSimulator m_activeInstance;

    // シミュレーション領域が追従する対象
    [Header("References")]
    [SerializeField, Tooltip("シミュレーション領域が追従する対象（未指定時はPlayerMonitorまたはMainCameraを自動検索）")]
    private Transform m_followTarget;

    // 波動シミュレーション用シェーダー
    [SerializeField, Tooltip("波動シミュレーション用シェーダー（未指定時はHidden/WaterRippleSimulationを自動検索）")]
    private Shader m_simulationShader;

    // シミュレーション用RenderTextureの解像度
    [Header("Simulation Area")]
    [SerializeField, Range(MIN_RESOLUTION, MAX_RESOLUTION), Tooltip("シミュレーション用RenderTextureの解像度")]
    private int m_resolution = 512;

    // 追従するシミュレーション領域の1辺の長さ（メートル）
    [SerializeField, Min(2.0f), Tooltip("追従するシミュレーション領域の1辺の長さ（メートル）")]
    private float m_areaSize = 24.0f;

    // 水面のワールドY座標
    [SerializeField, Tooltip("水面のワールドY座標")]
    private float m_waterSurfaceY = 0.0f;

    // 水面Yから離れた面で波紋法線をフェードアウトさせる距離（メートル）
    [SerializeField, Min(0.05f), Tooltip("水面Yから離れた面で波紋法線をフェードアウトさせる距離（メートル）")]
    private float m_heightFadeRange = 0.5f;

    // シミュレーション領域外周でのフェード幅（UV比率）
    [SerializeField, Range(0.02f, 0.25f), Tooltip("シミュレーション領域外周でのフェード幅（UV比率）")]
    private float m_edgeFadeWidth = 0.1f;

    // 波の伝播速度係数
    [Header("Wave Physics")]
    [SerializeField, Range(0.05f, 0.68f), Tooltip("波の伝播速度係数（内部で二乗してCFL安定範囲0.46以下に制限）")]
    private float m_waveSpeed = 0.55f;

    // 1ステップごとのエネルギー減衰率
    [SerializeField, Range(0.85f, 0.998f), Tooltip("1ステップごとのエネルギー減衰率（高いほど波が長く残る）")]
    private float m_damping = 0.975f;

    // シミュレーション領域外周の波吸収マージン（UV比率）
    [SerializeField, Range(0.02f, 0.2f), Tooltip("シミュレーション領域外周の波吸収マージン（UV比率）")]
    private float m_borderAbsorptionWidth = 0.08f;

    // 波動シミュレーションの固定更新周波数（Hz）
    [SerializeField, Range(30.0f, 120.0f), Tooltip("波動シミュレーションの固定更新周波数（Hz）")]
    private float m_simulationHz = 60.0f;

    // 1フレームあたりの最大サブステップ数
    [SerializeField, Range(1, 6), Tooltip("1フレームあたりの最大サブステップ数")]
    private int m_maxStepsPerFrame = 3;

    // 波動計算用マテリアル
    private Material m_simulationMaterial;

    // ピンポン用RenderTexture A
    private RenderTexture m_rtA;

    // ピンポン用RenderTexture B
    private RenderTexture m_rtB;

    // 現在読み込み側として使用するRTがAかどうか
    private bool m_readFromA = true;

    // テクセル単位にスナップされたシミュレーション中心XZ座標
    private Vector2 m_snappedCenterXZ;

    // 中心座標が初期化済みかどうか
    private bool m_hasInitializedCenter;

    // 固定ステップ更新用の経過時間アキュムレータ
    private float m_timeAccumulator;

    // 次のステップで注入する保留中スタンプ一覧
    private readonly List<RippleStamp> m_pendingStamps = new(MAX_STAMPS_PER_STEP);

    // シェーダー転送用の線分バッファ
    private readonly Vector4[] m_stampSegmentsBuffer = new Vector4[MAX_STAMPS_PER_STEP];

    // シェーダー転送用のパラメータバッファ
    private readonly Vector4[] m_stampParamsBuffer = new Vector4[MAX_STAMPS_PER_STEP];

    /// <summary>
    /// 現在アクティブなシミュレーターインスタンスを取得します。
    /// </summary>
    public static WaterRippleSimulator ActiveInstance => m_activeInstance;

    /// <summary>
    /// 水面のワールドY座標を取得します。
    /// </summary>
    public float WaterSurfaceY => m_waterSurfaceY;

    /// <summary>
    /// シミュレーション領域の1辺の長さ（メートル）を取得します。
    /// </summary>
    public float AreaSize => m_areaSize;

    /// <summary>
    /// 現在出力中の波紋RenderTextureを取得します。
    /// </summary>
    public RenderTexture CurrentRippleTexture => m_readFromA ? m_rtA : m_rtB;

    private void OnEnable()
    {
        // アクティブインスタンスの登録とリソース初期化
        m_activeInstance = this;
        ResolveFollowTarget();
        InitializeResources();
        ResetCenterToTarget();
        PushGlobalShaderProperties();
    }

    private void OnDisable()
    {
        // アクティブ参照の解除
        if (m_activeInstance == this)
        {
            m_activeInstance = null;
        }

        // グローバル変数とGPUリソースの解放
        ClearGlobalShaderProperties();
        ReleaseResources();
        m_pendingStamps.Clear();
        m_hasInitializedCenter = false;
        m_timeAccumulator = 0.0f;
    }

    private void LateUpdate()
    {
        if (m_simulationMaterial == null || m_rtA == null || m_rtB == null)
        {
            return;
        }

        ResolveFollowTarget();

        // 固定周波数で波動シミュレーションを進行
        float stepDelta = 1.0f / Mathf.Max(m_simulationHz, 1.0f);
        m_timeAccumulator += Mathf.Min(Time.deltaTime, stepDelta * m_maxStepsPerFrame);

        int steps = 0;
        while (m_timeAccumulator >= stepDelta && steps < m_maxStepsPerFrame)
        {
            m_timeAccumulator -= stepDelta;
            bool shouldInjectStamps = (steps == 0);
            StepSimulation(shouldInjectStamps);
            steps++;
        }

        PushGlobalShaderProperties();
    }

    /// <summary>
    /// 1点の円形波紋を追加します。
    /// </summary>
    /// <param name="worldPosition">波紋の中心ワールド座標。</param>
    /// <param name="radiusMeters">波紋の半径（メートル）。</param>
    /// <param name="strength">波紋の強度（負で押し下げ、正で押し上げ）。</param>
    public void AddPointRipple(Vector3 worldPosition, float radiusMeters, float strength)
    {
        EnqueueStamp(new RippleStamp
        {
            m_startWorldPos = worldPosition,
            m_endWorldPos = worldPosition,
            m_radiusMeters = radiusMeters,
            m_strength = strength,
            m_mode = MODE_GAUSSIAN,
            m_ringThicknessRatio = DEFAULT_RING_THICKNESS_RATIO
        });
    }

    /// <summary>
    /// 2点間を結ぶ線分状の航跡波を追加します。
    /// </summary>
    /// <param name="startWorldPos">線分の開始ワールド座標。</param>
    /// <param name="endWorldPos">線分の終了ワールド座標。</param>
    /// <param name="radiusMeters">航跡の幅半径（メートル）。</param>
    /// <param name="strength">波紋の強度（負で押し下げ、正で押し上げ）。</param>
    public void AddStrokeRipple(Vector3 startWorldPos, Vector3 endWorldPos, float radiusMeters, float strength)
    {
        EnqueueStamp(new RippleStamp
        {
            m_startWorldPos = startWorldPos,
            m_endWorldPos = endWorldPos,
            m_radiusMeters = radiusMeters,
            m_strength = strength,
            m_mode = MODE_GAUSSIAN,
            m_ringThicknessRatio = DEFAULT_RING_THICKNESS_RATIO
        });
    }

    /// <summary>
    /// リング状の衝撃波を追加します。
    /// </summary>
    /// <param name="worldPosition">衝撃波の中心ワールド座標。</param>
    /// <param name="radiusMeters">リングの半径（メートル）。</param>
    /// <param name="strength">衝撃波の強度（負で押し下げ、正で押し上げ）。</param>
    /// <param name="ringThicknessRatio">半径に対するリング幅の比率。</param>
    public void AddRingRipple(
        Vector3 worldPosition,
        float radiusMeters,
        float strength,
        float ringThicknessRatio = DEFAULT_RING_THICKNESS_RATIO)
    {
        EnqueueStamp(new RippleStamp
        {
            m_startWorldPos = worldPosition,
            m_endWorldPos = worldPosition,
            m_radiusMeters = radiusMeters,
            m_strength = strength,
            m_mode = MODE_RING,
            m_ringThicknessRatio = Mathf.Clamp(
                ringThicknessRatio,
                MIN_RING_THICKNESS_RATIO,
                MAX_RING_THICKNESS_RATIO)
        });
    }

    /// <summary>
    /// アクティブなシミュレーターへ点波紋を追加します。
    /// </summary>
    /// <param name="worldPosition">波紋の中心ワールド座標。</param>
    /// <param name="radiusMeters">波紋の半径（メートル）。</param>
    /// <param name="strength">波紋の強度。</param>
    public static void EmitPoint(Vector3 worldPosition, float radiusMeters, float strength)
    {
        if (m_activeInstance != null)
        {
            m_activeInstance.AddPointRipple(worldPosition, radiusMeters, strength);
        }
    }

    /// <summary>
    /// アクティブなシミュレーターへ線分航跡を追加します。
    /// </summary>
    /// <param name="startWorldPos">線分の開始ワールド座標。</param>
    /// <param name="endWorldPos">線分の終了ワールド座標。</param>
    /// <param name="radiusMeters">航跡の幅半径（メートル）。</param>
    /// <param name="strength">波紋の強度。</param>
    public static void EmitStroke(Vector3 startWorldPos, Vector3 endWorldPos, float radiusMeters, float strength)
    {
        if (m_activeInstance != null)
        {
            m_activeInstance.AddStrokeRipple(startWorldPos, endWorldPos, radiusMeters, strength);
        }
    }

    /// <summary>
    /// アクティブなシミュレーターへリング衝撃波を追加します。
    /// </summary>
    /// <param name="worldPosition">衝撃波の中心ワールド座標。</param>
    /// <param name="radiusMeters">リングの半径（メートル）。</param>
    /// <param name="strength">衝撃波の強度。</param>
    /// <param name="ringThicknessRatio">半径に対するリング幅の比率。</param>
    public static void EmitRing(
        Vector3 worldPosition,
        float radiusMeters,
        float strength,
        float ringThicknessRatio = DEFAULT_RING_THICKNESS_RATIO)
    {
        if (m_activeInstance != null)
        {
            m_activeInstance.AddRingRipple(worldPosition, radiusMeters, strength, ringThicknessRatio);
        }
    }

    /// <summary>
    /// 追従対象の Transform を変更します。
    /// </summary>
    /// <param name="target">新しい追従対象。</param>
    public void SetFollowTarget(Transform target)
    {
        m_followTarget = target;
        ResetCenterToTarget();
    }

    /// <summary>
    /// 波紋バッファを静止状態へクリアします。
    /// </summary>
    public void ClearRipples()
    {
        ClearRenderTexture(m_rtA);
        ClearRenderTexture(m_rtB);
        m_pendingStamps.Clear();
    }

    /// <summary>
    /// 有効なスタンプ入力を保留キューへ追加します。
    /// </summary>
    /// <param name="stamp">追加する波紋スタンプ。</param>
    private void EnqueueStamp(RippleStamp stamp)
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        if (stamp.m_radiusMeters <= MIN_STAMP_EPSILON || Mathf.Abs(stamp.m_strength) <= MIN_STAMP_EPSILON)
        {
            return;
        }

        if (m_pendingStamps.Count >= MAX_STAMPS_PER_STEP)
        {
            return;
        }

        m_pendingStamps.Add(stamp);
    }

    /// <summary>
    /// 波動方程式を1ステップ進め、必要に応じて保留スタンプを注入します。
    /// </summary>
    /// <param name="shouldInjectStamps">保留中スタンプをこのステップで注入するかどうか。</param>
    private void StepSimulation(bool shouldInjectStamps)
    {
        // 追従中心を更新し、テクセル単位のUVシフト量を算出
        Vector2 previousCenterXZ = m_snappedCenterXZ;
        Vector2 nextCenterXZ = ComputeSnappedCenterXZ();

        if (!m_hasInitializedCenter)
        {
            previousCenterXZ = nextCenterXZ;
            m_hasInitializedCenter = true;
        }

        m_snappedCenterXZ = nextCenterXZ;

        float invAreaSize = 1.0f / Mathf.Max(m_areaSize, MIN_POSITIVE_VALUE);
        Vector2 uvShift = (nextCenterXZ - previousCenterXZ) * invAreaSize;

        // 保留スタンプをシミュレーションUV空間へ変換してバッファに詰める
        int stampCount = 0;
        if (shouldInjectStamps && m_pendingStamps.Count > 0)
        {
            int count = Mathf.Min(m_pendingStamps.Count, MAX_STAMPS_PER_STEP);
            for (int i = 0; i < count; i++)
            {
                RippleStamp stamp = m_pendingStamps[i];
                Vector2 startUv = ConvertWorldToSimUv(stamp.m_startWorldPos, nextCenterXZ, invAreaSize);
                Vector2 endUv = ConvertWorldToSimUv(stamp.m_endWorldPos, nextCenterXZ, invAreaSize);
                float radiusUv = stamp.m_radiusMeters * invAreaSize;

                if (IsOutsideSimulationArea(startUv, endUv, radiusUv))
                {
                    continue;
                }

                m_stampSegmentsBuffer[stampCount] = new Vector4(startUv.x, startUv.y, endUv.x, endUv.y);
                m_stampParamsBuffer[stampCount] = new Vector4(
                    radiusUv,
                    stamp.m_strength,
                    stamp.m_mode,
                    stamp.m_ringThicknessRatio);
                stampCount++;
            }

            m_pendingStamps.Clear();
        }

        // マテリアルへパラメータを設定し、GPU上で1ステップ更新
        float waveSpeedSq = Mathf.Min(m_waveSpeed * m_waveSpeed, MAX_SAFE_WAVE_SPEED_SQ);
        m_simulationMaterial.SetVector(UV_SHIFT_ID, new Vector4(uvShift.x, uvShift.y, 0.0f, 0.0f));
        m_simulationMaterial.SetFloat(WAVE_SPEED_SQ_ID, waveSpeedSq);
        m_simulationMaterial.SetFloat(DAMPING_ID, m_damping);
        m_simulationMaterial.SetFloat(BORDER_WIDTH_ID, m_borderAbsorptionWidth);
        m_simulationMaterial.SetInt(STAMP_COUNT_ID, stampCount);

        if (stampCount > 0)
        {
            m_simulationMaterial.SetVectorArray(STAMP_SEGMENTS_ID, m_stampSegmentsBuffer);
            m_simulationMaterial.SetVectorArray(STAMP_PARAMS_ID, m_stampParamsBuffer);
        }

        RenderTexture src = m_readFromA ? m_rtA : m_rtB;
        RenderTexture dst = m_readFromA ? m_rtB : m_rtA;

        Graphics.Blit(src, dst, m_simulationMaterial, 0);
        m_readFromA = !m_readFromA;
    }

    /// <summary>
    /// 追従対象のXZ座標を1テクセル単位へスナップして返します。
    /// </summary>
    /// <returns>テクセルスナップ済みの中心XZ座標。</returns>
    private Vector2 ComputeSnappedCenterXZ()
    {
        Vector3 targetPos = m_followTarget != null ? m_followTarget.position : transform.position;
        float texelWorldSize = Mathf.Max(m_areaSize, MIN_POSITIVE_VALUE) / Mathf.Max(m_resolution, 1);

        // テクセル単位でスナップすることで移動追従時のぼけを防ぐ
        float snappedX = Mathf.Round(targetPos.x / texelWorldSize) * texelWorldSize;
        float snappedZ = Mathf.Round(targetPos.z / texelWorldSize) * texelWorldSize;
        return new Vector2(snappedX, snappedZ);
    }

    /// <summary>
    /// ワールド座標をシミュレーションRenderTextureのUV座標へ変換します。
    /// </summary>
    /// <param name="worldPos">変換対象のワールド座標。</param>
    /// <param name="centerXZ">シミュレーション中心XZ座標。</param>
    /// <param name="invAreaSize">領域サイズの逆数。</param>
    /// <returns>シミュレーションUV座標。</returns>
    private static Vector2 ConvertWorldToSimUv(Vector3 worldPos, Vector2 centerXZ, float invAreaSize)
    {
        return new Vector2(
            (worldPos.x - centerXZ.x) * invAreaSize + UV_CENTER_OFFSET,
            (worldPos.z - centerXZ.y) * invAreaSize + UV_CENTER_OFFSET);
    }

    /// <summary>
    /// スタンプ線分の両端がシミュレーション領域外かどうかを判定します。
    /// </summary>
    /// <param name="startUv">開始UV座標。</param>
    /// <param name="endUv">終了UV座標。</param>
    /// <param name="radiusUv">UV空間での半径。</param>
    /// <returns>
    /// true：両端とも領域外です。
    /// false：領域内に含まれます。
    /// </returns>
    private static bool IsOutsideSimulationArea(Vector2 startUv, Vector2 endUv, float radiusUv)
    {
        float margin = radiusUv * STAMP_CULL_RADIUS_MULTIPLIER + STAMP_CULL_UV_MARGIN;
        bool isStartOutside =
            startUv.x < -margin || startUv.x > 1.0f + margin ||
            startUv.y < -margin || startUv.y > 1.0f + margin;
        bool isEndOutside =
            endUv.x < -margin || endUv.x > 1.0f + margin ||
            endUv.y < -margin || endUv.y > 1.0f + margin;
        return isStartOutside && isEndOutside;
    }

    /// <summary>
    /// 追従中心座標を現在のターゲット位置へリセットします。
    /// </summary>
    private void ResetCenterToTarget()
    {
        m_snappedCenterXZ = ComputeSnappedCenterXZ();
        m_hasInitializedCenter = true;
    }

    /// <summary>
    /// 未指定の追従対象を PlayerMonitor または MainCamera から自動補完します。
    /// </summary>
    private void ResolveFollowTarget()
    {
        if (m_followTarget != null)
        {
            return;
        }

        PlayerMonitor playerMonitor = FindAnyObjectByType<PlayerMonitor>();
        if (playerMonitor != null)
        {
            m_followTarget = playerMonitor.transform;
            return;
        }

        if (Camera.main != null)
        {
            m_followTarget = Camera.main.transform;
        }
    }

    /// <summary>
    /// 波動計算用マテリアルとピンポンRenderTextureを生成します。
    /// </summary>
    private void InitializeResources()
    {
        ReleaseResources();

        Shader shader = m_simulationShader != null
            ? m_simulationShader
            : Shader.Find(SIMULATION_SHADER_NAME);

        if (shader == null)
        {
            Debug.LogError(
                $"[{nameof(WaterRippleSimulator)}] シェーダー '{SIMULATION_SHADER_NAME}' が見つかりません。" +
                "Inspector の Simulation Shader へ WaterRippleSimulation.shader を割り当ててください。",
                this);
            return;
        }

        m_simulationMaterial = new Material(shader)
        {
            hideFlags = HideFlags.HideAndDontSave
        };

        int resolution = Mathf.Clamp(m_resolution, MIN_RESOLUTION, MAX_RESOLUTION);
        m_rtA = CreateSimulationRenderTexture(resolution, "WaterRippleRT_A");
        m_rtB = CreateSimulationRenderTexture(resolution, "WaterRippleRT_B");
        ClearRenderTexture(m_rtA);
        ClearRenderTexture(m_rtB);
        m_readFromA = true;
    }

    /// <summary>
    /// 波動シミュレーション用の符号付き浮動小数点RenderTextureを作成します。
    /// </summary>
    /// <param name="resolution">解像度（縦横共通）。</param>
    /// <param name="rtName">RenderTextureの識別名。</param>
    /// <returns>生成された RenderTexture。</returns>
    private static RenderTexture CreateSimulationRenderTexture(int resolution, string rtName)
    {
        RenderTextureFormat format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGHalf)
            ? RenderTextureFormat.RGHalf
            : RenderTextureFormat.ARGBHalf;

        var rt = new RenderTexture(resolution, resolution, 0, format, RenderTextureReadWrite.Linear)
        {
            name = rtName,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false,
            hideFlags = HideFlags.HideAndDontSave
        };
        rt.Create();
        return rt;
    }

    /// <summary>
    /// 指定した RenderTexture を黒（高さ0）でクリアします。
    /// </summary>
    /// <param name="rt">クリア対象の RenderTexture。</param>
    private static void ClearRenderTexture(RenderTexture rt)
    {
        if (rt == null)
        {
            return;
        }

        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = previousActive;
    }

    /// <summary>
    /// 動的生成したマテリアルとRenderTextureを破棄します。
    /// </summary>
    private void ReleaseResources()
    {
        if (m_simulationMaterial != null)
        {
            Destroy(m_simulationMaterial);
            m_simulationMaterial = null;
        }

        if (m_rtA != null)
        {
            m_rtA.Release();
            Destroy(m_rtA);
            m_rtA = null;
        }

        if (m_rtB != null)
        {
            m_rtB.Release();
            Destroy(m_rtB);
            m_rtB = null;
        }
    }

    /// <summary>
    /// 現在の波紋テクスチャと領域情報をグローバルシェーダープロパティへ反映します。
    /// </summary>
    private void PushGlobalShaderProperties()
    {
        RenderTexture currentRt = CurrentRippleTexture;
        if (currentRt == null)
        {
            ClearGlobalShaderProperties();
            return;
        }

        float invAreaSize = 1.0f / Mathf.Max(m_areaSize, MIN_POSITIVE_VALUE);
        float texelSizeUv = 1.0f / Mathf.Max(currentRt.width, 1);

        Shader.SetGlobalTexture(WATER_RIPPLE_TEX_ID, currentRt);
        Shader.SetGlobalVector(
            WATER_RIPPLE_AREA_ID,
            new Vector4(m_snappedCenterXZ.x, m_snappedCenterXZ.y, invAreaSize, texelSizeUv));
        Shader.SetGlobalVector(
            WATER_RIPPLE_PARAMS_ID,
            new Vector4(m_waterSurfaceY, m_heightFadeRange, m_edgeFadeWidth, 0.0f));
    }

    /// <summary>
    /// グローバルシェーダープロパティを無効状態へリセットします。
    /// </summary>
    private static void ClearGlobalShaderProperties()
    {
        Shader.SetGlobalTexture(WATER_RIPPLE_TEX_ID, Texture2D.blackTexture);
        Shader.SetGlobalVector(WATER_RIPPLE_AREA_ID, Vector4.zero);
        Shader.SetGlobalVector(WATER_RIPPLE_PARAMS_ID, Vector4.zero);
    }

    private void OnDrawGizmosSelected()
    {
        // シミュレーション追従範囲をSceneビューへ表示
        Vector2 centerXZ = Application.isPlaying
            ? m_snappedCenterXZ
            : new Vector2(
                m_followTarget != null ? m_followTarget.position.x : transform.position.x,
                m_followTarget != null ? m_followTarget.position.z : transform.position.z);

        Vector3 center = new Vector3(centerXZ.x, m_waterSurfaceY, centerXZ.y);
        Gizmos.color = GIZMO_COLOR;
        Gizmos.DrawWireCube(center, new Vector3(m_areaSize, GIZMO_BOX_HEIGHT, m_areaSize));
    }
}
