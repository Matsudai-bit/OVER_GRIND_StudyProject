using System;

/// <summary>Behavior Graphが状態変更要求と実行結果を追跡するチケットです。</summary>
public sealed class S2P2BossStateTicket
{
    // 要求するState型
    private readonly Type m_stateType;
    // 割り込み優先度
    private readonly S2P2BossRequestPriority m_priority;
    // StateMachine変更予約を実行する処理
    private readonly Action m_dispatch;
    // 予約時点の旧State
    private StateBase<BossController> m_previousState;
    // 実際に起動されたStateインスタンス
    private StateBase<BossController> m_startedState;
    // チケット独自の状態
    private S2P2BossRequestStatus m_status;

    /// <summary>要求の優先度。</summary>
    public S2P2BossRequestPriority Priority => m_priority;
    /// <summary>要求の状態。</summary>
    public S2P2BossRequestStatus Status => m_status;
    /// <summary>要求が終端状態に達したか。</summary>
    public bool IsFinished => m_status == S2P2BossRequestStatus.SUCCEEDED ||
        m_status == S2P2BossRequestStatus.FAILED || m_status == S2P2BossRequestStatus.CANCELLED;

    internal S2P2BossStateTicket(Type stateType, S2P2BossRequestPriority priority, Action dispatch)
    {
        m_stateType = stateType;
        m_priority = priority;
        m_dispatch = dispatch;
        m_status = S2P2BossRequestStatus.QUEUED;
    }

    /// <summary>StateMachineに変更を予約します。</summary>
    internal void Dispatch(StateBase<BossController> previousState)
    {
        if (m_status != S2P2BossRequestStatus.QUEUED) return;
        m_previousState = previousState;
        m_status = S2P2BossRequestStatus.DISPATCHED;
        m_dispatch();
    }

    /// <summary>実際に開始した新Stateを特定し、実行結果を監視します。</summary>
    internal void Observe(StateBase<BossController> current, StateExecutionStatus executionStatus)
    {
        if (IsFinished) return;

        if (m_status == S2P2BossRequestStatus.DISPATCHED)
        {
            if (current == null || ReferenceEquals(current, m_previousState) ||
                current.GetType() != m_stateType)
            {
                // 他の直接変更要求等により予約が消えた場合は、過去の同型Stateを成功扱いしない。
                m_status = S2P2BossRequestStatus.FAILED;
                return;
            }
            m_startedState = current;
            m_status = S2P2BossRequestStatus.RUNNING;
        }

        if (m_status != S2P2BossRequestStatus.RUNNING) return;
        if (!ReferenceEquals(m_startedState, current))
        {
            m_status = S2P2BossRequestStatus.CANCELLED;
            return;
        }
        if (executionStatus == StateExecutionStatus.SUCCEEDED)
            m_status = S2P2BossRequestStatus.SUCCEEDED;
        else if (executionStatus == StateExecutionStatus.FAILED)
            m_status = S2P2BossRequestStatus.FAILED;
    }

    /// <summary>対象Stateが実際に開始されており、まだ実行中かを確認します。</summary>
    internal bool IsExecuting(StateBase<BossController> current, StateExecutionStatus executionStatus)
    {
        if (IsFinished || executionStatus != StateExecutionStatus.RUNNING || current == null)
            return false;
        if (m_status == S2P2BossRequestStatus.DISPATCHED)
            return !ReferenceEquals(current, m_previousState) && current.GetType() == m_stateType;
        return m_status == S2P2BossRequestStatus.RUNNING && ReferenceEquals(current, m_startedState);
    }

    /// <summary>事前要求または実行の追跡をキャンセルします。</summary>
    internal void Cancel()
    {
        if (!IsFinished) m_status = S2P2BossRequestStatus.CANCELLED;
    }
}
