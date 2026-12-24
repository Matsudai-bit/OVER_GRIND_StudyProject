using System;
using UnityEngine;

/// <summary>
/// 巨大メカ（2脚・4脚・逆関節などの任意多関節リグ）に対して、平面上の歩行・回転時の足滑りを抑制します。
/// </summary>
[DefaultExecutionOrder(500)]
[DisallowMultipleComponent]
public sealed class MechFootLockIK : MonoBehaviour
{
    /// <summary>
    /// 1本の脚のボーン構成と個別設定を Inspector から登録するための構造体です。
    /// </summary>
    [Serializable]
    private struct LegSetup
    {
        /// <summary>管理用の脚名称（例：FrontLeft、RearRight）。</summary>
        [Tooltip("管理用の脚名称（任意）。")]
        public string m_legName;

        /// <summary>付け根から足先（エンドエフェクタ）の順に登録するボーン配列。</summary>
        [Tooltip("付け根から足先（例：Rump1 → Hip → Knee → Ankle）の順に登録します。")]
        public Transform[] m_chainBones;

        /// <summary>接地高さの判定に使う足裏・つま先ボーン（未指定時は末端ボーンを使用）。</summary>
        [Tooltip("接地判定に使うつま先や足裏ボーン（例：ToesEnd_L）。未指定なら末端ボーンを使います。")]
        public Transform m_groundContactPoint;

        /// <summary>任意の関節曲げ方向ヒント Transform（未指定ならアニメーションの曲がり方を維持）。</summary>
        [Tooltip("逆関節などの曲がり方向を補助する任意のポールヒント Transform（通常は未指定で動作します）。")]
        public Transform m_poleHint;

        /// <summary>ハイブリッド／カーブモード時に参照する Animator の Float パラメータ名（任意）。</summary>
        [Tooltip("Animator の接地カーブ Float パラメータ名（空欄なら自動判定を使用）。")]
        public string m_animatorLockParamName;

        /// <summary>この脚の個別有効ウェイト。</summary>
        [Range(0f, 1f), Tooltip("この脚の個別 IK 有効度。")]
        public float m_legWeight;
    }

    /// <summary>
    /// 1本の脚の実行時ランタイム参照を保持します。
    /// </summary>
    private sealed class LegRuntime
    {
        /// <summary>設定配列のインデックス。</summary>
        public int SetupIndex { get; }

        /// <summary>多関節 FABRIK ソルバー。</summary>
        public MultiJointChainIkSolver Solver { get; }

        /// <summary>接地ロック状態トラッカー。</summary>
        public MechFootLockTracker Tracker { get; }

        /// <summary>接地高さ判定用の基準 Transform。</summary>
        public Transform GroundContactPoint { get; }

        /// <summary>任意のポールヒント Transform。</summary>
        public Transform PoleHint { get; }

        /// <summary>Animator に有効なカーブパラメータが存在するかどうか。</summary>
        public bool HasValidAnimatorCurve { get; }

        /// <summary>Animator パラメータのハッシュ値。</summary>
        public int AnimatorParamHash { get; }

        /// <summary>
        /// 脚のランタイム情報を初期化します。
        /// </summary>
        public LegRuntime(
            int setupIndex,
            MultiJointChainIkSolver solver,
            Transform groundContactPoint,
            Transform poleHint,
            bool hasValidAnimatorCurve,
            int animatorParamHash)
        {
            SetupIndex = setupIndex;
            Solver = solver;
            Tracker = new MechFootLockTracker();
            GroundContactPoint = groundContactPoint;
            PoleHint = poleHint;
            HasValidAnimatorCurve = hasValidAnimatorCurve;
            AnimatorParamHash = animatorParamHash;
        }
    }

    /// <summary>
    /// 実行時の各脚の診断情報を Inspector 上で確認するための構造体です。
    /// </summary>
    [Serializable]
    private struct LegDebugStatus
    {
        /// <summary>脚名称。</summary>
        public string m_legName;

        /// <summary>現在ロック中かどうか。</summary>
        public bool m_isLocked;

        /// <summary>現在のロックウェイト（0〜1）。</summary>
        public float m_lockWeight;

        /// <summary>接地基準点の床面からの高さ（メートル）。</summary>
        public float m_heightAboveGround;

        /// <summary>アニメーション足位置とロック位置のズレ距離（メートル）。</summary>
        public float m_driftDistance;

        /// <summary>IK 後の足先到達誤差（メートル）。</summary>
        public float m_reachError;
    }

    /// <summary>ウェイトを無効とみなす最小閾値。</summary>
    private const float MIN_ACTIVE_WEIGHT = 0.001f;

    /// <summary>テレポートとみなして全ロックを自動リセットする 1 フレームの移動距離（メートル）。</summary>
    private const float TELEPORT_RESET_DISTANCE = 10f;

    /// <summary>デバッグギズモの球体半径（30m 級メカ向けに大きめに表示）。</summary>
    private const float DEBUG_SPHERE_RADIUS = 0.35f;

    [Header("脚セットアップ（2脚・4脚など任意の本数を登録）")]
    [SerializeField, Tooltip("制御対象となる各脚のボーン構成リスト。")]
    private LegSetup[] m_legs = Array.Empty<LegSetup>();

    [SerializeField, Tooltip("カーブ連動に使用する Animator（未指定なら子階層から自動取得）。")]
    private Animator m_animator;

    [Header("全体ウェイト制御")]
    [SerializeField, Range(0f, 1f), Tooltip("足滑り抑制 IK 全体の有効度。")]
    private float m_masterWeight = 1f;

    [SerializeField, Range(0f, 1f), Tooltip("足先の位置ロックの強さ。")]
    private float m_positionLockWeight = 1f;

    [SerializeField, Range(0f, 1f), Tooltip("足先の回転ロックの強さ（旋回時の足先滑りを抑制）。")]
    private float m_rotationLockWeight = 1f;

    [SerializeField, Min(0.1f), Tooltip("外部から全体ウェイトを変更したときの追従速度。")]
    private float m_weightFadeSpeed = 10f;

    [Header("接地ロック判定設定（30m 級メカ向けデフォルト）")]
    [SerializeField, Tooltip("ロック判定の方式（ハイブリッドを推奨）。")]
    private MechFootLockTracker.LockDetectionMode m_detectionMode = MechFootLockTracker.LockDetectionMode.LOCK_HYBRID;

    [SerializeField, Tooltip("平面の床面高さオフセット（本体 transform.position.y 基準）。")]
    private float m_groundPlaneOffset = 0f;

    [SerializeField, Min(0f), Tooltip("自動ロックを開始する接地基準点の床面からの高さ（メートル）。")]
    private float m_lockEnterHeight = 0.6f;

    [SerializeField, Min(0.05f), Tooltip("自動ロックを解除する接地基準点の床面からの高さ（メートル）。")]
    private float m_lockExitHeight = 1.2f;

    [SerializeField, Min(0f), Tooltip("足を明確に持ち上げ始めたら早期解除する上昇速度閾値（m/s、0 で無効）。")]
    private float m_unlockRiseSpeed = 1.5f;

    [SerializeField, Min(0.1f), Tooltip("接地してロックするときの立ち上がり速度。")]
    private float m_lockInSpeed = 20f;

    [SerializeField, Min(0.1f), Tooltip("足を離してロック解除するときの戻り速度。")]
    private float m_lockOutSpeed = 10f;

    [Header("多関節 IK・シリンダー保護設定")]
    [SerializeField, Tooltip("接地中の足先回転の固定方式。")]
    private MultiJointChainIkSolver.FootRotationLockMode m_footRotationLockMode =
        MultiJointChainIkSolver.FootRotationLockMode.ROTATION_YAW_ONLY;

    [SerializeField, Range(1, 16), Tooltip("FABRIK の反復回数。多いほど精度が上がります。")]
    private int m_fabrikIterations = 6;

    [SerializeField, Range(0.1f, 0.8f), Tooltip("脚全長に対する最大許容ズレ距離の比率。超える手前から滑らかに緩めます。")]
    private float m_maxLockDriftRatio = 0.35f;

    [SerializeField, Range(0.8f, 0.995f), Tooltip("脚全長に対する最大リーチ比率。伸び切りカクつきを防ぎます。")]
    private float m_maxReachRatio = 0.98f;

    [SerializeField, Range(5f, 90f), Tooltip("1関節あたりに許容するアニメーションからの最大追加回転角（度）。シリンダー抜けを防ぎます。")]
    private float m_maxJointDeltaAngle = 25f;

    [SerializeField, Range(5f, 90f), Tooltip("足先ボーンに許容する最大追加回転角（度）。")]
    private float m_maxFootRotationDelta = 35f;

    [SerializeField, Range(0f, 1f), Tooltip("ポールヒント指定時の引き寄せ強度。")]
    private float m_polePullWeight = 0.3f;

    [Header("デバッグ")]
    [SerializeField, Tooltip("選択時に Scene ビューへロック位置・ボーンチェーン・ズレ線を描画します。")]
    private bool m_showDebugGizmos = true;

    [SerializeField, Tooltip("実行時の各脚のロック状態（確認専用）。")]
    private LegDebugStatus[] m_debugStatuses = Array.Empty<LegDebugStatus>();

    /// <summary>初期化済みの各脚ランタイム情報配列。</summary>
    private LegRuntime[] m_legRuntimes;

    /// <summary>現在適用中の全体ウェイト。</summary>
    private float m_currentMasterWeight;

    /// <summary>目標の全体ウェイト。</summary>
    private float m_targetMasterWeight;

    /// <summary>前フレームのキャラクター本体ワールド位置（テレポート検知用）。</summary>
    private Vector3 m_previousBodyPosition;

    /// <summary>前フレーム位置が記録済みかどうか。</summary>
    private bool m_hasPreviousBodyPosition;

    /// <summary>現在適用されている全体ウェイトを取得します。</summary>
    public float CurrentMasterWeight => m_currentMasterWeight;

    /// <summary>登録されている有効な脚の本数を取得します。</summary>
    public int LegCount => m_legRuntimes != null ? m_legRuntimes.Length : 0;

    /// <summary>
    /// 起動時に Animator と各脚の多関節 IK ソルバーを初期化します。
    /// </summary>
    private void Awake()
    {
        if (m_animator == null)
        {
            m_animator = GetComponentInChildren<Animator>();
        }

        m_targetMasterWeight = m_masterWeight;
        m_currentMasterWeight = m_masterWeight;
        m_previousBodyPosition = transform.position;
        m_hasPreviousBodyPosition = true;

        InitializeLegRuntimes();
        CheckAnimatorUpdateMode();
    }

    /// <summary>
    /// 有効化時に本体位置履歴を同期し、古いロックをリセットします。
    /// </summary>
    private void OnEnable()
    {
        m_previousBodyPosition = transform.position;
        m_hasPreviousBodyPosition = true;
        ResetAllLocks();
    }

    /// <summary>
    /// 無効化時にボーン姿勢を復元し、ロック状態をリセットします。
    /// </summary>
    private void OnDisable()
    {
        RestoreAllPoses();
        ResetAllLocks();
    }

    /// <summary>
    /// アニメーション評価前に前フレームの IK 補正を復元します。
    /// </summary>
    private void Update()
    {
        RestoreAllPoses();
    }

    /// <summary>
    /// アニメーション評価後に各脚の接地ロックと多関節 IK を適用します。
    /// </summary>
    private void LateUpdate()
    {
        if (m_legRuntimes == null || m_legRuntimes.Length == 0)
        {
            return;
        }

        // 本体が大きくワープ（テレポート）した場合は全ロックを即座にリセットする。
        CheckTeleportReset();

        // 全体ウェイトを滑らかに追従させる。
        UpdateMasterWeight();
        if (m_currentMasterWeight <= MIN_ACTIVE_WEIGHT)
        {
            return;
        }

        float deltaTime = Time.deltaTime;
        float groundPlaneY = transform.position.y + m_groundPlaneOffset;
        float bodyYawDegrees = transform.eulerAngles.y;

        for (int i = 0; i < m_legRuntimes.Length; i++)
        {
            LegRuntime runtime = m_legRuntimes[i];
            if (runtime == null || !runtime.Solver.IsValid)
            {
                continue;
            }

            // アニメーション直後の姿勢を保存する。
            runtime.Solver.CaptureBasePose();

            Transform endBone = runtime.Solver.EndEffectorBone;
            Transform contactPoint = runtime.GroundContactPoint != null ? runtime.GroundContactPoint : endBone;
            float curveValue = runtime.HasValidAnimatorCurve && m_animator != null
                ? m_animator.GetFloat(runtime.AnimatorParamHash)
                : 0f;

            // 接地ロック状態とロック座標を更新する。
            float lockWeight = runtime.Tracker.UpdateLockState(
                endBone.position,
                endBone.rotation,
                contactPoint.position,
                runtime.Solver.RootBone.position,
                runtime.Solver.TotalChainLength,
                groundPlaneY,
                bodyYawDegrees,
                m_detectionMode,
                runtime.HasValidAnimatorCurve,
                curveValue,
                m_lockEnterHeight,
                m_lockExitHeight,
                m_unlockRiseSpeed,
                m_maxLockDriftRatio,
                m_maxReachRatio,
                m_lockInSpeed,
                m_lockOutSpeed,
                deltaTime);

            float legWeight = Mathf.Clamp01(m_legs[runtime.SetupIndex].m_legWeight);
            float effectivePositionWeight = m_currentMasterWeight * m_positionLockWeight * legWeight * lockWeight;
            float effectiveRotationWeight = m_currentMasterWeight * m_rotationLockWeight * legWeight * lockWeight;
            float bodyYawDelta = Mathf.DeltaAngle(runtime.Tracker.LockedBodyYawDegrees, bodyYawDegrees);

            // 多関節 FABRIK と足先回転ロックを適用する。
            runtime.Solver.SolveChainIk(
                runtime.Tracker.LockedWorldPosition,
                runtime.Tracker.LockedWorldRotation,
                bodyYawDelta,
                effectivePositionWeight,
                effectiveRotationWeight,
                m_footRotationLockMode,
                m_fabrikIterations,
                m_maxReachRatio,
                m_maxJointDeltaAngle,
                m_maxFootRotationDelta,
                runtime.PoleHint,
                m_polePullWeight);

            // 診断ステータスを更新する。
            UpdateLegDebugStatus(i, runtime);
        }
    }

    /// <summary>
    /// 足滑り抑制 IK 全体の有効・無効を切り替えます。
    /// </summary>
    /// <param name="isEnabled">true で有効化、false で無効化します。</param>
    /// <param name="isImmediate">true の場合は補間せず即座に切り替えます。</param>
    public void SetIkEnabled(bool isEnabled, bool isImmediate = false)
    {
        SetMasterWeight(isEnabled ? 1f : 0f, isImmediate);
    }

    /// <summary>
    /// 足滑り抑制 IK 全体の目標ウェイトを設定します。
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
    /// 指定インデックスの脚に対して外部から強制的にロック状態を設定します。
    /// </summary>
    /// <param name="legIndex">脚インデックス。</param>
    /// <param name="isLocked">true でロック、false で強制解除します。</param>
    public void SetLegExternalLock(int legIndex, bool isLocked)
    {
        if (m_legRuntimes == null || legIndex < 0 || legIndex >= m_legRuntimes.Length)
        {
            return;
        }

        m_legRuntimes[legIndex]?.Tracker.SetExternalLockOverride(isLocked);
    }

    /// <summary>
    /// 指定インデックスの脚の外部ロック上書きを解除し、通常判定へ戻します。
    /// </summary>
    /// <param name="legIndex">脚インデックス。</param>
    public void ClearLegExternalLock(int legIndex)
    {
        if (m_legRuntimes == null || legIndex < 0 || legIndex >= m_legRuntimes.Length)
        {
            return;
        }

        m_legRuntimes[legIndex]?.Tracker.ClearExternalLockOverride();
    }

    /// <summary>
    /// すべての脚の接地ロック状態を即座にリセットします。
    /// </summary>
    public void ResetAllLocks()
    {
        if (m_legRuntimes == null)
        {
            return;
        }

        for (int i = 0; i < m_legRuntimes.Length; i++)
        {
            m_legRuntimes[i]?.Tracker.ResetLockState();
        }
    }

    /// <summary>
    /// 指定インデックスの脚が現在接地ロック中かどうかを取得します。
    /// </summary>
    /// <param name="legIndex">脚インデックス。</param>
    /// <returns>
    /// true：現在接地ロック中です。
    /// false：未ロックまたはインデックス範囲外です。
    /// </returns>
    public bool IsLegLocked(int legIndex)
    {
        if (m_legRuntimes == null || legIndex < 0 || legIndex >= m_legRuntimes.Length || m_legRuntimes[legIndex] == null)
        {
            return false;
        }

        return m_legRuntimes[legIndex].Tracker.IsLocked;
    }

    /// <summary>
    /// Inspector に登録された脚セットアップからランタイム配列を構築します。
    /// </summary>
    private void InitializeLegRuntimes()
    {
        if (m_legs == null || m_legs.Length == 0)
        {
            Debug.LogWarning("MechFootLockIK: 脚セットアップ（m_legs）が未登録です。", this);
            m_legRuntimes = Array.Empty<LegRuntime>();
            m_debugStatuses = Array.Empty<LegDebugStatus>();
            return;
        }

        m_legRuntimes = new LegRuntime[m_legs.Length];
        m_debugStatuses = new LegDebugStatus[m_legs.Length];

        for (int i = 0; i < m_legs.Length; i++)
        {
            LegSetup setup = m_legs[i];
            MultiJointChainIkSolver solver = new MultiJointChainIkSolver(setup.m_chainBones);

            if (!solver.IsValid)
            {
                Debug.LogWarning($"MechFootLockIK: 脚[{i}] '{setup.m_legName}' のボーン配列が無効です（2ボーン以上かつ null 無しが必要）。", this);
                continue;
            }

            // 未初期化で 0 のままになりがちな脚個別ウェイトが 0 の場合は警告を出す。
            if (setup.m_legWeight <= MIN_ACTIVE_WEIGHT)
            {
                Debug.LogWarning($"MechFootLockIK: 脚[{i}] '{setup.m_legName}' の Leg Weight が 0 です。有効にするには 1 にしてください。", this);
            }

            bool hasCurve = TryResolveAnimatorFloatParam(setup.m_animatorLockParamName, out int paramHash);
            m_legRuntimes[i] = new LegRuntime(
                i,
                solver,
                setup.m_groundContactPoint,
                setup.m_poleHint,
                hasCurve,
                paramHash);

            m_debugStatuses[i] = new LegDebugStatus
            {
                m_legName = string.IsNullOrEmpty(setup.m_legName) ? $"Leg_{i}" : setup.m_legName
            };
        }
    }

    /// <summary>
    /// Animator に指定名の Float パラメータが存在するか確認し、ハッシュ値を返します。
    /// </summary>
    /// <param name="paramName">パラメータ名。</param>
    /// <param name="paramHash">解決されたパラメータのハッシュ値。</param>
    /// <returns>
    /// true：指定名の Float パラメータが存在します。
    /// false：パラメータ名が空、または Animator に該当 Float パラメータが存在しません。
    /// </returns>
    private bool TryResolveAnimatorFloatParam(string paramName, out int paramHash)
    {
        paramHash = 0;
        if (m_animator == null || string.IsNullOrWhiteSpace(paramName))
        {
            return false;
        }

        AnimatorControllerParameter[] parameters = m_animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == AnimatorControllerParameterType.Float && parameters[i].name == paramName)
            {
                paramHash = parameters[i].nameHash;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Animator の UpdateMode を確認し、Fixed になっている場合は警告を出します。
    /// </summary>
    private void CheckAnimatorUpdateMode()
    {
        if (m_animator != null && m_animator.updateMode == AnimatorUpdateMode.Fixed)
        {
            Debug.LogWarning("MechFootLockIK: Animator の UpdateMode が Fixed です。カクつき防止のため Normal を推奨します。", this);
        }
    }

    /// <summary>
    /// 全体ウェイトを目標値へ滑らかに補間します。
    /// </summary>
    private void UpdateMasterWeight()
    {
        m_targetMasterWeight = Mathf.Clamp01(m_masterWeight);
        float blend = 1f - Mathf.Exp(-m_weightFadeSpeed * Time.deltaTime);
        m_currentMasterWeight = Mathf.Lerp(m_currentMasterWeight, m_targetMasterWeight, blend);
    }

    /// <summary>
    /// 本体が1フレームで大きくワープした場合に全ロックを自動リセットします。
    /// </summary>
    private void CheckTeleportReset()
    {
        Vector3 currentPosition = transform.position;
        if (m_hasPreviousBodyPosition)
        {
            float movedDistance = Vector3.Distance(currentPosition, m_previousBodyPosition);
            if (movedDistance >= TELEPORT_RESET_DISTANCE)
            {
                ResetAllLocks();
            }
        }

        m_previousBodyPosition = currentPosition;
        m_hasPreviousBodyPosition = true;
    }

    /// <summary>
    /// すべての脚ボーンをアニメーション直前の姿勢へ復元します。
    /// </summary>
    private void RestoreAllPoses()
    {
        if (m_legRuntimes == null)
        {
            return;
        }

        for (int i = 0; i < m_legRuntimes.Length; i++)
        {
            m_legRuntimes[i]?.Solver.RestorePose();
        }
    }

    /// <summary>
    /// 指定脚の Inspector 診断情報を更新します。
    /// </summary>
    private void UpdateLegDebugStatus(int index, LegRuntime runtime)
    {
        if (m_debugStatuses == null || index < 0 || index >= m_debugStatuses.Length)
        {
            return;
        }

        m_debugStatuses[index].m_isLocked = runtime.Tracker.IsLocked;
        m_debugStatuses[index].m_lockWeight = runtime.Tracker.CurrentLockWeight;
        m_debugStatuses[index].m_heightAboveGround = runtime.Tracker.LastHeightAboveGround;
        m_debugStatuses[index].m_driftDistance = runtime.Tracker.LastDriftDistance;
        m_debugStatuses[index].m_reachError = runtime.Solver.LastReachError;
    }

    /// <summary>
    /// 選択時に Scene ビューへボーンチェーン・ロック位置・ズレ線を描画します。
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        if (!m_showDebugGizmos || m_legs == null)
        {
            return;
        }

        // 基準床面の高さを示すガイドラインを描画する。
        float groundY = transform.position.y + m_groundPlaneOffset;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.4f);
        Vector3 groundCenter = new Vector3(transform.position.x, groundY, transform.position.z);
        Gizmos.DrawWireCube(groundCenter, new Vector3(12f, 0.02f, 12f));

        if (!Application.isPlaying || m_legRuntimes == null)
        {
            return;
        }

        for (int i = 0; i < m_legRuntimes.Length; i++)
        {
            LegRuntime runtime = m_legRuntimes[i];
            if (runtime == null || !runtime.Solver.IsValid)
            {
                continue;
            }

            LegSetup setup = m_legs[runtime.SetupIndex];

            // ボーンチェーンの線を青（ロック中は緑）で描画する。
            Gizmos.color = runtime.Tracker.IsLocked ? Color.green : Color.blue;
            for (int b = 0; b < setup.m_chainBones.Length - 1; b++)
            {
                if (setup.m_chainBones[b] != null && setup.m_chainBones[b + 1] != null)
                {
                    Gizmos.DrawLine(setup.m_chainBones[b].position, setup.m_chainBones[b + 1].position);
                }
            }

            // ロック目標位置を球体で描画し、実際の足先位置との差を黄色線で結ぶ。
            Vector3 lockedPos = runtime.Tracker.LockedWorldPosition;
            Vector3 endPos = runtime.Solver.EndEffectorBone.position;

            Gizmos.color = runtime.Tracker.IsLocked ? Color.green : Color.gray;
            Gizmos.DrawWireSphere(lockedPos, DEBUG_SPHERE_RADIUS);

            if (runtime.Tracker.CurrentLockWeight > MIN_ACTIVE_WEIGHT)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(endPos, lockedPos);
            }
        }
    }
}