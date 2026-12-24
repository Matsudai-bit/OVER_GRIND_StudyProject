using UnityEngine;

/// <summary>
/// 爆破物や任意のオブジェクトから WaterRippleSimulator へ波紋を発生させる汎用コンポーネントです。
/// </summary>
[DefaultExecutionOrder(110)]
public sealed class WaterRippleEmitter : MonoBehaviour
{
    // 連続航跡を描画する最小フレーム移動距離（メートル）
    private const float MIN_STROKE_MOVE_DISTANCE = 0.002f;

    /// <summary>
    /// 波紋の発生方式。
    /// </summary>
    public enum EmissionMode
    {
        // 移動中に連続的な航跡波を発生させる
        CONTINUOUS_WAKE,

        // EmitNow() または OnEnable 時に単発の波紋を発生させる
        ONE_SHOT_IMPULSE
    }

    /// <summary>
    /// 単発波紋の形状タイプ。
    /// </summary>
    public enum ImpulseShape
    {
        // 中心を押し下げるガウス型波紋（着水・落下物向け）
        GAUSSIAN_POINT,

        // リング状の衝撃波（爆破物・ショックウェーブ向け）
        RING_SHOCKWAVE
    }

    // 波紋の発生モード
    [Header("Mode")]
    [SerializeField, Tooltip("移動中の連続航跡か、単発の衝撃波かを選択")]
    private EmissionMode m_mode = EmissionMode.ONE_SHOT_IMPULSE;

    // 単発モード時の波紋形状
    [SerializeField, Tooltip("単発モード時の波紋形状")]
    private ImpulseShape m_impulseShape = ImpulseShape.RING_SHOCKWAVE;

    // 有効化時に自動で単発波紋を発生させるかどうか
    [SerializeField, Tooltip("ONE_SHOT_IMPULSE モード時、OnEnable で自動的に波紋を発生させる")]
    private bool m_emitOnEnable = true;

    // 波紋の半径（メートル）
    [Header("Ripple Parameters")]
    [SerializeField, Min(0.05f), Tooltip("波紋の半径（メートル）")]
    private float m_radius = 1.0f;

    // 波紋の強度（負で押し下げ、正で押し上げ）
    [SerializeField, Range(-2.0f, 2.0f), Tooltip("波紋の強度（負で押し下げ、正で押し上げ）")]
    private float m_strength = -1.0f;

    // リング衝撃波の幅比率
    [SerializeField, Range(0.1f, 1.0f), Tooltip("RING_SHOCKWAVE 時のリング幅比率")]
    private float m_ringThicknessRatio = 0.25f;

    // 水面Yとの許容高さ差（メートル）
    [Header("Height Filter")]
    [SerializeField, Tooltip("水面Yとの高さ差がこの値を超える場合は発生させない（メートル）")]
    private float m_maxHeightFromWater = 1.5f;

    // 連続航跡を発生させる最小移動速度（m/s）
    [Header("Continuous Wake Settings")]
    [SerializeField, Min(0.0f), Tooltip("連続航跡を発生させる最小移動速度（m/s）")]
    private float m_minMoveSpeed = 0.2f;

    // ワープ除外用の1フレーム最大移動距離（メートル）
    [SerializeField, Min(0.5f), Tooltip("ワープ除外用の最大1フレーム移動距離（メートル）")]
    private float m_maxStrokeDistance = 4.0f;

    // 前フレームのワールド座標
    private Vector3 m_previousPosition;

    // 前フレーム座標が記録済みかどうか
    private bool m_hasPreviousPosition;

    private void OnEnable()
    {
        m_previousPosition = transform.position;
        m_hasPreviousPosition = true;

        if (m_mode == EmissionMode.ONE_SHOT_IMPULSE && m_emitOnEnable)
        {
            EmitNow();
        }
    }

    private void LateUpdate()
    {
        if (m_mode != EmissionMode.CONTINUOUS_WAKE)
        {
            return;
        }

        UpdateContinuousWake();
    }

    /// <summary>
    /// 現在のワールド座標で単発の波紋または衝撃波を発生させます。
    /// </summary>
    public void EmitNow()
    {
        WaterRippleSimulator simulator = WaterRippleSimulator.ActiveInstance;
        if (simulator == null)
        {
            return;
        }

        Vector3 currentPosition = transform.position;
        if (Mathf.Abs(currentPosition.y - simulator.WaterSurfaceY) > m_maxHeightFromWater)
        {
            return;
        }

        // 形状設定に応じて点波紋またはリング衝撃波を送信
        if (m_impulseShape == ImpulseShape.RING_SHOCKWAVE)
        {
            simulator.AddRingRipple(currentPosition, m_radius, m_strength, m_ringThicknessRatio);
        }
        else
        {
            simulator.AddPointRipple(currentPosition, m_radius, m_strength);
        }
    }

    /// <summary>
    /// オブジェクトの移動量に応じて連続的な航跡波を送信します。
    /// </summary>
    private void UpdateContinuousWake()
    {
        WaterRippleSimulator simulator = WaterRippleSimulator.ActiveInstance;
        if (simulator == null)
        {
            return;
        }

        float deltaTime = Time.deltaTime;
        if (deltaTime <= Mathf.Epsilon)
        {
            return;
        }

        Vector3 currentPosition = transform.position;
        bool isNearWaterSurface = Mathf.Abs(currentPosition.y - simulator.WaterSurfaceY) <= m_maxHeightFromWater;

        if (isNearWaterSurface && m_hasPreviousPosition)
        {
            Vector2 deltaXZ = new Vector2(
                currentPosition.x - m_previousPosition.x,
                currentPosition.z - m_previousPosition.z);
            float moveDistance = deltaXZ.magnitude;
            float moveSpeed = moveDistance / deltaTime;

            bool isValidStroke =
                moveDistance > MIN_STROKE_MOVE_DISTANCE &&
                moveDistance <= m_maxStrokeDistance &&
                moveSpeed >= m_minMoveSpeed;

            if (isValidStroke)
            {
                simulator.AddStrokeRipple(m_previousPosition, currentPosition, m_radius, m_strength);
            }
        }

        m_previousPosition = currentPosition;
        m_hasPreviousPosition = true;
    }
}
