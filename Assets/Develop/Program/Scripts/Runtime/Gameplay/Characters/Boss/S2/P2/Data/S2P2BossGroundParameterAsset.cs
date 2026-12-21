using UnityEngine;

/// <summary>P2地上行動の専用設定。既存StateParametersと分離します。</summary>
[CreateAssetMenu(fileName = "S2P2BossGroundParameters", menuName = "Game/Boss/S2/P2/Ground Parameters")]
public sealed class S2P2BossGroundParameterAsset : ScriptableObject
{
    [Header("Animator共通")]
    [SerializeField] private string m_phaseParameter = "ActionPhase";
    [SerializeField, Min(0.1f), Tooltip("異常時のみ使用する1区間の安全上限（秒）")]
    private float m_segmentWatchdog = 30f;
    [Header("方向転換")]
    [SerializeField] private S2P2GroundMotionSegment m_turnLeftStart = new();
    [SerializeField] private S2P2GroundMotionSegment m_turnLeftLoop = new();
    [SerializeField] private S2P2GroundMotionSegment m_turnRightStart = new();
    [SerializeField] private S2P2GroundMotionSegment m_turnRightLoop = new();
    [SerializeField, Min(1)] private int m_maxTurnLoops = 12;
    [SerializeField, Range(0f, 1f), Tooltip("基本回転角から端数補正で縮小できる最大割合")]
    private float m_maxTurnReduction = 0.5f;
    [Header("弱点破壊数別の移動")]
    [SerializeField] private S2P2GroundMotionSet m_approach0 = new();
    [SerializeField] private S2P2GroundMotionSet m_approach1 = new();
    [SerializeField] private S2P2GroundMotionSet m_approach2 = new();
    [SerializeField] private S2P2GroundMotionSet m_approach3 = new();
    [SerializeField, Min(0.1f), Tooltip("RootとPlayerの水平距離（m）")]
    private float m_stompRange = 10f;
    [SerializeField, Min(1)] private int m_maxApproachLoops = 20;
    [Header("踏みつけ")]
    [SerializeField] private S2P2GroundMotionSet m_stompFL = new();
    [SerializeField] private S2P2GroundMotionSet m_stompFR = new();
    [Header("NavMesh・物理")]
    [SerializeField, Range(4, 64)] private int m_preflightSamples = 16;
    [SerializeField, Min(0.001f)] private float m_positionTolerance = 0.05f;
    [SerializeField, Min(0.001f)] private float m_rotationTolerance = 0.5f;

    public string PhaseParameter => m_phaseParameter;
    public float SegmentWatchdog => m_segmentWatchdog;
    public int MaxTurnLoops => m_maxTurnLoops;
    public float MaxTurnReduction => m_maxTurnReduction;
    public float StompRange => m_stompRange;
    public int MaxApproachLoops => m_maxApproachLoops;
    public int PreflightSamples => m_preflightSamples;
    public float PositionTolerance => m_positionTolerance;
    public float RotationTolerance => m_rotationTolerance;

    /// <summary>旋回方向・区間に対応する設定を返します。</summary>
    public S2P2GroundMotionSegment GetTurn(bool right, bool start) => right
        ? (start ? m_turnRightStart : m_turnRightLoop) : (start ? m_turnLeftStart : m_turnLeftLoop);

    /// <summary>弱点の破壊本数に対応する専用クリップを返します。</summary>
    public S2P2GroundMotionSet GetApproach(int brokenCount) => brokenCount switch
    {
        0 => m_approach0, 1 => m_approach1, 2 => m_approach2, 3 => m_approach3, _ => null
    };

    /// <summary>前脚に対応する踏みつけ設定を返します。</summary>
    public S2P2GroundMotionSet GetStomp(S2P2WeakCableId leg) => leg == S2P2WeakCableId.FL ? m_stompFL : m_stompFR;
}
