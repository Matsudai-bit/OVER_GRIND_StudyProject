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

    /// <summary>地上行動を選択し踏みつけと壁張り付きの分岐フラグを出力します。</summary>
    /// <returns>分岐フラグを出力できた場合はSuccess、参照や設定不備はFailure。</returns>
    protected override Status OnStart()
    {
        // 出力先のBlackboardを検証し、前回選択の結果を初期化します。
        if (ShouldStomp == null || ShouldAttach == null)
        {
            S2P2GroundActionLog.Warn(ControllerObject?.Value, "Graph/Select", "ShouldStomp / ShouldAttach のBlackboard参照が未設定");
            return Status.Failure;
        }
        ShouldStomp.Value = false;
        ShouldAttach.Value = false;

        // 現フェーズの意思決定設定と攻撃クールタイム管理を取得します。
        var owner = ControllerObject?.Value;
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var refs) ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossInterruptCoordinator>(out var coordinator) ||
            refs.DecisionParameters == null || !owner.TryGetComponent<BossStateCoolTimeManager>(out var manager))
        {
            S2P2GroundActionLog.Warn(owner, "Graph/Select", "地上行動選択に必要なPhase参照・DecisionParameters・CoolTimeManagerが未取得");
            return Status.Failure;
        }

        // 割り込み中・波の残留中は新たな地上攻撃を選びません。
        if (!coordinator.IsAvailable || coordinator.IsCompletionPending || ground.HasActiveWave)
        {
            S2P2GroundActionLog.Info(owner, "Graph/Select",
                $"地上行動保留: Available={coordinator.IsAvailable}, CompletionPending={coordinator.IsCompletionPending}, ActiveWave={ground.HasActiveWave}");
            return Status.Success;
        }

        // 準備できている候補と乱数から行動を選択し、分岐条件をBlackboardへ反映します。
        bool canStomp = manager.IsReady<S2P2BossStompState>();
        bool canAttach = WallAvailable?.Value ?? false;
        float roll = UnityEngine.Random.value;
        var action = S2P2BossDecision.SelectGround(refs.DecisionParameters, ground.LastGroundAction,
            canStomp, canAttach, roll);
        S2P2GroundActionLog.Info(owner, "Graph/Select",
            $"選択={action}, 前回={ground.LastGroundAction}, 踏みつけReady={canStomp}, 壁Ready={canAttach}, 抽選={roll:F3}");
        ShouldStomp.Value = action == S2P2BossActionId.STOMP;
        ShouldAttach.Value = action == S2P2BossActionId.WALL_ATTACH;
        return Status.Success;
    }
}
