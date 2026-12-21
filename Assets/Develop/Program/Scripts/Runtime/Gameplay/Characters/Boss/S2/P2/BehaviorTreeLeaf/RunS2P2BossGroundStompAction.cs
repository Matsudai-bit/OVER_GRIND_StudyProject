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
    private S2P2BossInterruptCoordinator m_coordinator;
    private S2P2BossStateTicket m_ticket;
    private int m_phase;

    protected override Status OnStart()
    {
        m_coordinator = null;
        m_ticket = null;
        m_phase = 0;
        var owner = ControllerObject?.Value;
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out m_coordinator) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) ||
            ground.HasActiveWave || !owner.TryGetComponent<BossStateCoolTimeManager>(out var manager) ||
            !manager.IsReady<S2P2BossStompState>() ||
            (ground.LastGroundAction == S2P2BossActionId.STOMP && !(AllowRepeatedStompForTesting?.Value ?? false)))
            return Status.Failure;
        return m_coordinator.TryRequestNormal<S2P2BossTurnState>(out m_ticket) ? Status.Running : Status.Failure;
    }

    protected override Status OnUpdate()
    {
        if (m_ticket == null) return Status.Failure;
        if (!m_ticket.IsFinished) return Status.Running;
        if (m_ticket.Status != S2P2BossRequestStatus.SUCCEEDED) return Status.Failure;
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

    protected override void OnEnd()
    {
        m_coordinator?.CancelQueuedNormal(m_ticket);
        m_ticket = null;
        m_coordinator = null;
    }
}
