using UnityEngine;

/// <summary>弱点数別の開始・反復・停止モーションを用いて踏みつけ距離まで接近します。</summary>
public sealed class S2P2BossStompApproachState : S2P2GroundStateBase<S2P2BossStompApproachState>
{
    private S2P2GroundMotionSet m_set;
    private S2P2GroundAnimationPhase m_phase;
    private int m_loopCount;

    protected override bool TryStartAction()
    {
        if (!InitializeGround(S2P2GroundAttackSession.IsFootAttack) ||
            !Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossWeakCableObjective>(out var objective)) return false;
        m_set = Parameters.GetApproach(objective.BrokenCount);
        if (m_set == null || m_set.Start == null || m_set.Loop == null || m_set.End == null) return false;
        if (CanStompNow()) { CompleteAction(); return true; }
        if (Player == null || Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance) return false;
        m_phase = S2P2GroundAnimationPhase.START;
        return TryPlayMoving(m_set.Start);
    }

    protected override void OnSegmentCompleted()
    {
        if (m_phase == S2P2GroundAnimationPhase.END)
        {
            if (CanStompNow()) CompleteAction();
            else FailAction();
            return;
        }
        bool shouldStop = CanStompNow() || Player == null ||
            Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance ||
            m_loopCount >= Parameters.MaxApproachLoops ||
            !m_motion.CanPlay(m_set.Loop, m_set.Loop.Euler, m_set.SpeedMultiplier, true, out _);
        if (shouldStop)
        {
            m_phase = S2P2GroundAnimationPhase.END;
            if (!TryPlayMoving(m_set.End)) FailAction();
            return;
        }
        ++m_loopCount;
        m_phase = S2P2GroundAnimationPhase.LOOP;
        if (!TryPlayMoving(m_set.Loop)) FailAction();
    }

    private bool TryPlayMoving(S2P2GroundMotionSegment segment) =>
        m_motion.TryPlay(segment, m_phase, segment.Euler, m_set.SpeedMultiplier);

    private bool CanStompNow() => Player != null && PlayerDistance <= Parameters.StompRange &&
        Mathf.Abs(GetSignedAngle(Player.position)) <= m_refs.StateParameters.TurnTolerance;
}
