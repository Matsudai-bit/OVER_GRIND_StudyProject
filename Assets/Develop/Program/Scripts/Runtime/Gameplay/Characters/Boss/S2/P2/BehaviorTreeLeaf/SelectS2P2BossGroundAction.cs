using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;
using Action = Unity.Behavior.Action;

/// <summary>共通Decisionを使用して地上行動の分岐フラグを設定します。</summary>
[Serializable, GeneratePropertyBag]
[NodeDescription(name: "Select S2P2 Boss Ground Action",
    story: "Select ground action on [ControllerObject] wall ready [WallAvailable] => stomp [ShouldStomp] wall [ShouldAttach]",
    category: "Action", id: "63aafa8f4b614fb3a36ed984b57cc4eb")]
public partial class SelectS2P2BossGroundAction : Action
{
    [SerializeReference] public BlackboardVariable<BossController> ControllerObject;
    [SerializeReference] public BlackboardVariable<bool> WallAvailable;
    [SerializeReference] public BlackboardVariable<bool> ShouldStomp;
    [SerializeReference] public BlackboardVariable<bool> ShouldAttach;

    protected override Status OnStart()
    {
        if (ShouldStomp == null || ShouldAttach == null) return Status.Failure;
        ShouldStomp.Value = false;
        ShouldAttach.Value = false;
        var owner = ControllerObject?.Value;
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var refs) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out var coordinator) ||
            refs.DecisionParameters == null || !owner.TryGetComponent<BossStateCoolTimeManager>(out var manager))
            return Status.Failure;

        // 割り込み中・波の残留中は新たな地上攻撃を選びません。
        if (!coordinator.IsAvailable || coordinator.IsCompletionPending || ground.HasActiveWave) return Status.Success;
        var action = S2P2BossDecision.SelectGround(refs.DecisionParameters, ground.LastGroundAction,
            manager.IsReady<S2P2BossStompState>(), WallAvailable?.Value ?? false, UnityEngine.Random.value);
        ShouldStomp.Value = action == S2P2BossActionId.STOMP;
        ShouldAttach.Value = action == S2P2BossActionId.WALL_ATTACH;
        return Status.Success;
    }
}
