using UnityEngine;

/// <summary>P2地上行動の専用設定。既存StateParametersと分離します。</summary>
[CreateAssetMenu(fileName = "S2P2BossGroundParameters", menuName = "Game/Boss/S2/P2/Ground Parameters")]
public sealed class S2P2BossGroundParameterAsset : ScriptableObject
{
    // 区間番号を設定するAnimator Intパラメータ名。
    [Header("Animator共通")]
    [SerializeField] private string m_phaseParameter = "ActionPhase";
    // 物理終端まで完了した区間から次の区間へ進むためのTrigger。
    [SerializeField, Tooltip("ActionPhaseと組み合わせ、区間末端で次の区間へ遷移するTrigger")]
    private string m_advanceTrigger = "ActionAdvance";
    // 区間終了の待機上限秒数。
    [SerializeField, Min(0.1f), Tooltip("異常時のみ使用する1区間の安全上限（秒）")]
    private float m_segmentWatchdog = 30f;
    // 左旋回の開始区間。
    [Header("方向転換")]
    [SerializeField] private S2P2GroundMotionSegment m_turnLeftStart = new();
    // 左旋回の反復区間。
    [SerializeField] private S2P2GroundMotionSegment m_turnLeftLoop = new();
    // 右旋回の開始区間。
    [SerializeField] private S2P2GroundMotionSegment m_turnRightStart = new();
    // 右旋回の反復区間。
    [SerializeField] private S2P2GroundMotionSegment m_turnRightLoop = new();
    // 最大旋回反復回数。
    [SerializeField, Min(1)] private int m_maxTurnLoops = 12;
    // 基準旋回角度からの最大縮小率。
    [SerializeField, Range(0f, 1f), Tooltip("基本回転角から端数補正で縮小できる最大割合")]
    private float m_maxTurnReduction = 0.5f;
    // 弱点0本破壊時の接近モーション。
    [Header("弱点破壊数別の移動")]
    [SerializeField] private S2P2GroundMotionSet m_approach0 = new();
    // 弱点1本破壊時の接近モーション。
    [SerializeField] private S2P2GroundMotionSet m_approach1 = new();
    // 弱点2本破壊時の接近モーション。
    [SerializeField] private S2P2GroundMotionSet m_approach2 = new();
    // 弱点3本破壊時の接近モーション。
    [SerializeField] private S2P2GroundMotionSet m_approach3 = new();
    // 踏みつけ可能な水平距離。
    [SerializeField, Min(0.1f), Tooltip("BossPhaseReferences.OriginとPlayerの水平距離（m）")]
    private float m_stompRange = 10f;
    // 最大接近反復回数。
    [SerializeField, Min(1)] private int m_maxApproachLoops = 20;
    // 左前脚の踏みつけモーション。
    [Header("踏みつけ")]
    [SerializeField] private S2P2GroundMotionSet m_stompFL = new();
    // 右前脚の踏みつけモーション。
    [SerializeField] private S2P2GroundMotionSet m_stompFR = new();
    // モーション開始前の安全検証分割数。
    [Header("NavMesh・物理")]
    [SerializeField, Range(4, 64)] private int m_preflightSamples = 16;
    // Footprint底面とNavMesh投影点の水平距離の上限。
    [SerializeField, Min(0f), Tooltip("Footprint各頂点とNavMeshの水平許容誤差（m）")]
    private float m_footprintTolerance = 1.5f;
    // 頂点のNavMesh投影探索半径（3D）。
    [SerializeField, Min(0.1f), Tooltip("NavMesh投影の探索半径（m）。水平許容誤差以上を使用")]
    private float m_footprintSampleDistance = 5f;
    // 区間終端の位置許容誤差。
    [SerializeField, Min(0.001f)] private float m_positionTolerance = 0.05f;
    // 区間終端の回転許容誤差。
    [SerializeField, Min(0.001f)] private float m_rotationTolerance = 0.5f;
    // 移動・旋回の予測線を表示するか。
    [Header("移動予測デバッグ")]
    [SerializeField, Tooltip("Editor / Development Buildで試行ごとに予測線を表示")]
    private bool m_showMotionPrediction = true;
    // 予測線を残す秒数。
    [SerializeField, Min(0.1f), Tooltip("各試行の予測線を表示する秒数")]
    private float m_predictionDisplaySeconds = 5f;
    // Rootの予測線に加え、底面頂点の経路と占有範囲を表示するか。
    [SerializeField, Tooltip("Footprint底面の4頂点の予測経路と開始・終端・失敗姿勢を表示")]
    private bool m_showPredictionFootprint = true;
    [Header("Scene View範囲表示")]
    // 踏みつけ可能範囲を表示するか。
    [SerializeField] private bool m_showStompRange = true;
    // 踏みつけ可能角度を表示するか。
    [SerializeField] private bool m_showStompAngle = true;
    // OriginからPlayerまでの水平距離を表示するか。
    [SerializeField] private bool m_showPlayerDistance = true;
    // Footprint底面輪郭を表示するか。
    [SerializeField] private bool m_showFootprintOutline = true;
    // 頂点の水平許容誤差を表示するか。
    [SerializeField] private bool m_showFootprintTolerance = true;
    // 物理終端の位置許容誤差を表示するか。
    [SerializeField] private bool m_showPositionTolerance = true;
    // NavMesh検証拒否地点を表示するか。
    [SerializeField] private bool m_showRejectedPoint = true;
    // 追加診断と直近実行への記録を有効にするか。
    [Header("地上行動診断")]
    [SerializeField] private bool m_enableGroundDiagnostics = true;
    // Consoleと独立して直近のPlay Modeのログを保持するか。
    [SerializeField] private bool m_recordGroundActionLog = true;
    // 詳細診断の対象カテゴリ。
    [SerializeField] private S2P2GroundDiagnosticCategory m_diagnosticCategories = S2P2GroundDiagnosticCategory.ALL;
    // 地上行動の開始・進行・中止理由をConsoleへ出力するか。
    [SerializeField, Tooltip("Editor / Development Buildで状態変更と中止理由をConsoleに出力")]
    private bool m_showGroundActionLog = true;

    /// <summary>Animatorで区間番号を管理する整数パラメータ名。</summary>
    public string PhaseParameter => m_phaseParameter;
    /// <summary>区間更新を要求する共通Trigger。</summary>
    public string AdvanceTrigger => m_advanceTrigger;
    /// <summary>区間の終了を待つ上限秒数。</summary>
    public float SegmentWatchdog => m_segmentWatchdog;
    /// <summary>旋回の最大反復回数。</summary>
    public int MaxTurnLoops => m_maxTurnLoops;
    /// <summary>基準旋回角度からの最大縮小率。</summary>
    public float MaxTurnReduction => m_maxTurnReduction;
    /// <summary>踏みつけ可能な水平距離。</summary>
    public float StompRange => m_stompRange;
    /// <summary>接近の最大反復回数。</summary>
    public int MaxApproachLoops => m_maxApproachLoops;
    /// <summary>カーブの事前安全検証に使用する分割数。</summary>
    public int PreflightSamples => m_preflightSamples;
    /// <summary>Footprint各頂点とNavMesh投影点の水平許容誤差（m）。</summary>
    public float FootprintTolerance => Mathf.Max(0f, m_footprintTolerance);
    /// <summary>NavMesh投影探索半径（m）。最低でも水平許容誤差以上。</summary>
    public float FootprintSampleDistance => Mathf.Max(Mathf.Max(0.1f, m_footprintSampleDistance), FootprintTolerance);
    /// <summary>踏みつけ可能範囲を表示するか。</summary>
    public bool ShowStompRange => m_showStompRange;
    /// <summary>踏みつけ可能角度を表示するか。</summary>
    public bool ShowStompAngle => m_showStompAngle;
    /// <summary>OriginからPlayerまでの水平距離を表示するか。</summary>
    public bool ShowPlayerDistance => m_showPlayerDistance;
    /// <summary>Footprint底面輪郭を表示するか。</summary>
    public bool ShowFootprintOutline => m_showFootprintOutline;
    /// <summary>頂点の水平許容誤差を表示するか。</summary>
    public bool ShowFootprintTolerance => m_showFootprintTolerance;
    /// <summary>物理終端の位置許容誤差を表示するか。</summary>
    public bool ShowPositionTolerance => m_showPositionTolerance;
    /// <summary>NavMesh検証拒否地点を表示するか。</summary>
    public bool ShowRejectedPoint => m_showRejectedPoint;
    /// <summary>終端姿勢の位置許容誤差。</summary>
    public float PositionTolerance => m_positionTolerance;
    /// <summary>終端姿勢の回転許容誤差（度）。</summary>
    public float RotationTolerance => m_rotationTolerance;
    /// <summary>移動・旋回の予測線を表示するか。</summary>
    public bool ShowMotionPrediction => m_showMotionPrediction;
    /// <summary>各試行の予測線を表示する秒数。</summary>
    public float PredictionDisplaySeconds => Mathf.Max(0.1f, m_predictionDisplaySeconds);
    /// <summary>Footprintの予測線を表示するか。</summary>
    public bool ShowPredictionFootprint => m_showPredictionFootprint;
    /// <summary>地上行動の追加診断を有効にするか。</summary>
    public bool EnableGroundDiagnostics => m_enableGroundDiagnostics;
    /// <summary>直近実行のログをEditor内に保持するか。</summary>
    public bool RecordGroundActionLog => m_recordGroundActionLog;
    /// <summary>選択された詳細診断カテゴリ。</summary>
    public S2P2GroundDiagnosticCategory DiagnosticCategories => m_diagnosticCategories;
    /// <summary>地上行動の経過・中止理由をConsoleに出力するか。</summary>
    public bool ShowGroundActionLog => m_showGroundActionLog;

    /// <summary>旋回方向・区間に対応する設定を返します。</summary>
    /// <param name="right">true：右旋回。false：左旋回。</param>
    /// <param name="start">true：開始区間。false：反復区間。</param>
    /// <returns>左右方向と区間に対応する旋回モーション設定。</returns>
    public S2P2GroundMotionSegment GetTurn(bool right, bool start) => right
        ? (start ? m_turnRightStart : m_turnRightLoop) : (start ? m_turnLeftStart : m_turnLeftLoop);

    /// <summary>弱点の破壊本数に対応する専用クリップを返します。</summary>
    /// <param name="brokenCount">破壊済みの弱点ケーブル本数。</param>
    /// <returns>破壊本数0〜3に対応する接近モーションセット。範囲外はnull。</returns>
    public S2P2GroundMotionSet GetApproach(int brokenCount) => brokenCount switch
    {
        0 => m_approach0, 1 => m_approach1, 2 => m_approach2, 3 => m_approach3, _ => null
    };

    /// <summary>前脚に対応する踏みつけ設定を返します。</summary>
    /// <param name="leg">使用する前脚の識別子。</param>
    /// <returns>指定前脚の踏みつけモーションセット。</returns>
    public S2P2GroundMotionSet GetStomp(S2P2WeakCableId leg) => leg == S2P2WeakCableId.FL ? m_stompFL : m_stompFR;
}
