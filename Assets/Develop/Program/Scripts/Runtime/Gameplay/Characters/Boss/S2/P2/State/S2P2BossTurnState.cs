using UnityEngine;

/// <summary>開始・40度単位の旋回をクリップ末端まで再生し、許容角内へ向き直します。</summary>
public sealed class S2P2BossTurnState : S2P2GroundStateBase<S2P2BossTurnState>
{
    // 明示指定された旋回対象。
    private readonly Transform m_targetOverride;
    // 今回の旋回で追従するTransform。
    private Transform m_target;
    // 現在右旋回を選択しているか。
    private bool m_right;
    // 旋回区間の反復回数。
    private int m_loops;

    /// <summary>プレイヤーを旋回対象とするStateを生成します。</summary>
    public S2P2BossTurnState() { }
    /// <summary>壁張り付き等で指定地点へ向く場合のコンストラクタ。</summary>
    /// <param name="target">プレイヤーの代わりに旋回対象とするTransform。</param>
    public S2P2BossTurnState(Transform target) => m_targetOverride = target;

    /// <summary>対象方向を評価し旋回が必要な場合に開始区間を再生します。</summary>
    /// <returns>true：旋回を開始または許容角内で完了しました。false：設定不足や安全条件で開始できませんでした。</returns>
    protected override bool TryStartAction()
    {
        // 旋回で使用する共通参照と注視対象を確定します。
        if (!InitializeGround(S2P2GroundAttackSession.IsFootAttack)) return false;
        m_target = m_targetOverride != null ? m_targetOverride : Player;

        // 対象が既に許容角度内なら旋回を省略します。
        float angle = GetSignedAngle(m_target.position);
        TraceInfo($"開始判定: 角度={angle:F2}°, 許容={m_refs.StateParameters.TurnTolerance:F2}°");
        if (Mathf.Abs(angle) <= m_refs.StateParameters.TurnTolerance)
        {
            TraceInfo("旋回省略: 許容角度内");
            CompleteAction();
            return true;
        }

        // 対象の左右に応じて開始モーションを選択します。
        m_right = angle > 0f;
        var segment = Parameters.GetTurn(m_right, true);
        TraceInfo($"START: 方向={(m_right ? "右" : "左")}, 回転設定={segment?.Euler}");
        if (segment == null)
        {
            TraceWarning("開始中止: 旋回START設定がありません");
            return false;
        }

        return m_motion.TryPlay(segment, S2P2GroundAnimationPhase.START, segment.Euler);
    }

    /// <summary>対象との角度差を再評価し旋回を完了または反復します。</summary>
    protected override void OnSegmentCompleted()
    {
        // 対象の喪失と旋回完了条件を確認します。
        if (m_target == null)
        {
            TraceWarning("旋回中止: 対象Transformを喪失");
            FailAction();
            return;
        }

        float angle = GetSignedAngle(m_target.position);
        TraceInfo($"区間終了: 残角度={angle:F2}°, 許容={m_refs.StateParameters.TurnTolerance:F2}°, 反復={m_loops}/{Parameters.MaxTurnLoops}");
        if (Mathf.Abs(angle) <= m_refs.StateParameters.TurnTolerance)
        {
            TraceInfo("旋回完了条件成立: 許容角度内");
            CompleteAction();
            return;
        }

        // 反復回数の上限により永久旋回を防ぎます。
        if (++m_loops > Parameters.MaxTurnLoops)
        {
            Debug.LogWarning("[S2P2 Turn] 最大旋回回数に到達しました。", Owner);
            TraceWarning($"旋回中止: 最大反復回数到達, 残角度={angle:F2}°, 反復={m_loops}/{Parameters.MaxTurnLoops}");
            FailAction();
            return;
        }

        // 向きが変わった場合も現在のクリップを終えてから反対側の開始ポーズへ移行。
        if (m_right != (angle > 0f))
        {
            m_right = angle > 0f;
            TraceInfo($"方向反転: {(m_right ? "右" : "左")} STARTを要求");
            var start = Parameters.GetTurn(m_right, true);
            if (start == null || !m_motion.TryPlay(start, S2P2GroundAnimationPhase.START, start.Euler))
            {
                TraceWarning("旋回中止: 反対側STARTを再生できません");
                FailAction();
            }
            return;
        }

        // 反復区間の基準角度を残り角度に合わせ、許容補正範囲内で調整します。
        var segment = Parameters.GetTurn(m_right, false);
        if (segment == null)
        {
            TraceWarning("旋回中止: LOOP設定がありません");
            FailAction();
            return;
        }
        float basic = m_refs.StateParameters.TurnAnglePerLoop;
        float step = Mathf.Clamp(Mathf.Abs(angle), basic * (1f - Parameters.MaxTurnReduction), basic);
        Vector3 euler = segment.Euler;
        euler.y = (m_right ? 1f : -1f) * step;
        TraceInfo($"LOOP: 反復={m_loops}/{Parameters.MaxTurnLoops}, 回転量={euler}, 基本角度={basic:F2}°");
        if (!m_motion.TryPlay(segment, S2P2GroundAnimationPhase.LOOP, euler))
        {
            TraceWarning("旋回中止: LOOPを再生できません");
            FailAction();
        }
    }
}
