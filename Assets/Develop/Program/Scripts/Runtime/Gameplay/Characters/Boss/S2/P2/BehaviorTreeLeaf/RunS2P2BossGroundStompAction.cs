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

        // 調停器・地上設定・波の残留・クールタイム・連続攻撃制限を確認します。
        var owner = ControllerObject?.Value;
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out m_coordinator) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) ||
            ground.HasActiveWave || !owner.TryGetComponent<BossStateCoolTimeManager>(out var manager) ||
            !manager.IsReady<S2P2BossStompState>() ||
            (ground.LastGroundAction == S2P2BossActionId.STOMP && !(AllowRepeatedStompForTesting?.Value ?? false)))
            return Status.Failure;

        // 旋回から地上攻撃シーケンスを開始します。
        return m_coordinator.TryRequestNormal<S2P2BossTurnState>(out m_ticket) ? Status.Running : Status.Failure;
    }

    /// <summary>現在のチケットの結果を確認し次の地上Stateへ進みます。</summary>
    /// <returns>全State完了時はSuccess、実行継続中はRunning、要求失敗時はFailure。</returns>
    protected override Status OnUpdate()
    {
        // 要求チケットの成功・失敗・実行中を評価します。
        if (m_ticket == null) return Status.Failure;
        if (!m_ticket.IsFinished) return Status.Running;

        // 要求チケットの成功・失敗・実行中を評価します。
        if (m_ticket.Status != S2P2BossRequestStatus.SUCCEEDED) return Status.Failure;

        // 前区間の成功後にだけ、接近・踏みつけ・完了へ順番に進みます。
        ++m_phase;
        switch (m_phase)
        {
            case 1:
                return m_coordinator.TryRequestNormal<S2P2BossStompApproachState>(out m_ticket)
                    ? Status.Running : Status.Failure;
            case 2:
                return m_coordinator.TryRequestNormal<S2P2BossStompState>(out m_ticket)
                    ? Status.Running : Status.Failure;
            default:
                return Status.Success;
        }
    }

    /// <summary>未実行の予約を取り消し参照を解除します。</summary>
    protected override void OnEnd()
    {
        m_coordinator?.CancelQueuedNormal(m_ticket);
        m_ticket = null;
        m_coordinator = null;
    }
}
