using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;
using Action = Unity.Behavior.Action;

/// <summary>IdleStateを予約し、実際に開始した個体の完了結果まで待機するGraphノードです。</summary>
[Serializable, GeneratePropertyBag]
[NodeDescription(
    name: "Run S2P2 Boss Idle",
    story: "Run Stage2 Phase2 idle on [ControllerObject]",
    category: "Action",
    id: "e6deb00d09ca4b3aa18ee396e459fb1a")]
public partial class RunS2P2BossIdleAction : Action
{
    // 対象Boss。Unity Behavior生成ノードの規約に合わせ公開フィールドを使用。
    [SerializeReference] public BlackboardVariable<BossController> ControllerObject;

    // 状態変更の調停器
    private S2P2BossInterruptCoordinator m_coordinator;
    // 新しいStateの実行チケット
    private S2P2BossStateTicket m_ticket;

    /// <summary>Idleを予約します。</summary>
    /// <returns>予約結果。</returns>
    protected override Status OnStart()
    {
        m_coordinator = null;
        m_ticket = null;
        var owner = ControllerObject?.Value;

        // 必要な参照と処理条件を確認します。
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out m_coordinator))
        {
            S2P2GroundActionLog.Warn(owner, "Graph/Idle", "ControllerObject / PhaseController / InterruptCoordinator が未取得");
            return Status.Failure;
        }

        // 処理結果を呼び出し元へ返します。
        return m_coordinator.TryRequestNormal<S2P2BossIdleState>(out m_ticket)
            ? Status.Running : Status.Failure;
    }

    /// <summary>チケットの結果を待機します。</summary>
    /// <returns>現在の実行結果。</returns>
    protected override Status OnUpdate()
    {
        // 必要な参照と処理条件を確認します。
        if (m_ticket == null) return Status.Failure;
        if (m_ticket.Status == S2P2BossRequestStatus.SUCCEEDED) return Status.Success;
        return m_ticket.IsFinished ? Status.Failure : Status.Running;
    }

    /// <summary>未実行の予約を取り消します。</summary>
    protected override void OnEnd()
    {
        m_coordinator?.CancelQueuedNormal(m_ticket);
        m_ticket = null;
        m_coordinator = null;
    }
}
