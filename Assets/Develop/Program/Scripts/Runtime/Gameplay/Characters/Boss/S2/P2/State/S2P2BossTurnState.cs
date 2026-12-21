using UnityEngine;

/// <summary>開始・40度単位の旋回をクリップ末端まで再生し、許容角内へ向き直します。</summary>
public sealed class S2P2BossTurnState : S2P2GroundStateBase<S2P2BossTurnState>
{
    private readonly Transform m_targetOverride;
    private Transform m_target;
    private bool m_right;
    private int m_loops;

    public S2P2BossTurnState() { }
    /// <summary>壁張り付き等で指定地点へ向く場合のコンストラクタ。</summary>
    public S2P2BossTurnState(Transform target) => m_targetOverride = target;

    protected override bool TryStartAction()
    {
        if (!InitializeGround(S2P2GroundAttackSession.IsFootAttack)) return false;
        m_target = m_targetOverride != null ? m_targetOverride : Player;
        float angle = GetSignedAngle(m_target.position);
        if (Mathf.Abs(angle) <= m_refs.StateParameters.TurnTolerance)
        {
            CompleteAction();
            return true;
        }
        m_right = angle > 0f;
        var segment = Parameters.GetTurn(m_right, true);
        return segment != null && m_motion.TryPlay(segment, S2P2GroundAnimationPhase.START, segment.Euler);
    }

    protected override void OnSegmentCompleted()
    {
        if (m_target == null) { FailAction(); return; }
        float angle = GetSignedAngle(m_target.position);
        if (Mathf.Abs(angle) <= m_refs.StateParameters.TurnTolerance)
        {
            CompleteAction();
            return;
        }
        if (++m_loops > Parameters.MaxTurnLoops)
        {
            Debug.LogWarning("[S2P2 Turn] 最大旋回回数に到達しました。", Owner);
            FailAction();
            return;
        }
        // 向きが変わった場合も現在のクリップを終えてから反対側の開始ポーズへ移行。
        if (m_right != (angle > 0f))
        {
            m_right = angle > 0f;
            var start = Parameters.GetTurn(m_right, true);
            if (start == null || !m_motion.TryPlay(start, S2P2GroundAnimationPhase.START, start.Euler)) FailAction();
            return;
        }
        var segment = Parameters.GetTurn(m_right, false);
        if (segment == null) { FailAction(); return; }
        float basic = m_refs.StateParameters.TurnAnglePerLoop;
        float step = Mathf.Clamp(Mathf.Abs(angle), basic * (1f - Parameters.MaxTurnReduction), basic);
        Vector3 euler = segment.Euler;
        euler.y = (m_right ? 1f : -1f) * step;
        if (!m_motion.TryPlay(segment, S2P2GroundAnimationPhase.LOOP, euler)) FailAction();
    }
}
