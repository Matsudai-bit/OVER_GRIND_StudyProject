using UnityEngine;

/// <summary>脚別踏みつけを再生し、独立した波の終了とクリップ末端を待って復帰します。</summary>
public sealed class S2P2BossStompState : S2P2GroundStateBase<S2P2BossStompState>
{
    private S2P2WeakCableId m_leg;
    private S2P2BossAttackType m_attackType;
    private S2P2GroundMotionSet m_set;
    private GroundShockwave m_wave;
    private Transform m_origin;
    private S2P2GroundAnimationPhase m_phase;
    private bool m_impact;
    private bool m_waveFailed;

    protected override bool TryStartAction()
    {
        if (!InitializeGround(type => type == m_attackType, OnImpact) ||
            !Owner.TryGetComponent<BossStateCoolTimeManager>(out var manager) ||
            !manager.IsReady<S2P2BossStompState>() || m_ground.HasActiveWave ||
            PlayerDistance > Parameters.StompRange ||
            Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance)
            return false;
        m_leg = S2P2BossDecision.SelectStompLeg(Body.transform, Player.position, m_ground.PreviousStompLeg);
        m_attackType = m_leg == S2P2WeakCableId.FL ? S2P2BossAttackType.STOMP_FL : S2P2BossAttackType.STOMP_FR;
        m_origin = m_leg == S2P2WeakCableId.FL ? m_refs.StompWaveOriginFL : m_refs.StompWaveOriginFR;
        m_set = Parameters.GetStomp(m_leg);
        if (m_origin == null || m_ground.StompWavePrefab == null || m_set == null ||
            m_set.Start == null || m_set.Loop == null || m_set.End == null ||
            !m_ground.StompWavePrefab.TryValidate(out _))
        {
            Debug.LogError("[S2P2 Stomp] 波Prefab・発生Transform・クリップ設定を確認してください。", Owner);
            return false;
        }
        m_phase = S2P2GroundAnimationPhase.START;
        if (!TryPlay(m_set.Start)) return false;
        m_ground.RecordStomp(m_leg);
        return true;
    }

    /// <summary>踏みつけ開始クリップの着地イベントで一度だけ独立波を発生させます。</summary>
    private void OnImpact(S2P2BossAttackType type)
    {
        if (m_phase != S2P2GroundAnimationPhase.START || m_impact) return;
        m_impact = true;
        m_wave = Object.Instantiate(m_ground.StompWavePrefab, m_origin.position, Quaternion.identity);
        if (!m_wave.TryBegin())
        {
            Object.Destroy(m_wave.gameObject);
            m_waveFailed = true;
            return;
        }
        m_ground.TrackWave(m_wave);
    }

    protected override void OnSegmentCompleted()
    {
        if (m_phase == S2P2GroundAnimationPhase.END)
        {
            CompleteAction(m_refs.DecisionParameters.StompCoolTime);
            return;
        }
        if (!m_impact || m_waveFailed)
        {
            Debug.LogError("[S2P2 Stomp] 開始Clipに有効な踏みつけAttackStartイベントがありません。", Owner);
            FailAction();
            return;
        }
        // 波の消滅まではLoopを反復。終了しても再生中のLoopは途中終了しない。
        if (m_wave != null && !m_wave.IsCompleted)
        {
            m_phase = S2P2GroundAnimationPhase.LOOP;
            if (!TryPlay(m_set.Loop)) FailAction();
        }
        else
        {
            m_phase = S2P2GroundAnimationPhase.END;
            if (!TryPlay(m_set.End)) FailAction();
        }
    }

    private bool TryPlay(S2P2GroundMotionSegment segment) =>
        m_motion.TryPlay(segment, m_phase, segment.Euler, m_set.SpeedMultiplier, false);
}
