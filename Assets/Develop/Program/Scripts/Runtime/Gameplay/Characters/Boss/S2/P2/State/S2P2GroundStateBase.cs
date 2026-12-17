using System;
using UnityEngine;

/// <summary>地上Stateの参照・アニメーション・攻撃セッションを共通化します。</summary>
public abstract class S2P2GroundStateBase<TState> : BossActionStateBase<TState>
    where TState : StateBase<BossController>
{
    protected readonly S2P2GroundMotionRunner m_motion = new();
    protected readonly S2P2GroundAttackSession m_attack = new();
    protected S2P2BossGroundReferences m_ground;
    protected S2P2BossReferences m_refs;
    protected BossPhaseReferences m_phaseRefs;
    protected S2P2BossGroundParameterAsset Parameters => m_ground.Parameters;
    protected Transform Player => m_phaseRefs.PlayerTransform;
    protected Rigidbody Body => Owner.Motor.Body;

    /// <summary>行動共通の必須参照を取得します。</summary>
    protected bool InitializeGround(Func<S2P2BossAttackType, bool> allow, Action<S2P2BossAttackType> onAttack = null)
    {
        var phase = Owner.PhaseController;
        if (phase != null &&
            phase.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out m_ground) &&
            phase.TryGetCurrentPhaseComponent<S2P2BossReferences>(out m_refs) &&
            phase.TryGetCurrentPhaseComponent<BossPhaseReferences>(out m_phaseRefs) &&
            m_refs.StateParameters != null && m_refs.DecisionParameters != null &&
            m_ground.Parameters != null && m_phaseRefs.PlayerTransform != null &&
            m_motion.Initialize(Owner, m_refs, m_ground.Parameters) &&
            m_attack.Initialize(Owner, m_ground, m_motion, allow, onAttack)) return true;

        Debug.LogError("[S2P2 Ground] PhaseRootの参照・Animator・ActionPhase・攻撃設定を確認してください。", Owner);
        return false;
    }

    /// <summary>実際の前方に対する対象の水平角を取得します。</summary>
    protected float GetSignedAngle(Vector3 target)
    {
        Vector3 direction = Vector3.ProjectOnPlane(target - Body.position, Vector3.up);
        return direction.sqrMagnitude <= 0.0001f ? 0f :
            Vector3.SignedAngle(Vector3.ProjectOnPlane(Body.rotation * Vector3.forward, Vector3.up),
                direction, Vector3.up);
    }

    /// <summary>プレイヤーまでの水平距離を取得します。</summary>
    protected float PlayerDistance => Player == null ? float.PositiveInfinity :
        Vector3.ProjectOnPlane(Player.position - Body.position, Vector3.up).magnitude;

    /// <summary>区間完了時に判定を解除し、次の区間は派生Stateが決めます。</summary>
    protected sealed override void UpdateAction(float deltaTime)
    {
        m_motion.Tick(deltaTime);
        if (m_motion.Failed || m_attack.Failed)
        {
            FailAction();
            return;
        }
        if (!m_motion.IsCompleted) return;
        m_attack.CloseSegment();
        OnSegmentCompleted();
    }

    protected abstract void OnSegmentCompleted();

    protected override void UpdatePhysicsAction() => m_motion.FixedTick();

    protected override void StopAction()
    {
        m_attack.Stop();
        m_motion.Stop();
    }
}
