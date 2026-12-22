using System;
using UnityEngine;

/// <summary>
/// プレイヤーの Generic リグに対して、スケート滑走を考慮した坂道の足首角度調整と段差による足位置制御を行います。
/// </summary>
[DefaultExecutionOrder(500)]
[DisallowMultipleComponent]
public sealed class PlayerFootIK : MonoBehaviour
{
    /// <summary>
    /// 左右の脚を識別する列挙型です。
    /// </summary>
    public enum FootSide
    {
        /// <summary>左脚。</summary>
        FOOT_LEFT,

        /// <summary>右脚。</summary>
        FOOT_RIGHT
    }

    /// <summary>
    /// 実行時の片脚デバッグ診断情報を Inspector 上で確認するための構造体です。
    /// </summary>
    [Serializable]
    private struct LegDebugInfo
    {
        /// <summary>地面が検出できているか。</summary>
        public bool m_hasGroundHit;

        /// <summary>刃の接地点キャッシュが有効か。</summary>
        public bool m_hasBladeCache;

        /// <summary>サンプラーが算出した生の高さ補正量。</summary>
        public float m_rawHeightOffset;

        /// <summary>フィルタ適用後の高さ補正量。</summary>
        public float m_filteredOffset;

        /// <summary>腰補正後にこの脚へ渡した目標オフセット。</summary>
        public float m_legTargetOffset;

        /// <summary>遊脚（振り抜き）係数（0：接地、1：遊脚）。</summary>
        public float m_swingFactor;

        /// <summary>関節の安全重み（1未満なら角度制限が発動中）。</summary>
        public float m_positionSafeWeight;

        /// <summary>実際に適用された位置 IK ウェイト。</summary>
        public float m_appliedPositionWeight;

        /// <summary>実際に適用された足首角度ウェイト。</summary>
        public float m_appliedRotationWeight;

        /// <summary>IK 後の足首 Y 到達誤差（0 以外ならリーチ限界や制限で未到達）。</summary>
        public float m_solvedAnkleYError;

        /// <summary>IK 後の赤い球 Y − 地面ヒット点 Y（負ならめり込み、正なら浮き）。</summary>
        public float m_soleToHitYError;

        /// <summary>IK 後の膝曲げ角（度）。</summary>
        public float m_solvedKneeBend;

        /// <summary>IK 後の股関節変化角（度）。</summary>
        public float m_hipDelta;
    }

    /// <summary>デフォルトの地面レイヤーマスク（Layer 3）。</summary>
    private const int DEFAULT_GROUND_LAYER_MASK = 1 << 3;

    /// <summary>左足首のボーン名。</summary>
    private const string LEFT_ANKLE_BONE_NAME = "Ankle_L";

    /// <summary>右足首のボーン名。</summary>
    private const string RIGHT_ANKLE_BONE_NAME = "Ankle_R";

    /// <summary>左チェーンソーのメッシュ参照キー。</summary>
    private const string LEFT_BLADE_KEY = "Chainsaw_Left";

    /// <summary>右チェーンソーのメッシュ参照キー。</summary>
    private const string RIGHT_BLADE_KEY = "Chainsaw_Right";

    /// <summary>左脚のサフィックス。</summary>
    private const string LEFT_SUFFIX = "L";

    /// <summary>右脚のサフィックス。</summary>
    private const string RIGHT_SUFFIX = "R";

    /// <summary>ウェイトを無効とみなす最小閾値。</summary>
    private const float MIN_ACTIVE_WEIGHT = 0.001f;

    /// <summary>段差昇降によるオフセットシフトを発動する高さ変化の閾値。</summary>
    private const float STEP_SHIFT_THRESHOLD = 0.02f;

    /// <summary>デバッグ表示時の法線ライン長。</summary>
    private const float DEBUG_NORMAL_LENGTH = 0.25f;

    /// <summary>デバッグ表示時のヒット球体半径。</summary>
    private const float DEBUG_HIT_SPHERE_RADIUS = 0.022f;

    /// <summary>デバッグ表示時の足裏判定点の球体半径。</summary>
    private const float DEBUG_SOLE_SPHERE_RADIUS = 0.016f;

    [Header("IK 制御ウェイト")]
    [SerializeField, Range(0f, 1f), Tooltip("IK 全体の有効度。")]
    private float m_masterWeight = 1f;

    [SerializeField, Range(0f, 1f), Tooltip("段差・坂道による足位置・腰高さ補正の有効度。")]
    private float m_positionWeight = 1f;

    [SerializeField, Range(0f, 1f), Tooltip("坂道に合わせた足首角度補正の有効度。")]
    private float m_rotationWeight = 1f;

    [SerializeField, Min(0.1f), Tooltip("外部から全体ウェイトを変更したときの追従速度。")]
    private float m_weightFadeSpeed = 12f;

    [Header("地面検出設定")]
    [SerializeField, Tooltip("地面として検出するレイヤーマスク。")]
    private LayerMask m_groundLayerMask = DEFAULT_GROUND_LAYER_MASK;

    [SerializeField, Min(0f), Tooltip("レイキャストを開始する足裏からの上方向オフセット。")]
    private float m_rayStartHeight = 0.6f;

    [SerializeField, Min(0f), Tooltip("足裏から下方向へのレイ探索距離。")]
    private float m_rayDistance = 1.4f;

    [SerializeField, Min(0f), Tooltip("刃がない場合に使用する足首から靴底までの距離。")]
    private float m_footSoleOffset = 0.08f;

    [SerializeField, Min(0f), Tooltip("刃がない場合に使用する足首からかかとまでの距離。")]
    private float m_heelLength = 0.07f;

    [SerializeField, Min(0f), Tooltip("刃がない場合に使用する足裏の半幅。")]
    private float m_soleHalfWidth = 0.04f;

    [SerializeField, Range(-0.1f, 0.1f), Tooltip("待機中や滑走中のわずかなめり込み・浮きを調整する接地高さバイアス。")]
    private float m_groundHeightBias = 0f;

    [SerializeField, Min(0f), Tooltip("坂道移動中に一瞬接地判定が切れても IK を維持する猶予時間（秒）。")]
    private float m_groundGraceTime = 0.08f;

    [Header("段差・坂道・スケート振り抜き設定")]
    [SerializeField, Min(0.001f), Tooltip("片脚あたりに許容する最大上下補正量。")]
    private float m_maxCorrection = 0.5f;

    [SerializeField, Min(0f), Tooltip("坂道の下側へ足が届くように腰を下げられる最大距離。")]
    private float m_maxPelvisDrop = 0.45f;

    [SerializeField, Min(0f), Tooltip("振り抜き（遊脚）とみなし始める足裏の持ち上げ高さ。")]
    private float m_swingStartHeight = 0.07f;

    [SerializeField, Min(0.01f), Tooltip("完全に振り抜き（遊脚）とみなす足裏の持ち上げ高さ。")]
    private float m_swingEndHeight = 0.18f;

    [SerializeField, Range(0f, 1f), Tooltip("下り坂で後方へ振り抜く足が地面にかすめそうなときの回避強度。")]
    private float m_swingGroundAvoidance = 0.4f;

    [SerializeField, Min(0.01f), Tooltip("上方向（上り坂・めり込み回避）への足位置追従速度。")]
    private float m_positionRiseSpeed = 20f;

    [SerializeField, Min(0.01f), Tooltip("下方向への足位置追従速度。")]
    private float m_positionFallSpeed = 14f;

    [SerializeField, Min(0.01f), Tooltip("腰の上下移動の追従速度。")]
    private float m_pelvisBlendSpeed = 14f;

    [SerializeField, Min(0.01f), Tooltip("坂道に対する足首角度補正の追従速度。")]
    private float m_rotationBlendSpeed = 12f;

    [SerializeField, Min(0.01f), Tooltip("接地と振り抜きの切り替わりを滑らかにする補間速度。")]
    private float m_swingBlendSpeed = 10f;

    [Header("震え・カクつき防止設定")]
    [SerializeField, Range(0f, 0.015f), Tooltip("待機中などの微小な高さ揺れを無視するデッドゾーン（メートル）。")]
    private float m_offsetDeadzone = 0.003f;

    [SerializeField, Range(0f, 6f), Tooltip("移動中の微小な地面法線ノイズを無視するデッドゾーン（度）。")]
    private float m_normalDeadzoneAngle = 1.5f;

    [SerializeField, Range(30f, 540f), Tooltip("足首が坂道傾斜へ追従する最大角速度（度/秒）。")]
    private float m_maxAnkleAngularSpeed = 160f;

    [SerializeField, Min(0.1f), Tooltip("膝の曲がる方向を滑らかに保つ補間速度。")]
    private float m_kneePoleBlendSpeed = 10f;

    [Header("関節の破綻防止設定")]
    [SerializeField, Range(10f, 75f), Tooltip("地面および足首角度として許容する最大傾斜角（度）。")]
    private float m_maxSlopeAngle = 55f;

    [SerializeField, Range(10f, 150f), Tooltip("アニメーション姿勢から IK が追加で曲げてよい膝角度の上限（度）。")]
    private float m_maxKneeAddedBend = 135f;

    [SerializeField, Range(10f, 120f), Tooltip("アニメーション姿勢から許容する股関節の追加回転角（度）。")]
    private float m_maxHipCorrection = 85f;

    [SerializeField, Range(1f, 30f), Tooltip("各角度上限の手前で補正を滑らかに弱める範囲（度）。")]
    private float m_angleFadeRange = 12f;

    [Header("デバッグ")]
    [SerializeField, Tooltip("選択時に Scene ビューへ IK 適用後の足裏最下点・地面ヒット点・法線を描画します。")]
    private bool m_showDebugGizmos = true;

    [SerializeField, Tooltip("実行時の現在適用中腰オフセット（確認専用）。")]
    private float m_debugAppliedPelvisOffset;

    [SerializeField, Tooltip("実行時の左脚診断情報（確認専用）。")]
    private LegDebugInfo m_leftLegDebug;

    [SerializeField, Tooltip("実行時の右脚診断情報（確認専用）。")]
    private LegDebugInfo m_rightLegDebug;

    /// <summary>腰（Pelvis）ボーン。</summary>
    private Transform m_pelvisTransform;

    /// <summary>IK 適用前の腰ローカル位置。</summary>
    private Vector3 m_savedPelvisLocalPosition;

    /// <summary>現在フレームで腰位置を書き込んだかどうか。</summary>
    private bool m_isPelvisApplied;

    /// <summary>現在適用中の腰の上下オフセット。</summary>
    private float m_currentPelvisOffset;

    /// <summary>プレイヤーのカプセルコライダー。</summary>
    private CapsuleCollider m_capsuleCollider;

    /// <summary>プレイヤーの接地監視コンポーネント。</summary>
    private PlayerMonitor m_playerMonitor;

    /// <summary>プレイヤーの移動モーターコンポーネント。</summary>
    private PlayerMotor m_playerMotor;

    /// <summary>前フレームまでの累積段差昇降量。</summary>
    private float m_lastStepHeight;

    /// <summary>接地猶予タイマーの残り時間。</summary>
    private float m_groundGraceTimer;

    /// <summary>現在の全体ウェイト。</summary>
    private float m_currentMasterWeight;

    /// <summary>目標の全体ウェイト。</summary>
    private float m_targetMasterWeight;

    /// <summary>左脚の個別ウェイト。</summary>
    private float m_leftLegWeight = 1f;

    /// <summary>右脚の個別ウェイト。</summary>
    private float m_rightLegWeight = 1f;

    /// <summary>左脚の 2-Bone IK ソルバー。</summary>
    private TwoBoneLegIkSolver m_leftLegSolver;

    /// <summary>右脚の 2-Bone IK ソルバー。</summary>
    private TwoBoneLegIkSolver m_rightLegSolver;

    /// <summary>左脚の地面サンプラー。</summary>
    private readonly FootGroundSampler m_leftSampler = new FootGroundSampler();

    /// <summary>右脚の地面サンプラー。</summary>
    private readonly FootGroundSampler m_rightSampler = new FootGroundSampler();

    /// <summary>左脚の直近サンプリング結果。</summary>
    private FootGroundSampler.SampleResult m_lastLeftSample = FootGroundSampler.SampleResult.CreateEmpty();

    /// <summary>右脚の直近サンプリング結果。</summary>
    private FootGroundSampler.SampleResult m_lastRightSample = FootGroundSampler.SampleResult.CreateEmpty();

    /// <summary>IK 適用後の左足裏最下点（デバッグ描画用）。</summary>
    private Vector3 m_solvedLeftLowestPoint;

    /// <summary>IK 適用後の右足裏最下点（デバッグ描画用）。</summary>
    private Vector3 m_solvedRightLowestPoint;

    /// <summary>現在適用されている全体ウェイトを取得します。</summary>
    public float CurrentMasterWeight => m_currentMasterWeight;

    /// <summary>現在設定されている位置 IK ウェイトを取得します。</summary>
    public float PositionWeight => m_positionWeight;

    /// <summary>現在設定されている足首角度 IK ウェイトを取得します。</summary>
    public float RotationWeight => m_rotationWeight;

    /// <summary>現在適用中の腰の上下オフセットを取得します。</summary>
    public float CurrentPelvisOffset => m_currentPelvisOffset;

    /// <summary>直近の左脚位置 IK 安全重みを取得します。</summary>
    public float LastLeftSafeWeight => m_leftLegSolver != null ? m_leftLegSolver.LastPositionSafeWeight : 1f;

    /// <summary>直近の右脚位置 IK 安全重みを取得します。</summary>
    public float LastRightSafeWeight => m_rightLegSolver != null ? m_rightLegSolver.LastPositionSafeWeight : 1f;

    /// <summary>
    /// 起動時に必要コンポーネントと脚ボーンを解決します。
    /// </summary>
    private void Awake()
    {
        m_capsuleCollider = GetComponent<CapsuleCollider>();
        m_playerMonitor = GetComponent<PlayerMonitor>();
        m_playerMotor = GetComponent<PlayerMotor>();

        m_targetMasterWeight = m_masterWeight;
        m_currentMasterWeight = m_masterWeight;
        m_lastStepHeight = m_playerMotor != null ? m_playerMotor.TotalStepHeight : 0f;

        if (!ResolveRigBones())
        {
            Debug.LogWarning("PlayerFootIK: PlayerMonitor、CapsuleCollider、または脚ボーンが見つかりません。", this);
            enabled = false;
            return;
        }

        CheckAnimatorUpdateMode();
    }

    /// <summary>
    /// 初期姿勢の刃メッシュから左右の接地点をキャッシュします。
    /// </summary>
    private void Start()
    {
        CacheBladePointsFromRegistry();
    }

    /// <summary>
    /// 有効化時に段差昇降の履歴を同期します。
    /// </summary>
    private void OnEnable()
    {
        if (m_playerMotor != null)
        {
            m_lastStepHeight = m_playerMotor.TotalStepHeight;
        }
    }

    /// <summary>
    /// 無効化時に元のアニメーション姿勢を復元します。
    /// </summary>
    private void OnDisable()
    {
        RestoreAllPoses();
        ResetRuntimeState();
    }

    /// <summary>
    /// アニメーション評価前に前フレームの IK 補正を解除します。
    /// </summary>
    private void Update()
    {
        RestoreAllPoses();
    }

    /// <summary>
    /// アニメーション評価後に段差と坂道へ合わせた脚姿勢を計算します。
    /// </summary>
    private void LateUpdate()
    {
        UpdateMasterWeight();

        if (m_currentMasterWeight <= MIN_ACTIVE_WEIGHT)
        {
            m_currentPelvisOffset = 0f;
            return;
        }

        // 接地状態の猶予タイマーを更新する。
        bool isGroundedNow = UpdateGroundGraceTimer();

        // 段差昇降が発生した場合はフィルタ済みオフセットを連続的にシフトする。
        HandleStepHeightShift();

        // 左右それぞれの有効な位置・角度ウェイトを算出する。
        float leftPositionWeight = m_currentMasterWeight * m_positionWeight * m_leftLegWeight;
        float rightPositionWeight = m_currentMasterWeight * m_positionWeight * m_rightLegWeight;
        float leftRotationWeight = m_currentMasterWeight * m_rotationWeight * m_leftLegWeight;
        float rightRotationWeight = m_currentMasterWeight * m_rotationWeight * m_rightLegWeight;

        // 回転後の刃座標を考慮した左右の地面サンプリングを行う。
        float capsuleBottomY = m_capsuleCollider.bounds.min.y;
        m_lastLeftSample = SampleFootIfGrounded(m_leftSampler, m_leftLegSolver, isGroundedNow, capsuleBottomY, leftRotationWeight);
        m_lastRightSample = SampleFootIfGrounded(m_rightSampler, m_rightLegSolver, isGroundedNow, capsuleBottomY, rightRotationWeight);

        // 足位置・法線・振り抜き係数・膝ポールの補間率を算出する。
        float deltaTime = Time.deltaTime;
        float positionRiseBlend = CalculateExponentialBlend(m_positionRiseSpeed, deltaTime);
        float positionFallBlend = CalculateExponentialBlend(m_positionFallSpeed, deltaTime);
        float rotationBlend = CalculateExponentialBlend(m_rotationBlendSpeed, deltaTime);
        float swingBlend = CalculateExponentialBlend(m_swingBlendSpeed, deltaTime);
        float kneePoleBlend = CalculateExponentialBlend(m_kneePoleBlendSpeed, deltaTime);

        Vector3 leftTargetNormal = m_lastLeftSample.HasHit ? m_lastLeftSample.GroundNormal : Vector3.up;
        Vector3 rightTargetNormal = m_lastRightSample.HasHit ? m_lastRightSample.GroundNormal : Vector3.up;

        m_leftLegSolver.UpdateFilteredTargets(
            m_lastLeftSample.HeightOffset,
            leftTargetNormal,
            m_lastLeftSample.SwingFactor,
            m_offsetDeadzone,
            m_normalDeadzoneAngle,
            m_maxAnkleAngularSpeed,
            positionRiseBlend,
            positionFallBlend,
            rotationBlend,
            swingBlend,
            deltaTime);

        m_rightLegSolver.UpdateFilteredTargets(
            m_lastRightSample.HeightOffset,
            rightTargetNormal,
            m_lastRightSample.SwingFactor,
            m_offsetDeadzone,
            m_normalDeadzoneAngle,
            m_maxAnkleAngularSpeed,
            positionRiseBlend,
            positionFallBlend,
            rotationBlend,
            swingBlend,
            deltaTime);

        // アニメーション直後の姿勢を保存する。
        m_savedPelvisLocalPosition = m_pelvisTransform.localPosition;
        m_isPelvisApplied = true;
        m_leftLegSolver.CaptureBasePose();
        m_rightLegSolver.CaptureBasePose();

        // 腰の目標下げ量を独立した滑らかな補間で追従させる。
        float desiredPelvisOffset = CalculateDesiredPelvisOffset(leftPositionWeight, rightPositionWeight);
        float pelvisBlend = CalculateExponentialBlend(m_pelvisBlendSpeed, deltaTime);
        m_currentPelvisOffset = Mathf.Lerp(m_currentPelvisOffset, desiredPelvisOffset, pelvisBlend);

        // 腰を適用したうえで左右の 2-Bone 位置 IK を解く。
        float appliedPelvisOffset = m_currentPelvisOffset;
        ApplyPelvisAndSolveLegPositions(appliedPelvisOffset, leftPositionWeight, rightPositionWeight, kneePoleBlend);

        // 接地している側の脚が極端な角度上限に達した場合のみ腰下げ量を安全側へ戻して再解決する。
        float leftPelvisSafe = Mathf.Lerp(1f, m_leftLegSolver.LastPositionSafeWeight, 1f - m_leftLegSolver.SmoothedSwingFactor);
        float rightPelvisSafe = Mathf.Lerp(1f, m_rightLegSolver.LastPositionSafeWeight, 1f - m_rightLegSolver.SmoothedSwingFactor);
        float pelvisSafeWeight = Mathf.Min(leftPelvisSafe, rightPelvisSafe);

        if (pelvisSafeWeight < 1f && Mathf.Abs(appliedPelvisOffset) > MIN_ACTIVE_WEIGHT)
        {
            appliedPelvisOffset *= pelvisSafeWeight;
            ApplyPelvisAndSolveLegPositions(appliedPelvisOffset, leftPositionWeight, rightPositionWeight, kneePoleBlend);
        }

        // 確定した脚姿勢に対して坂道に合わせた足首角度を適用する。
        m_leftLegSolver.SolveAnkleRotationIk(
            m_maxSlopeAngle,
            m_angleFadeRange,
            leftRotationWeight);

        m_rightLegSolver.SolveAnkleRotationIk(
            m_maxSlopeAngle,
            m_angleFadeRange,
            rightRotationWeight);

        // デバッグ描画と Inspector 診断情報を更新する。
        UpdateDebugDiagnostics(appliedPelvisOffset);
    }

    /// <summary>
    /// IK 全体の有効・無効を切り替えます。
    /// </summary>
    /// <param name="isEnabled">true で有効化、false で無効化します。</param>
    /// <param name="isImmediate">true の場合は補間せず即座に切り替えます。</param>
    public void SetIkEnabled(bool isEnabled, bool isImmediate = false)
    {
        SetMasterWeight(isEnabled ? 1f : 0f, isImmediate);
    }

    /// <summary>
    /// IK 全体の目標ウェイトを設定します。
    /// </summary>
    /// <param name="weight">目標ウェイト（0〜1）。</param>
    /// <param name="isImmediate">true の場合は補間せず即座に反映します。</param>
    public void SetMasterWeight(float weight, bool isImmediate = false)
    {
        float clamped = Mathf.Clamp01(weight);
        m_masterWeight = clamped;
        m_targetMasterWeight = clamped;

        if (isImmediate)
        {
            m_currentMasterWeight = clamped;
        }
    }

    /// <summary>
    /// 段差による足位置・腰高さ補正のウェイトを設定します。
    /// </summary>
    /// <param name="weight">位置補正ウェイト（0〜1）。</param>
    public void SetPositionWeight(float weight)
    {
        m_positionWeight = Mathf.Clamp01(weight);
    }

    /// <summary>
    /// 坂道に合わせた足首角度補正のウェイトを設定します。
    /// </summary>
    /// <param name="weight">角度補正ウェイト（0〜1）。</param>
    public void SetRotationWeight(float weight)
    {
        m_rotationWeight = Mathf.Clamp01(weight);
    }

    /// <summary>
    /// 指定した片脚の個別ウェイトを設定します。
    /// </summary>
    /// <param name="side">対象の脚。</param>
    /// <param name="weight">個別ウェイト（0〜1）。</param>
    public void SetLegWeight(FootSide side, float weight)
    {
        float clamped = Mathf.Clamp01(weight);
        if (side == FootSide.FOOT_LEFT)
        {
            m_leftLegWeight = clamped;
        }
        else
        {
            m_rightLegWeight = clamped;
        }
    }

    /// <summary>
    /// 指定した脚の個別ウェイトを取得します。
    /// </summary>
    /// <param name="side">対象の脚。</param>
    /// <returns>指定した脚の個別ウェイト（0〜1）。</returns>
    public float GetLegWeight(FootSide side)
    {
        return side == FootSide.FOOT_LEFT ? m_leftLegWeight : m_rightLegWeight;
    }

    /// <summary>
    /// 子階層の SkinnedMeshRenderer から左右の脚ボーンと腰ボーンを解決します。
    /// </summary>
    /// <returns>
    /// true：すべての必須参照を解決できました。
    /// false：必須コンポーネントまたはボーンが不足しています。
    /// </returns>
    private bool ResolveRigBones()
    {
        if (m_capsuleCollider == null || m_playerMonitor == null)
        {
            return false;
        }

        SkinnedMeshRenderer[] skinnedMeshes = GetComponentsInChildren<SkinnedMeshRenderer>();
        foreach (SkinnedMeshRenderer skinnedMesh in skinnedMeshes)
        {
            if (skinnedMesh == null || skinnedMesh.bones == null)
            {
                continue;
            }

            foreach (Transform bone in skinnedMesh.bones)
            {
                if (bone == null)
                {
                    continue;
                }

                if (bone.name == LEFT_ANKLE_BONE_NAME)
                {
                    m_leftLegSolver = new TwoBoneLegIkSolver(bone, LEFT_SUFFIX);
                }
                else if (bone.name == RIGHT_ANKLE_BONE_NAME)
                {
                    m_rightLegSolver = new TwoBoneLegIkSolver(bone, RIGHT_SUFFIX);
                }
            }

            if (m_leftLegSolver != null && m_leftLegSolver.IsValid &&
                m_rightLegSolver != null && m_rightLegSolver.IsValid)
            {
                Transform candidatePelvis = m_leftLegSolver.HipTransform.parent;
                if (candidatePelvis != null &&
                    candidatePelvis != transform &&
                    m_rightLegSolver.HipTransform.IsChildOf(candidatePelvis))
                {
                    m_pelvisTransform = candidatePelvis;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Animator の UpdateMode が Fixed になっていないか確認し、問題があれば警告します。
    /// </summary>
    private void CheckAnimatorUpdateMode()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.updateMode == AnimatorUpdateMode.Fixed)
        {
            Debug.LogWarning("PlayerFootIK: Animator の UpdateMode が Fixed になっています。カクつきの原因になるため Normal を推奨します。", this);
        }
    }

    /// <summary>
    /// MeshReferenceRegistry から左右の刃メッシュを取得して接地点をキャッシュします。
    /// </summary>
    private void CacheBladePointsFromRegistry()
    {
        MeshReferenceRegistry[] registries = GetComponentsInChildren<MeshReferenceRegistry>(true);
        foreach (MeshReferenceRegistry registry in registries)
        {
            if (registry == null)
            {
                continue;
            }

            if (!m_leftSampler.HasBladeCache &&
                registry.TryGetRenderer(LEFT_BLADE_KEY, out Renderer leftRenderer) &&
                leftRenderer is SkinnedMeshRenderer leftSkinnedMesh)
            {
                m_leftSampler.CacheBladePoints(leftSkinnedMesh, m_leftLegSolver.AnkleTransform, transform.forward);
            }

            if (!m_rightSampler.HasBladeCache &&
                registry.TryGetRenderer(RIGHT_BLADE_KEY, out Renderer rightRenderer) &&
                rightRenderer is SkinnedMeshRenderer rightSkinnedMesh)
            {
                m_rightSampler.CacheBladePoints(rightSkinnedMesh, m_rightLegSolver.AnkleTransform, transform.forward);
            }
        }

        if (!m_leftSampler.HasBladeCache || !m_rightSampler.HasBladeCache)
        {
            Debug.LogWarning("PlayerFootIK: Blade の参照がない足は靴底で接地します。", this);
        }
    }

    /// <summary>
    /// 全体ウェイトを目標値へ滑らかに補間します。
    /// </summary>
    private void UpdateMasterWeight()
    {
        m_targetMasterWeight = Mathf.Clamp01(m_masterWeight);
        float blend = CalculateExponentialBlend(m_weightFadeSpeed, Time.deltaTime);
        m_currentMasterWeight = Mathf.Lerp(m_currentMasterWeight, m_targetMasterWeight, blend);
    }

    /// <summary>
    /// 接地猶予タイマーを更新し、IK を有効にする接地状態かどうかを返します。
    /// </summary>
    /// <returns>
    /// true：接地中または接地猶予時間内です。
    /// false：空中状態です。
    /// </returns>
    private bool UpdateGroundGraceTimer()
    {
        if (m_playerMonitor.IsGrounded || m_playerMonitor.HasGroundContact)
        {
            m_groundGraceTimer = m_groundGraceTime;
            return true;
        }

        if (m_groundGraceTimer > 0f)
        {
            m_groundGraceTimer = Mathf.Max(0f, m_groundGraceTimer - Time.deltaTime);
            return m_groundGraceTimer > 0f;
        }

        return false;
    }

    /// <summary>
    /// 段差昇降によって本体が大きく上がったフレームで、ワールド空間上の足位置が跳ねないようオフセットをシフトします。
    /// </summary>
    private void HandleStepHeightShift()
    {
        if (m_playerMotor == null)
        {
            return;
        }

        float currentStepHeight = m_playerMotor.TotalStepHeight;
        float stepDelta = currentStepHeight - m_lastStepHeight;
        m_lastStepHeight = currentStepHeight;

        if (stepDelta >= STEP_SHIFT_THRESHOLD)
        {
            m_leftLegSolver.ShiftFilteredOffset(-stepDelta, m_maxCorrection);
            m_rightLegSolver.ShiftFilteredOffset(-stepDelta, m_maxCorrection);
            m_currentPelvisOffset = Mathf.Clamp(m_currentPelvisOffset - stepDelta, -m_maxPelvisDrop, 0f);
        }
    }

    /// <summary>
    /// 接地中の場合のみ指定脚の地面サンプリングを実行します。
    /// </summary>
    private FootGroundSampler.SampleResult SampleFootIfGrounded(
        FootGroundSampler sampler,
        TwoBoneLegIkSolver solver,
        bool isGrounded,
        float capsuleBottomY,
        float effectiveRotationWeight)
    {
        if (!isGrounded || solver == null || !solver.IsValid)
        {
            return FootGroundSampler.SampleResult.CreateEmpty();
        }

        return sampler.SampleGround(
            solver.AnkleTransform,
            solver.ToesTransform,
            transform.position,
            transform.forward,
            capsuleBottomY,
            m_groundLayerMask,
            m_rayStartHeight,
            m_rayDistance,
            m_footSoleOffset,
            m_heelLength,
            m_soleHalfWidth,
            m_groundHeightBias,
            m_maxCorrection,
            m_swingStartHeight,
            m_swingEndHeight,
            m_swingGroundAvoidance,
            m_maxSlopeAngle,
            m_angleFadeRange,
            effectiveRotationWeight,
            solver.SmoothedNormal);
    }

    /// <summary>
    /// 左右の目標オフセットから腰を下げる量を算出します。
    /// </summary>
    private float CalculateDesiredPelvisOffset(float leftPositionWeight, float rightPositionWeight)
    {
        float weightedLeft = m_leftLegSolver.FilteredOffset * leftPositionWeight;
        float weightedRight = m_rightLegSolver.FilteredOffset * rightPositionWeight;
        float lowestOffset = Mathf.Min(0f, Mathf.Min(weightedLeft, weightedRight));
        return Mathf.Max(-m_maxPelvisDrop, lowestOffset);
    }

    /// <summary>
    /// 腰の位置を適用したうえで左右の 2-Bone 位置 IK を解きます。
    /// </summary>
    private void ApplyPelvisAndSolveLegPositions(
        float pelvisOffset,
        float leftPositionWeight,
        float rightPositionWeight,
        float kneePoleBlend)
    {
        m_pelvisTransform.localPosition = m_savedPelvisLocalPosition;
        m_pelvisTransform.position += Vector3.up * pelvisOffset;

        float leftLegOffset = m_leftLegSolver.FilteredOffset - pelvisOffset;
        float rightLegOffset = m_rightLegSolver.FilteredOffset - pelvisOffset;

        m_leftLegSolver.SolvePositionIk(
            leftLegOffset,
            transform.forward,
            kneePoleBlend,
            m_maxKneeAddedBend,
            m_maxHipCorrection,
            m_angleFadeRange,
            leftPositionWeight);

        m_rightLegSolver.SolvePositionIk(
            rightLegOffset,
            transform.forward,
            kneePoleBlend,
            m_maxKneeAddedBend,
            m_maxHipCorrection,
            m_angleFadeRange,
            rightPositionWeight);
    }

    /// <summary>
    /// IK 適用後の足裏位置と診断用ステータスを更新します。
    /// </summary>
    private void UpdateDebugDiagnostics(float appliedPelvisOffset)
    {
        m_debugAppliedPelvisOffset = appliedPelvisOffset;

        m_solvedLeftLowestPoint = m_leftSampler.CalculateCurrentLowestSolePoint(
            m_leftLegSolver.AnkleTransform,
            m_leftLegSolver.ToesTransform,
            transform.forward,
            m_footSoleOffset,
            m_heelLength,
            m_soleHalfWidth);

        m_solvedRightLowestPoint = m_rightSampler.CalculateCurrentLowestSolePoint(
            m_rightLegSolver.AnkleTransform,
            m_rightLegSolver.ToesTransform,
            transform.forward,
            m_footSoleOffset,
            m_heelLength,
            m_soleHalfWidth);

        m_leftLegDebug = BuildLegDebugInfo(m_leftSampler, m_leftLegSolver, m_lastLeftSample, m_solvedLeftLowestPoint, appliedPelvisOffset);
        m_rightLegDebug = BuildLegDebugInfo(m_rightSampler, m_rightLegSolver, m_lastRightSample, m_solvedRightLowestPoint, appliedPelvisOffset);
    }

    /// <summary>
    /// 片脚分の診断情報構造体を構築します。
    /// </summary>
    private static LegDebugInfo BuildLegDebugInfo(
        FootGroundSampler sampler,
        TwoBoneLegIkSolver solver,
        FootGroundSampler.SampleResult sample,
        Vector3 solvedLowestPoint,
        float appliedPelvisOffset)
    {
        return new LegDebugInfo
        {
            m_hasGroundHit = sample.HasHit,
            m_hasBladeCache = sampler.HasBladeCache,
            m_rawHeightOffset = sample.HeightOffset,
            m_filteredOffset = solver.FilteredOffset,
            m_legTargetOffset = solver.FilteredOffset - appliedPelvisOffset,
            m_swingFactor = solver.SmoothedSwingFactor,
            m_positionSafeWeight = solver.LastPositionSafeWeight,
            m_appliedPositionWeight = solver.LastAppliedPositionWeight,
            m_appliedRotationWeight = solver.LastAppliedRotationWeight,
            m_solvedAnkleYError = solver.LastSolvedAnkleYError,
            m_soleToHitYError = sample.HasHit ? solvedLowestPoint.y - sample.HitPoint.y : 0f,
            m_solvedKneeBend = solver.LastSolvedKneeBendAngle,
            m_hipDelta = solver.LastHipDeltaAngle
        };
    }

    /// <summary>
    /// 前フレームで書き換えた腰と両脚の姿勢を復元します。
    /// </summary>
    private void RestoreAllPoses()
    {
        if (m_isPelvisApplied && m_pelvisTransform != null)
        {
            m_pelvisTransform.localPosition = m_savedPelvisLocalPosition;
            m_isPelvisApplied = false;
        }

        m_leftLegSolver?.RestorePose();
        m_rightLegSolver?.RestorePose();
    }

    /// <summary>
    /// 実行時の一時状態を初期化します。
    /// </summary>
    private void ResetRuntimeState()
    {
        m_currentPelvisOffset = 0f;
        m_debugAppliedPelvisOffset = 0f;
        m_groundGraceTimer = 0f;
        m_leftLegSolver?.ResetFilterState();
        m_rightLegSolver?.ResetFilterState();
        m_lastLeftSample = FootGroundSampler.SampleResult.CreateEmpty();
        m_lastRightSample = FootGroundSampler.SampleResult.CreateEmpty();
    }

    /// <summary>
    /// フレームレートに依存しない指数補間係数を算出します。
    /// </summary>
    private static float CalculateExponentialBlend(float speed, float deltaTime)
    {
        return 1f - Mathf.Exp(-speed * deltaTime);
    }

    /// <summary>
    /// 選択時に Scene ビューへ IK 適用後の足裏最下点・地面ヒット点・法線を描画します。
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        if (!m_showDebugGizmos || !Application.isPlaying)
        {
            return;
        }

        DrawFootDebugGizmo(m_lastLeftSample, m_solvedLeftLowestPoint, m_leftLegSolver, Color.cyan);
        DrawFootDebugGizmo(m_lastRightSample, m_solvedRightLowestPoint, m_rightLegSolver, Color.yellow);
    }

    /// <summary>
    /// 片脚分のデバッグギズモを描画します。
    /// </summary>
    private static void DrawFootDebugGizmo(
        FootGroundSampler.SampleResult sample,
        Vector3 solvedLowestPoint,
        TwoBoneLegIkSolver solver,
        Color footColor)
    {
        if (!sample.HasHit || solver == null || !solver.IsValid)
        {
            return;
        }

        // IK 適用後の実際の足裏（刃）最下点を赤で描画する。
        Gizmos.color = Color.red;
        Gizmos.DrawSphere(solvedLowestPoint, DEBUG_SOLE_SPHERE_RADIUS);

        // 地面のヒット点を左右色分けで描画する。
        Gizmos.color = footColor;
        Gizmos.DrawSphere(sample.HitPoint, DEBUG_HIT_SPHERE_RADIUS);
        Gizmos.DrawLine(solvedLowestPoint, sample.HitPoint);

        // 補間済みの地面法線を緑で描画する。
        Gizmos.color = Color.green;
        Gizmos.DrawRay(sample.HitPoint, solver.SmoothedNormal * DEBUG_NORMAL_LENGTH);
    }
}