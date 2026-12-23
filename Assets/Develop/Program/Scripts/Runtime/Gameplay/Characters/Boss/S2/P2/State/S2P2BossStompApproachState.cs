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
        if (!InitializeGround(S2P2GroundAttackSession.IsFootAttack)) return false;
        if (!Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossWeakCableObjective>(out var objective))
        {
            TraceWarning("接近開始中止: WeakCableObjectiveが未登録");
            return false;
        }

        m_set = Parameters.GetApproach(objective.BrokenCount);
        TraceInfo($"接近設定選択: 弱点破壊={objective.BrokenCount}本, {GetTargetDetail()}");
        if (m_set == null || m_set.Start == null || m_set.Loop == null || m_set.End == null)
        {
            TraceWarning("接近開始中止: 破壊本数別START / LOOP / END設定が不足");
            return false;
        }

        // 距離と方向を確認し、不要な接近を省略します。
        if (CanStompNow())
        {
            TraceInfo("接近省略: 既に踏みつけ可能");
            CompleteAction();
            return true;
        }

        if (Player == null || Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance)
        {
            TraceWarning($"接近開始中止: プレイヤー未取得または許容角度外, {GetTargetDetail()}");
            return false;
        }

        // 開始区間から順番に接近を再生します。
        m_phase = S2P2GroundAnimationPhase.START;
        return TryPlayMoving(m_set.Start);
    }

    /// <summary>接近距離と方向・安全性を確認し反復または停止区間に進みます。</summary>
    protected override void OnSegmentCompleted()
    {
        TraceInfo($"区間終了: {m_phase}, {GetTargetDetail()}, 反復={m_loopCount}/{Parameters.MaxApproachLoops}");

        // 停止Clipまで完了した時点で踏みつけ可能かを最終確認します。
        if (m_phase == S2P2GroundAnimationPhase.END)
        {
            if (CanStompNow())
            {
                TraceInfo("接近完了条件成立: 踏みつけ可能");
                CompleteAction();
            }
            else
            {
                TraceWarning($"接近中止: END完了後に踏みつけ条件を満たさない, {GetTargetDetail()}");
                FailAction();
            }

            return;
        }

        // 元の短絡評価の順序を維持し、最初に成立した停止条件を記録します。
        string stopReason = null;
        if (CanStompNow()) stopReason = "踏みつけ可能距離・角度に到達";
        else if (Player == null) stopReason = "プレイヤー参照喪失";
        else if (Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance)
            stopReason = "許容角度外";
        else if (m_loopCount >= Parameters.MaxApproachLoops)
            stopReason = "最大反復回数到達";
        else if (!m_motion.CanPlay(m_set.Loop, m_set.Loop.Euler, m_set.SpeedMultiplier, true,
            out string error, drawValidPrediction: false))
            stopReason = $"次のLOOPの事前検証NG: {error}";

        if (stopReason != null)
        {
            // 停止判断は失敗確定ではなく、END完了後に改めて評価します。
            TraceInfo($"ENDへ移行: 理由={stopReason}, {GetTargetDetail()}");
            m_phase = S2P2GroundAnimationPhase.END;
            if (!TryPlayMoving(m_set.End)) FailAction();
            return;
        }

        // 継続可能な場合は次の移動区間を最初から再生します。
        ++m_loopCount;
        m_phase = S2P2GroundAnimationPhase.LOOP;
        TraceInfo($"LOOP継続: {m_loopCount}/{Parameters.MaxApproachLoops}");
        if (!TryPlayMoving(m_set.Loop)) FailAction();
    }

    /// <summary>プレイヤー距離と角度を閾値と比較できる文字列にします。</summary>
    /// <returns>現在の水平距離・角度・踏みつけ閾値。</returns>
    private string GetTargetDetail()
    {
        if (Player == null) return "Player未取得";

        return $"距離={PlayerDistance:F2}/{Parameters.StompRange:F2}m, " +
            $"角度={GetSignedAngle(Player.position):F2}° (許容±{m_refs.StateParameters.TurnTolerance:F2}°)";
    }

    /// <summary>指定移動区間をセットの速度倍率で再生します。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <returns>true：移動区間の再生に成功しました。false：再生できませんでした。</returns>
    private bool TryPlayMoving(S2P2GroundMotionSegment segment)
    {
        TraceInfo($"区間再生要求: {m_phase}, 移動量={segment.Translation}, 回転量={segment.Euler}");
        if (m_motion.TryPlay(segment, m_phase, segment.Euler, m_set.SpeedMultiplier))
            return true;

        TraceWarning($"接近中止: {m_phase} の再生要求失敗");
        return false;
    }

    /// <summary>プレイヤーが踏みつけ可能な距離と方向にいるか確認します。</summary>
    /// <returns>true：プレイヤーが踏みつけ可能な距離・角度内にいます。false：範囲外またはプレイヤーがいません。</returns>
    private bool CanStompNow() => Player != null && PlayerDistance <= Parameters.StompRange &&
        Mathf.Abs(GetSignedAngle(Player.position)) <= m_refs.StateParameters.TurnTolerance;
}
