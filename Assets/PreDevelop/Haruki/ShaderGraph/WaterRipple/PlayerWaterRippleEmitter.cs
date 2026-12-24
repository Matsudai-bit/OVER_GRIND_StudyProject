using UnityEngine;

/// <summary>
/// プレイヤーの左右の足（スケート滑走・踏み込み・着地）を監視し、
/// WaterRippleSimulator へ動的な航跡波と波紋を送信します。
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class PlayerWaterRippleEmitter : MonoBehaviour
{
    // 航跡を描画する最小フレーム移動距離（メートル）
    private const float MIN_STROKE_MOVE_DISTANCE = 0.002f;

    // プレイヤー水平速度を足速度へ加味する係数
    private const float HORIZONTAL_SPEED_BLEND_FACTOR = 0.75f;

    // 着地判定時にプレイヤー基準位置へ加算する許容高さマージン（メートル）
    private const float LANDING_HEIGHT_MARGIN = 1.0f;

    // 着地落下速度の正規化基準値（m/s）
    private const float LANDING_SPEED_NORMALIZE_DIVISOR = 10.0f;

    // 着地強度の最小倍率
    private const float LANDING_STRENGTH_MIN_SCALE = 0.5f;

    // 着地強度の最大倍率
    private const float LANDING_STRENGTH_MAX_SCALE = 1.25f;

    // 自動検出時に探索する左右の足Transform名ペア
    private static readonly string[][] FOOT_NAME_CANDIDATE_PAIRS =
    {
        new[] { "Toes_L", "Toes_R" },
        new[] { "Ankle_L", "Ankle_R" },
        new[] { "Leg_Left", "Leg_Right" }
    };

    /// <summary>
    /// 1本分の足の移動履歴と水面接触状態。
    /// </summary>
    private struct FootState
    {
        // 監視対象の足Transform
        public Transform m_transform;

        // 前フレームのワールド座標
        public Vector3 m_previousPosition;

        // 前フレーム座標が記録済みかどうか
        public bool m_hasPreviousPosition;

        // 前フレームで水面接触帯に入っていたかどうか
        public bool m_wasInWater;
    }

    // 接地・速度・レール状態を監視する PlayerMonitor
    [Header("References")]
    [SerializeField, Tooltip("接地・速度・レール状態を監視する PlayerMonitor（未指定時は自動取得）")]
    private PlayerMonitor m_playerMonitor;

    // 送信先のシミュレーター
    [SerializeField, Tooltip("送信先のシミュレーター（未指定時は WaterRippleSimulator.ActiveInstance を使用）")]
    private WaterRippleSimulator m_simulator;

    // 波紋を発生させる足元の Transform 配列
    [SerializeField, Tooltip("波紋を発生させる足元の Transform（未指定時は Toes_L/R, Ankle_L/R, Leg_Left/Right 等を自動検出）")]
    private Transform[] m_footTransforms;

    // レール搭乗中は波紋発生を抑制するかどうか
    [Header("Water Contact Detection")]
    [SerializeField, Tooltip("PlayerMonitor がレール搭乗中と判定している間は波紋を発生させない")]
    private bool m_suppressWhileRailed = true;

    // 水面Yからこの高さ以内の足を接地/滑走中とみなすしきい値（メートル）
    [SerializeField, Tooltip("水面Yからこの高さ以内の足を接地/滑走中とみなす（メートル）")]
    private float m_footContactHeightThreshold = 0.35f;

    // 水面より下へ許容する深さ（メートル）
    [SerializeField, Tooltip("水面より下へ許容する深さ（メートル）")]
    private float m_footBelowSurfaceLimit = 1.0f;

    // 滑走時の航跡半径（メートル）
    [Header("Skate Wake (Continuous Stroke)")]
    [SerializeField, Min(0.02f), Tooltip("滑走時の航跡の半径（メートル）")]
    private float m_wakeRadius = 0.22f;

    // 航跡を発生させる最小の足移動速度（m/s）
    [SerializeField, Min(0.0f), Tooltip("航跡を発生させる最小の足移動速度（m/s）")]
    private float m_minFootSpeed = 0.2f;

    // 最大強度に達する足の移動速度（m/s）
    [SerializeField, Min(0.1f), Tooltip("最大強度に達する足の移動速度（m/s）")]
    private float m_maxSpeedForFullStrength = 10.0f;

    // 低速滑走時の航跡強度
    [SerializeField, Range(0.0f, 2.0f), Tooltip("低速滑走時の航跡強度")]
    private float m_minWakeStrength = 0.12f;

    // 高速滑走時の航跡強度
    [SerializeField, Range(0.0f, 2.0f), Tooltip("高速滑走時の航跡強度")]
    private float m_maxWakeStrength = 0.45f;

    // ワープ除外用の1フレーム最大移動距離（メートル）
    [SerializeField, Min(0.5f), Tooltip("1フレーム移動距離がこの値を超えたらワープとみなして線を引かない（メートル）")]
    private float m_maxStrokeDistance = 3.0f;

    // 浮いていた足が水面へ触れた瞬間に波紋を出すかどうか
    [Header("Step & Landing Splash")]
    [SerializeField, Tooltip("浮いていた足が水面へ触れた瞬間に小さな波紋を出す")]
    private bool m_emitOnFootTouchdown = true;

    // 足の踏み込み時の波紋半径（メートル）
    [SerializeField, Min(0.05f), Tooltip("足の踏み込み時の波紋半径（メートル）")]
    private float m_touchdownRadius = 0.32f;

    // 足の踏み込み時の波紋強度
    [SerializeField, Range(0.0f, 2.0f), Tooltip("足の踏み込み時の波紋強度")]
    private float m_touchdownStrength = 0.45f;

    // ジャンプ着地時に大きめの波紋を出すかどうか
    [SerializeField, Tooltip("ジャンプ着地時に大きめの波紋を出す")]
    private bool m_emitOnPlayerLanding = true;

    // ジャンプ着地時の波紋半径（メートル）
    [SerializeField, Min(0.05f), Tooltip("ジャンプ着地時の波紋半径（メートル）")]
    private float m_landingRadius = 0.55f;

    // ジャンプ着地時の波紋強度
    [SerializeField, Range(0.0f, 2.0f), Tooltip("ジャンプ着地時の波紋強度")]
    private float m_landingStrength = 0.85f;

    // 着地波紋を発生させる最小落下速度（m/s）
    [SerializeField, Min(0.0f), Tooltip("着地波紋を出すのに必要な落下速度のしきい値（m/s）")]
    private float m_minLandingFallSpeed = 1.5f;

    // 各足の追跡状態配列
    private FootState[] m_footStates = System.Array.Empty<FootState>();

    // 前フレームの接地状態
    private bool m_wasGrounded;

    // 直近の滞空中における最大落下速度
    private float m_lastAirborneDownSpeed;

    private void Awake()
    {
        ResolveReferences();
        InitializeFootStates();
    }

    private void OnEnable()
    {
        ResolveReferences();
        if (m_footStates.Length == 0)
        {
            InitializeFootStates();
        }
        else
        {
            ResetFootHistory();
        }

        m_wasGrounded = m_playerMonitor != null && m_playerMonitor.IsGrounded;
        m_lastAirborneDownSpeed = 0.0f;
    }

    private void LateUpdate()
    {
        WaterRippleSimulator simulator = m_simulator != null ? m_simulator : WaterRippleSimulator.ActiveInstance;
        if (simulator == null)
        {
            return;
        }

        float deltaTime = Time.deltaTime;
        if (deltaTime <= Mathf.Epsilon)
        {
            return;
        }

        float waterSurfaceY = simulator.WaterSurfaceY;
        bool isGrounded = m_playerMonitor == null || m_playerMonitor.IsGrounded;
        bool isRailed = m_playerMonitor != null && m_suppressWhileRailed && m_playerMonitor.IsRailed;

        // プレイヤー全体の着地波紋と、左右の足ごとの滑走航跡を更新
        UpdateLandingRipple(simulator, waterSurfaceY, isGrounded, isRailed);
        UpdateFootRipples(simulator, waterSurfaceY, isGrounded, isRailed, deltaTime);
    }

    /// <summary>
    /// 滞空中の落下速度を監視し、着地した瞬間に波紋を発生させます。
    /// </summary>
    /// <param name="simulator">送信先シミュレーター。</param>
    /// <param name="waterSurfaceY">水面のワールドY座標。</param>
    /// <param name="isGrounded">現在接地しているかどうか。</param>
    /// <param name="isRailed">現在レール搭乗中かどうか。</param>
    private void UpdateLandingRipple(
        WaterRippleSimulator simulator,
        float waterSurfaceY,
        bool isGrounded,
        bool isRailed)
    {
        // 滞空中の最大落下速度を記録
        if (!isGrounded && m_playerMonitor != null)
        {
            float downSpeed = -m_playerMonitor.CurrentVelocity.y;
            if (downSpeed > m_lastAirborneDownSpeed)
            {
                m_lastAirborneDownSpeed = downSpeed;
            }
        }

        // 非接地から接地へ切り替わった瞬間に着地波紋を送信
        if (m_emitOnPlayerLanding && !m_wasGrounded && isGrounded && !isRailed)
        {
            float playerHeightAboveWater = transform.position.y - waterSurfaceY;
            bool isNearWaterHeight =
                playerHeightAboveWater <= m_footContactHeightThreshold + LANDING_HEIGHT_MARGIN &&
                playerHeightAboveWater >= -m_footBelowSurfaceLimit;

            if (isNearWaterHeight && m_lastAirborneDownSpeed >= m_minLandingFallSpeed)
            {
                float speedFactor = Mathf.Clamp01(m_lastAirborneDownSpeed / LANDING_SPEED_NORMALIZE_DIVISOR);
                float strength = m_landingStrength * Mathf.Lerp(
                    LANDING_STRENGTH_MIN_SCALE,
                    LANDING_STRENGTH_MAX_SCALE,
                    speedFactor);
                Vector3 landingPos = new Vector3(transform.position.x, waterSurfaceY, transform.position.z);
                simulator.AddPointRipple(landingPos, m_landingRadius, -strength);
            }

            m_lastAirborneDownSpeed = 0.0f;
        }

        if (isGrounded)
        {
            m_lastAirborneDownSpeed = 0.0f;
        }

        m_wasGrounded = isGrounded;
    }

    /// <summary>
    /// 左右の足ごとに水面接触・踏み込み波紋・連続滑走航跡を更新します。
    /// </summary>
    /// <param name="simulator">送信先シミュレーター。</param>
    /// <param name="waterSurfaceY">水面のワールドY座標。</param>
    /// <param name="isGrounded">現在接地しているかどうか。</param>
    /// <param name="isRailed">現在レール搭乗中かどうか。</param>
    /// <param name="deltaTime">フレーム経過時間（秒）。</param>
    private void UpdateFootRipples(
        WaterRippleSimulator simulator,
        float waterSurfaceY,
        bool isGrounded,
        bool isRailed,
        float deltaTime)
    {
        for (int i = 0; i < m_footStates.Length; i++)
        {
            ref FootState foot = ref m_footStates[i];
            if (foot.m_transform == null)
            {
                continue;
            }

            Vector3 currentPos = foot.m_transform.position;
            float heightFromWater = currentPos.y - waterSurfaceY;
            bool isInWaterBand =
                isGrounded &&
                !isRailed &&
                heightFromWater <= m_footContactHeightThreshold &&
                heightFromWater >= -m_footBelowSurfaceLimit;

            if (isInWaterBand)
            {
                // 浮いていた足が水面へ触れた瞬間の踏み込み波紋
                if (m_emitOnFootTouchdown && !foot.m_wasInWater)
                {
                    simulator.AddPointRipple(currentPos, m_touchdownRadius, -m_touchdownStrength);
                }

                // 前フレーム位置から現在位置までの連続航跡ストロークを送信
                if (foot.m_hasPreviousPosition)
                {
                    Vector2 deltaXZ = new Vector2(
                        currentPos.x - foot.m_previousPosition.x,
                        currentPos.z - foot.m_previousPosition.z);
                    float moveDistance = deltaXZ.magnitude;
                    float footSpeed = moveDistance / deltaTime;

                    float effectiveSpeed = m_playerMonitor != null
                        ? Mathf.Max(footSpeed, m_playerMonitor.HorizontalSpeed * HORIZONTAL_SPEED_BLEND_FACTOR)
                        : footSpeed;

                    bool isValidStroke =
                        moveDistance > MIN_STROKE_MOVE_DISTANCE &&
                        moveDistance <= m_maxStrokeDistance &&
                        effectiveSpeed >= m_minFootSpeed;

                    if (isValidStroke)
                    {
                        float speedRatio = Mathf.InverseLerp(
                            m_minFootSpeed,
                            m_maxSpeedForFullStrength,
                            effectiveSpeed);
                        float strength = Mathf.Lerp(m_minWakeStrength, m_maxWakeStrength, speedRatio);
                        simulator.AddStrokeRipple(foot.m_previousPosition, currentPos, m_wakeRadius, -strength);
                    }
                }
            }

            foot.m_previousPosition = currentPos;
            foot.m_hasPreviousPosition = true;
            foot.m_wasInWater = isInWaterBand;
        }
    }

    /// <summary>
    /// 未指定の PlayerMonitor 参照を自身または親オブジェクトから取得します。
    /// </summary>
    private void ResolveReferences()
    {
        if (m_playerMonitor != null)
        {
            return;
        }

        m_playerMonitor = GetComponent<PlayerMonitor>();
        if (m_playerMonitor == null)
        {
            m_playerMonitor = GetComponentInParent<PlayerMonitor>();
        }
    }

    /// <summary>
    /// 追跡する足の配列と履歴状態を初期化します。
    /// </summary>
    private void InitializeFootStates()
    {
        Transform[] resolvedFeet = m_footTransforms;
        if (resolvedFeet == null || resolvedFeet.Length == 0)
        {
            resolvedFeet = DetectFootTransforms();
        }

        m_footStates = new FootState[resolvedFeet.Length];
        for (int i = 0; i < resolvedFeet.Length; i++)
        {
            Transform footTransform = resolvedFeet[i];
            m_footStates[i] = new FootState
            {
                m_transform = footTransform,
                m_previousPosition = footTransform != null ? footTransform.position : Vector3.zero,
                m_hasPreviousPosition = footTransform != null,
                m_wasInWater = false
            };
        }
    }

    /// <summary>
    /// 各足の過去座標と接触履歴を現在の位置へリセットします。
    /// </summary>
    private void ResetFootHistory()
    {
        for (int i = 0; i < m_footStates.Length; i++)
        {
            if (m_footStates[i].m_transform != null)
            {
                m_footStates[i].m_previousPosition = m_footStates[i].m_transform.position;
                m_footStates[i].m_hasPreviousPosition = true;
            }

            m_footStates[i].m_wasInWater = false;
        }
    }

    /// <summary>
    /// 階層内のボーン名または Humanoid Animator から左右の足 Transform を自動検出します。
    /// </summary>
    /// <returns>検出された足 Transform の配列。</returns>
    private Transform[] DetectFootTransforms()
    {
        // リグ内の代表的な足先・足首・トレイルポイント名から検索
        Transform[] allChildren = GetComponentsInChildren<Transform>(true);
        foreach (string[] candidatePair in FOOT_NAME_CANDIDATE_PAIRS)
        {
            Transform leftFoot = FindTransformByName(allChildren, candidatePair[0]);
            Transform rightFoot = FindTransformByName(allChildren, candidatePair[1]);
            if (leftFoot != null && rightFoot != null)
            {
                return new[] { leftFoot, rightFoot };
            }
        }

        // Humanoid Animator がある場合はボーン参照から取得
        Animator[] animators = GetComponentsInChildren<Animator>(true);
        foreach (Animator animator in animators)
        {
            if (animator == null || !animator.isHuman)
            {
                continue;
            }

            Transform leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftToes) ??
                                 animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rightFoot = animator.GetBoneTransform(HumanBodyBones.RightToes) ??
                                  animator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (leftFoot != null && rightFoot != null)
            {
                return new[] { leftFoot, rightFoot };
            }
        }

        // 見つからない場合は自身の Transform を使用
        return new[] { transform };
    }

    /// <summary>
    /// Transform 配列から指定名と一致する要素を検索します。
    /// </summary>
    /// <param name="transforms">検索対象の Transform 配列。</param>
    /// <param name="targetName">探すオブジェクト名。</param>
    /// <returns>一致した Transform。見つからない場合は null。</returns>
    private static Transform FindTransformByName(Transform[] transforms, string targetName)
    {
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i] != null && transforms[i].name == targetName)
            {
                return transforms[i];
            }
        }

        return null;
    }
}
