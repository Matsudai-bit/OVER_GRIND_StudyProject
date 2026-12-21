using UnityEngine;

/// <summary>
/// ボス全体の状態実行を管理します。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BossPhaseController))]
[RequireComponent(typeof(BossAnimationController))]
[RequireComponent(typeof(BossMotor))]
[RequireComponent(typeof(AttackHitboxRegistry))]
[RequireComponent(typeof(BossNavigation))]
[RequireComponent(typeof(AttackDamageControllerBase))]
public sealed class BossController : MonoBehaviour, IStateStatusProvider
{
    // フェーズ管理
    [SerializeField, Header("ボス制御")]
    private BossPhaseController m_phaseController;

    // アニメーション管理
    [SerializeField]
    private BossAnimationController m_animationController;

    // 移動管理
    [SerializeField]
    private BossMotor m_motor;

    // 攻撃判定管理
    [SerializeField]
    private AttackHitboxRegistry m_attackHitboxRegistry;

    // 移動ナビゲーション
    [SerializeField]
    private BossNavigation m_bossNavigation;

    // 現在のステート実行状態
    [SerializeField, Header("デバッグ")]
    private StateExecutionStatus m_currentStatus = StateExecutionStatus.SUCCEEDED;

    [SerializeField]
    // ボス全体で使用するステートマシン
    private StateMachine<BossController> m_stateMachine;

    [SerializeField]
    // 現在フェーズのパラメータ
    private BossPhaseParameters m_phaseParameters;

    // 攻撃ダメージ管理
    [SerializeField]
    private AttackDamageControllerBase m_attackDamageController;


    /// <summary>
    /// ステートマシンを取得します。
    /// </summary>
    public StateMachine<BossController> StateMachine => m_stateMachine;

    // フェーズ引き継ぎ時のStateMachine更新停止
    private bool m_isStateExecutionSuspended;

    /// <summary>State更新が停止されているか取得します。</summary>
    public bool IsStateExecutionSuspended => m_isStateExecutionSuspended;

    /// <summary>現在Stateを終了させずに更新を停止・再開します。</summary>
    /// <param name="isSuspended">停止するか。</param>
    public void SetStateExecutionSuspended(bool isSuspended)
    {
        m_isStateExecutionSuspended = isSuspended;
    }

    /// <summary>
    /// フェーズ管理を取得します。
    /// </summary>
    public BossPhaseController PhaseController => m_phaseController;

    /// <summary>
    /// アニメーション管理を取得します。
    /// </summary>
    public BossAnimationController AnimationController => m_animationController;

    /// <summary>
    /// 移動管理を取得します。
    /// </summary>
    public BossMotor Motor => m_motor;

    /// <summary>
    /// 攻撃判定管理を取得します。
    /// </summary>
    public AttackHitboxRegistry AttackHitboxRegistry => m_attackHitboxRegistry;

    /// <summary>
    /// ボスナビゲーションを取得する
    /// </summary>
    public BossNavigation Navigation => m_bossNavigation;


    /// <summary>
    /// 現在フェーズのパラメータを取得します。
    /// </summary>
    public BossPhaseParameters PhaseParameters => m_phaseParameters;

    /// <summary>
    /// 攻撃ダメージ管理を取得します。
    /// </summary>
    public AttackDamageControllerBase AttackDamageController => m_attackDamageController;
    /// <summary>
    /// 初期化します。
    /// </summary>
    private void Awake()
    {
        CacheComponents();
        m_stateMachine = new StateMachine<BossController>(this);
    }

    /// <summary>
    /// ステートを更新します。
    /// </summary>
    private void Update()
    {
        if (!m_isStateExecutionSuspended) m_stateMachine?.Update(Time.deltaTime);
    }

    /// <summary>
    /// 物理ステートを更新します。
    /// </summary>
    private void FixedUpdate()
    {
        if (!m_isStateExecutionSuspended) m_stateMachine?.FixedUpdate();
    }

    /// <summary>
    /// 現在のステート実行状態を取得します。
    /// </summary>
    /// <returns>現在のステート実行状態。</returns>
    public StateExecutionStatus GetStateExecutionStatus()
    {
        return m_currentStatus;
    }

    /// <summary>
    /// ステート実行状態を設定します。
    /// </summary>
    /// <param name="status">設定する実行状態。</param>
    public void SetStateExecutionStatus(StateExecutionStatus status)
    {
        m_currentStatus = status;
    }

    /// <summary>
    /// 必要なコンポーネントを取得します。
    /// </summary>
    private void CacheComponents()
    {
        if (m_phaseController == null)
        {
            m_phaseController = GetComponent<BossPhaseController>();
        }

        if (m_animationController == null)
        {
            m_animationController = GetComponent<BossAnimationController>();
        }

        if (m_motor == null)
        {
            m_motor = GetComponent<BossMotor>();
        }

        if (m_attackHitboxRegistry == null)
        {
            m_attackHitboxRegistry = GetComponent<AttackHitboxRegistry>();
        }

        if (m_bossNavigation == null)
        {
            m_bossNavigation = GetComponent<BossNavigation>();
        }

        if (m_attackDamageController == null)
        {
            m_attackDamageController =
                GetComponent<AttackDamageControllerBase>();
        }
    }


    /// <summary>
    /// 現在フェーズのパラメータを設定します。
    /// </summary>
    /// <param name="phaseParameters">
    /// 設定するフェーズパラメータ。
    /// </param>
    public void SetPhaseParameters(
        BossPhaseParameters phaseParameters)
    {
        m_phaseParameters =
            phaseParameters ??
            BossPhaseParameters.Empty;
    }

    /// <summary>フェーズのダメージ設定を反映して本体攻撃判定を有効にします。</summary>
    /// <param name="attackIdentifier">対象の攻撃識別子。</param>
    public void EnableAttackHitboxes(
    AttackIdentifier attackIdentifier)
    {
        // S2などの新規ボスは設定失敗時に判定を有効化しません。
        // 従来のS1は既存挙動を維持します。
        if (m_isStateExecutionSuspended) return;

        // 必要な参照と処理条件を確認します。
        if (m_attackDamageController != null && m_attackDamageController.RequiresValidDamageSettings)
        {
            TryEnableAttackHitboxes(attackIdentifier);
            return;
        }
        m_attackDamageController.ApplyDamageParameters(
            attackIdentifier);

        m_attackHitboxRegistry.EnableHitboxes(
            attackIdentifier);
    }
    /// <summary>ダメージ設定が成功した本体Hitboxだけを有効化します。</summary>
    /// <param name="attackIdentifier">攻撃ID。</param>
    /// <returns>true：有効化成功。false：設定不足または停止中。</returns>
    public bool TryEnableAttackHitboxes(AttackIdentifier attackIdentifier)
    {
        // 必要な参照と処理条件を確認します。
        if (m_isStateExecutionSuspended || attackIdentifier == null ||
            m_attackDamageController == null || m_attackHitboxRegistry == null ||
            !m_attackHitboxRegistry.TryGetHitboxGroup(attackIdentifier, out _))
            return false;

        if (!m_attackDamageController.ApplyDamageParameters(attackIdentifier))
        {
            m_attackHitboxRegistry.DisableHitboxes(attackIdentifier);
            return false;
        }
        return m_attackHitboxRegistry.EnableHitboxes(attackIdentifier);
    }

    /// <summary>現在行動を中断し、ステージ固有の待機処理へ委譲します。</summary>
    public void ForceIdleState()
    {
        // フェーズ完了姿勢を保持している間は強制Idleで上書きしません。
        if (m_isStateExecutionSuspended) return;

        m_motor?.StopHorizontalMovement();
        m_attackHitboxRegistry?.DisableAllHitboxes();

        // 必要な参照と処理条件を確認します。
        if (m_stateMachine == null) return;

        // 処理対象の参照を取得します。
        var handler = GetComponent<IBossIdleStateHandler>();

        // 必要な参照と処理条件を確認します。
        if (handler != null)
        {
            handler.ForceIdle(this);
            return;
        }

        // 既存ボス1のPrefabは未変更で動かせるよう従来の処理を維持します。
        // ボス2のHandler未設定をボス1のIdleで隠さないようにします。
        if (!S1BossIdleFallback.TryForceIdle(this))
            Debug.LogError("ステージ専用IBossIdleStateHandlerが設定されていません。", this);
    }
}
