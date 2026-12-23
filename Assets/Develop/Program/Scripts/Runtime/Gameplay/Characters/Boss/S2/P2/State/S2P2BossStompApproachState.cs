using UnityEngine;

/// <summary>弱点数別の開始・反復・停止モーションを用いて踏みつけ距離まで接近します。</summary>
public sealed class S2P2BossStompApproachState : S2P2GroundStateBase<S2P2BossStompApproachState>
{
    // 破壊済み弱点数に応じた接近モーションセット。
    private S2P2GroundMotionSet m_set;
    // 現在の接近アニメーション区間。
    private S2P2GroundAnimationPhase m_phase;
    // 接近の反復区間を再生した回数。
    private int m_loopCount;

    /// <summary>弱点破壊本数別の接近設定を取得し開始区間を再生します。</summary>
    /// <returns>true：接近を開始または攻撃範囲内で完了しました。false：参照や設定、開始条件が不正です。</returns>
    protected override bool TryStartAction()
    {
        // 共通参照を取得し、破壊済み弱点数に対応する接近モーションを確定します。
        if (!InitializeGround(S2P2GroundAttackSession.IsFootAttack) ||
            !Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossWeakCableObjective>(out var objective)) return false;
        m_set = Parameters.GetApproach(objective.BrokenCount);
        if (m_set == null || m_set.Start == null || m_set.Loop == null || m_set.End == null) return false;

        // 距離と方向を確認し、不要な接近を省略します。
        if (CanStompNow()) { CompleteAction(); return true; }
        if (Player == null || Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance) return false;

        // 開始区間から順番に接近を再生します。
        m_phase = S2P2GroundAnimationPhase.START;
        return TryPlayMoving(m_set.Start);
    }

    /// <summary>接近距離と方向・安全性を確認し反復または停止区間に進みます。</summary>
    protected override void OnSegmentCompleted()
    {
        // 停止Clipまで完了した時点で踏みつけ可能かを最終確認します。
        if (m_phase == S2P2GroundAnimationPhase.END)
        {
            if (CanStompNow()) CompleteAction();
            else FailAction();
            return;
        }

        // 接近距離・向き・回数・安全性から停止区間へ進むかを判断します。
        bool shouldStop = CanStompNow() || Player == null ||
            Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance ||
            m_loopCount >= Parameters.MaxApproachLoops ||
            !m_motion.CanPlay(m_set.Loop, m_set.Loop.Euler, m_set.SpeedMultiplier, true, out _, drawValidPrediction: false);
        if (shouldStop)
        {
            m_phase = S2P2GroundAnimationPhase.END;
            if (!TryPlayMoving(m_set.End)) FailAction();
            return;
        }

        // 継続可能な場合は次の移動区間を最初から再生します。
        ++m_loopCount;
        m_phase = S2P2GroundAnimationPhase.LOOP;
        if (!TryPlayMoving(m_set.Loop)) FailAction();
    }

    /// <summary>指定移動区間をセットの速度倍率で再生します。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <returns>true：移動区間の再生に成功しました。false：再生できませんでした。</returns>
    private bool TryPlayMoving(S2P2GroundMotionSegment segment) =>
        m_motion.TryPlay(segment, m_phase, segment.Euler, m_set.SpeedMultiplier);

    /// <summary>プレイヤーが踏みつけ可能な距離と方向にいるか確認します。</summary>
    /// <returns>true：プレイヤーが踏みつけ可能な距離・角度内にいます。false：範囲外またはプレイヤーがいません。</returns>
    private bool CanStompNow() => Player != null && PlayerDistance <= Parameters.StompRange &&
        Mathf.Abs(GetSignedAngle(Player.position)) <= m_refs.StateParameters.TurnTolerance;
}
