using System;
using UnityEngine;

/// <summary>ボス2のフェーズ完了を受け取り、現在の姿勢と位置を引き継ぎます。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BossController))]
public sealed class S2BossPhaseTransitionHandler : MonoBehaviour, IBossIdleStateHandler
{
    // 現在のボス制御
    private BossController m_owner;
    // フェーズ通知元
    private BossPhaseController m_phaseController;
    // 完了したフェーズのAnimator
    private Animator m_heldAnimator;
    // 姿勢保持前のAnimator再生速度。
    private float m_previousAnimatorSpeed;
    // 移動に使用するRigidbody
    private Rigidbody m_heldBody;
    // 姿勢保持前のRigidbody拘束設定。
    private RigidbodyConstraints m_previousConstraints;
    // 二重通知防止
    private bool m_isHolding;
    // フェーズ遷移時に保持する位置。
    private Vector3 m_heldPosition;
    // フェーズ遷移時に保持する回転。
    private Quaternion m_heldRotation;

    /// <summary>P2の完了姿勢を保持しているか。</summary>
    public bool IsHoldingCompletion => m_isHolding;
    /// <summary>完了時のワールド座標。</summary>
    public Vector3 HeldPosition => m_heldPosition;
    /// <summary>完了時のワールド回転。</summary>
    public Quaternion HeldRotation => m_heldRotation;

    /// <summary>姿勢保持後に一度だけ通知します。将来のカットシーン接続用です。</summary>
    public event Action<BossPhaseID> CompletionHeld;

    /// <summary>ボス本体とフェーズ制御への参照を取得します。</summary>
    private void Awake()
    {
        m_owner = GetComponent<BossController>();
        m_phaseController = GetComponent<BossPhaseController>();
    }

    /// <summary>フェーズ完了とフェーズ変更の通知を購読します。</summary>
    private void OnEnable()
    {
        // 必要な参照と処理条件を確認します。
        if (m_phaseController == null) return;

        // 必要なイベントの購読状態を更新します。
        m_phaseController.PhaseCompletionRequested += HandleCompletion;
        m_phaseController.PhaseChanged += HandlePhaseChanged;
        if (m_isHolding && m_phaseController.CurrentPhase != BossPhaseID.PHASE_2)
            ReleaseCompletionHold();
    }

    /// <summary>フェーズ通知の購読を解除し保持状態を解除します。</summary>
    private void OnDisable()
    {
        // 必要な参照と処理条件を確認します。
        if (m_phaseController == null) return;

        // 必要なイベントの購読状態を更新します。
        m_phaseController.PhaseCompletionRequested -= HandleCompletion;
        m_phaseController.PhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>フェーズ完了時の保持状態を解除します。</summary>
    private void OnDestroy() => ReleaseCompletionHold();

    /// <summary>P2完了待機中はIdleに移行せず、通常時はP2専用Idleを使用します。</summary>
    /// <param name="owner">対象ボス。</param>
    public void ForceIdle(BossController owner)
    {
        // 必要な参照と処理条件を確認します。
        if (owner == null || m_phaseController == null || m_isHolding ||
            m_phaseController.IsTransitioning || m_phaseController.CurrentPhase != BossPhaseID.PHASE_2)
            return;

        if (m_phaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out var coordinator) &&
            !coordinator.TryCancelForForcedIdle())
            return;

        owner.StateMachine?.ChangeState<S2P2BossIdleState>();
    }

    /// <summary>最終リアクション又はダウン姿勢保持が済んだ後に実行します。</summary>
    /// <param name="phaseID">通知されたボスフェーズID。</param>
    private void HandleCompletion(BossPhaseID phaseID)
    {
        // 必要な参照と処理条件を確認します。
        if (phaseID != BossPhaseID.PHASE_2 || m_isHolding || m_owner == null) return;
        m_isHolding = true;

        // 現在StateのOnExitを呼ばず、Graphの新規行動と本体攻撃を停止します。
        m_owner.SetStateExecutionSuspended(true);
        GetComponent<BossBehaviorController>()?.StopBehaviorExecution(phaseID);
        m_owner.AttackHitboxRegistry?.DisableAllHitboxes();

        // 破壊直前のAnimatorポーズを静止します。
        m_heldAnimator = m_owner.AnimationController?.CurrentAnimator;
        if (m_heldAnimator != null)
        {
            m_previousAnimatorSpeed = m_heldAnimator.speed;
            m_heldAnimator.speed = 0f;
        }

        // 実際の移動用Rigidbodyを停止し、重力や衝突による位置の変化を防ぎます。
        m_heldBody = m_owner.Motor?.Body;
        m_heldPosition = m_heldBody != null ? m_heldBody.position : transform.position;
        m_heldRotation = m_heldBody != null ? m_heldBody.rotation : transform.rotation;
        if (m_heldBody != null)
        {
            m_previousConstraints = m_heldBody.constraints;
            if (!m_heldBody.isKinematic)
            {
                m_heldBody.linearVelocity = Vector3.zero;
                m_heldBody.angularVelocity = Vector3.zero;
            }
            m_heldBody.constraints |= RigidbodyConstraints.FreezeAll;
        }

        // P3やカットシーンへの遷移はまだ行いません。
        CompletionHeld?.Invoke(phaseID);
    }

    /// <summary>将来、明示的に次フェーズへ進めた場合に保持を解除します。</summary>
    /// <param name="phaseID">通知されたボスフェーズID。</param>
    private void HandlePhaseChanged(BossPhaseID phaseID)
    {
        if (phaseID != BossPhaseID.PHASE_2) ReleaseCompletionHold();
    }

    /// <summary>保持した物理制約とAnimator速度を復元します。フェーズ移行は行いません。</summary>
    public void ReleaseCompletionHold()
    {
        if (!m_isHolding) return;
        m_isHolding = false;

        // 必要な参照と処理条件を確認します。
        if (m_heldAnimator != null) m_heldAnimator.speed = m_previousAnimatorSpeed;
        if (m_heldBody != null) m_heldBody.constraints = m_previousConstraints;
        m_heldAnimator = null;
        m_heldBody = null;
        if (m_owner != null) m_owner.SetStateExecutionSuspended(false);
    }
}
