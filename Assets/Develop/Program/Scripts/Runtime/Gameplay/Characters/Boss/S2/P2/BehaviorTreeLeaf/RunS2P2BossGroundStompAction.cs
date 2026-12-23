using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;
using Action = Unity.Behavior.Action;

/// <summary>方向転換→接近→踏みつけを調停器経由で順番に実行するGraphノード。</summary>
[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Run S2P2 Boss Ground Stomp",
    story: "Run ground stomp on [ControllerObject] (repeat test [AllowRepeatedStompForTesting])",
    category: "Action", id: "08eb0ed5426046eca7705d01a9646a93")]
public partial class RunS2P2BossGroundStompAction : Action
{
    [SerializeReference] public BlackboardVariable<BossController> ControllerObject;
    [SerializeReference] public BlackboardVariable<bool> AllowRepeatedStompForTesting;
    // 現在フェーズのState要求調停器。
    private S2P2BossInterruptCoordinator m_coordinator;
    // 現在実行中のState要求チケット。
    private S2P2BossStateTicket m_ticket;
    // 旋回・接近・踏みつけの実行段階。
    private int m_phase;

    /// <summary>踏みつけ実行条件を確認し方向転換Stateを予約します。</summary>
    /// <returns>予約できた場合はRunning、実行条件や参照の不備があればFailure。</returns>
    protected override Status OnStart()
    {
        // Graphノードの前回実行情報を初期化します。
        m_coordinator = null;
        m_ticket = null;
        m_phase = 0;
        var owner = ControllerObject?.Value;
        S2P2GroundActionLog.Info(owner, "Graph/Stomp", "踏みつけシーケンス開始");

        // 必須参照を取得し、拒否理由を個別に通知します。
        if (owner == null || owner.PhaseController == null)
            return Reject("ControllerObject または PhaseController が未設定");
        if (!owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out m_coordinator))
            return Reject("InterruptCoordinator が未登録");
        if (!owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground))
            return Reject("GroundReferences が未登録");
        if (ground.HasActiveWave)
            return Reject("前回の衝撃波が残留中");
        if (!owner.TryGetComponent<BossStateCoolTimeManager>(out var manager))
            return Reject("BossStateCoolTimeManager が未設定");
        if (!manager.IsReady<S2P2BossStompState>())
            return Reject("踏みつけクールタイム中");
        if (ground.LastGroundAction == S2P2BossActionId.STOMP && !(AllowRepeatedStompForTesting?.Value ?? false))
            return Reject("連続踏みつけ禁止（repeat test OFF）");

        // 旋回から地上攻撃シーケンスを開始します。
        return Request<S2P2BossTurnState>();
    }

    /// <summary>現在のチケットの結果を確認し次の地上Stateへ進みます。</summary>
    /// <returns>全State完了時はSuccess、実行継続中はRunning、要求失敗時はFailure。</returns>
    protected override Status OnUpdate()
    {
        // チケットが終端に達するまで待機し、途中経過は調停器側で通知します。
        if (m_ticket == null) return Reject("State要求チケットがありません");
        if (!m_ticket.IsFinished) return Status.Running;

        if (m_ticket.Status != S2P2BossRequestStatus.SUCCEEDED)
            return Reject($"State要求終了: {m_ticket.StateName} / {m_ticket.Status}");

        S2P2GroundActionLog.Info(ControllerObject?.Value, "Graph/Stomp", $"{m_ticket.StateName} 成功");

        // 前Stateが成功した場合だけ次の行動を要求します。
        ++m_phase;
        switch (m_phase)
        {
            case 1:
                return Request<S2P2BossStompApproachState>();
            case 2:
                return Request<S2P2BossStompState>();
            default:
                S2P2GroundActionLog.Info(ControllerObject?.Value, "Graph/Stomp", "踏みつけシーケンス成功");
                return Status.Success;
        }
    }

    /// <summary>次のStateを調停器に要求し結果を通知します。</summary>
    /// <typeparam name="TState">要求するState型。</typeparam>
    /// <returns>受付時はRunning、拒否時はFailure。</returns>
    private Status Request<TState>() where TState : StateBase<BossController>
    {
        // 調停器側で実際の拒否理由・実行状態を記録します。
        if (!m_coordinator.TryRequestNormal<TState>(out m_ticket))
            return Reject($"{typeof(TState).Name} の予約を拒否されました");

        S2P2GroundActionLog.Info(ControllerObject?.Value, "Graph/Stomp", $"State予約: {typeof(TState).Name}");
        return Status.Running;
    }

    /// <summary>Graphの中止理由を通知して失敗を返します。</summary>
    /// <param name="reason">開始または継続できない理由。</param>
    /// <returns>Behavior GraphのFailure。</returns>
    private Status Reject(string reason)
    {
        S2P2GroundActionLog.Warn(ControllerObject?.Value, "Graph/Stomp", $"中止: {reason}");
        return Status.Failure;
    }

    /// <summary>未実行の予約を取り消し参照を解除します。</summary>
    protected override void OnEnd()
    {
        // 外部からGraphが停止された場合も、現在の要求状態を記録します。
        if (m_ticket != null && !m_ticket.IsFinished)
            S2P2GroundActionLog.Warn(ControllerObject?.Value, "Graph/Stomp",
                $"Graph終了（未完了）: {m_ticket.StateName} / {m_ticket.Status}");

        m_coordinator?.CancelQueuedNormal(m_ticket);
        m_ticket = null;
        m_coordinator = null;
    }
}
