using System.Collections.Generic;
using System.Linq;
using MotionCurves;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Play開始時の実際の接続設定とAnimator Controllerを記録します。構成の変更は行いません。</summary>
internal static class S2P2GroundSettingsSnapshotEditor
{
    // 同一のPhaseRootをシーンロードとPlay開始の双方で記録しないための集合。
    private static readonly HashSet<int> m_captured = new();

    /// <summary>新しいPlay Modeに備えて記録済みの参照を初期化します。</summary>
    public static void Reset() => m_captured.Clear();

    /// <summary>記録を許可したP2参照がロード済みのシーン内にあるか確認します。</summary>
    /// <returns>true：対象が存在します。false：記録対象なし。</returns>
    public static bool HasRecordingTarget()
    {
        foreach (var ground in Object.FindObjectsByType<S2P2BossGroundReferences>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var settings = ground.Parameters;
            if (settings != null && settings.EnableGroundDiagnostics && settings.RecordGroundActionLog) return true;
        }

        return false;
    }

    /// <summary>ロード済みのP2参照を一度だけ走査します。</summary>
    /// <param name="scene">指定時はそのシーンのみ。未指定時は全シーン。</param>
    public static void Capture(Scene? scene = null)
    {
        // 無効化中のPhaseRootも含め、後からボスが起動する場合に備えます。
        foreach (var ground in Object.FindObjectsByType<S2P2BossGroundReferences>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (scene.HasValue && ground.gameObject.scene != scene.Value) continue;
            if (!S2P2GroundActionLog.IsDetailEnabled(ground.Parameters, S2P2GroundDiagnosticCategory.SETTINGS)) continue;
            if (!m_captured.Add(ground.GetInstanceID())) continue;

            // 診断の不備がゲームの実行を妨げないようにします。
            try
            {
                CaptureGround(ground);
            }
            catch (System.Exception exception)
            {
                Write(ground, $"設定診断の取得失敗: {exception.Message}", true);
            }
        }
    }

    /// <summary>地上行動と衝撃波の実参照を記録します。</summary>
    /// <param name="ground">対象PhaseRootの追加参照。</param>
    private static void CaptureGround(S2P2BossGroundReferences ground)
    {
        var settings = ground.Parameters;
        var references = ground.GetComponent<S2P2BossReferences>();
        var owner = ground.GetComponentInParent<BossController>();
        var phase = ground.GetComponent<BossPhaseReferences>();
        var animator = ground.EventReceiver != null ? ground.EventReceiver.GetComponent<Animator>() : null;
        var current = owner != null ? owner.AnimationController?.CurrentAnimator : null;

        Write(ground, $"設定スナップショット: Scene={ground.gameObject.scene.path}, Asset={settings.name}, " +
            $"Enabled={settings.EnableGroundDiagnostics}, Console={settings.ShowGroundActionLog}, Record={settings.RecordGroundActionLog}, Categories={settings.DiagnosticCategories}");
        Write(ground, $"PhaseParameter={settings.PhaseParameter}, AdvanceTrigger={settings.AdvanceTrigger}, " +
            $"StompRange={settings.StompRange:F3}, Watchdog={settings.SegmentWatchdog:F3}, Samples={settings.PreflightSamples}, " +
            $"PositionTolerance={settings.PositionTolerance:F3}, RotationTolerance={settings.RotationTolerance:F3}, " +
            $"FootprintTolerance={settings.FootprintTolerance:F3}, FootprintSampleDistance={settings.FootprintSampleDistance:F3}");
        Write(ground, $"Boss={NameOf(owner)}, P2References={NameOf(references)}, EventReceiver={NameOf(ground.EventReceiver)}, " +
            $"ReceiverAnimator={NameOf(animator)}, CurrentAnimator={NameOf(current)}, PhaseReferences={NameOf(phase)}, " +
            $"Origin={NameOf(phase?.Origin)}, OriginPosition={(phase != null && phase.Origin != null ? phase.Origin.position.ToString() : "未設定")}, " +
            $"NavMeshSurface={NameOf(phase?.NavMeshSurface)}, Footprint={NameOf(phase?.NavMeshFootprint)}, " +
            $"Navigation={NameOf(owner?.Navigation)}",
            owner == null || references == null || animator == null || phase == null ||
            phase.Origin == null || phase.NavMeshSurface == null || phase.NavMeshFootprint == null);
        if (current != null && current != animator) Write(ground, "CurrentAnimatorとEventReceiverのAnimatorが不一致（フェーズ切替前の場合は要確認）", true);
        Write(ground, $"波発生Transform: FL={NameOf(references?.StompWaveOriginFL)}, FR={NameOf(references?.StompWaveOriginFR)}",
            references == null || references.StompWaveOriginFL == null || references.StompWaveOriginFR == null);

        // 波Prefabとパラメータを実際の検証関数で確認します。
        var wave = ground.StompWavePrefab;
        var waveParameters = ground.StompWaveParameters;
        Write(ground, $"Wave設定: Mode={ground.StompWaveVisualMode}, Parameters={NameOf(waveParameters)}, " +
            $"Prefab={NameOf(wave)}, EffectId={ground.StompWaveEffectId}, Emitter={NameOf(phase?.EffectEmitter)}, " +
            $"MeshMaterial={NameOf(ground.StompWaveMeshMaterial)}");
        if (!ground.TryValidateStompWave(phase?.EffectEmitter, out string error, out string warning))
            Write(ground, $"Wave必須設定NG: {error}", true);
        else if (!string.IsNullOrEmpty(warning))
            Write(ground, $"Wave表示警告（生成メッシュへ切替可能）: {warning}", true);
        else Write(ground, "Wave設定検証OK");

        var animation = references?.AnimationParameters;
        var state = references?.StateParameters;
        if (state != null) Write(ground, $"IdleDuration={state.IdleDuration:F3}, TurnTolerance={state.TurnTolerance:F3}, TurnAnglePerLoop={state.TurnAnglePerLoop:F3}");
        if (references == null || animation == null || state == null || references.DecisionParameters == null)
            Write(ground, "P2 ReferencesのAnimation/State/Decision Parametersを確認してください。", true);
        if (animator == null || animation == null) return;

        // 実際の監視レイヤーで設定されたTrigger・State/Tagを記録します。
        var triggers = new HashSet<string>();
        var identifiers = new HashSet<string>();
        AddName(triggers, settings.AdvanceTrigger);
        AddName(triggers, animation.IdleTrigger);
        AddName(identifiers, animation.IdleStateIdentifier);
        Write(ground, $"Idle: Trigger={animation.IdleTrigger}, State/Tag={animation.IdleStateIdentifier}, Layer={animation.LayerIndex}");
        AddSegment(ground, "TurnLeft.Start", settings.GetTurn(false, true), true, triggers, identifiers);
        AddSegment(ground, "TurnLeft.Loop", settings.GetTurn(false, false), false, triggers, identifiers);
        AddSegment(ground, "TurnRight.Start", settings.GetTurn(true, true), true, triggers, identifiers);
        AddSegment(ground, "TurnRight.Loop", settings.GetTurn(true, false), false, triggers, identifiers);
        for (int i = 0; i < S2P2BossReferences.SLOT_COUNT; ++i)
            AddSet(ground, $"Approach[{i}]", settings.GetApproach(i), triggers, identifiers);
        AddSet(ground, "Stomp.FL", settings.GetStomp(S2P2WeakCableId.FL), triggers, identifiers);
        AddSet(ground, "Stomp.FR", settings.GetStomp(S2P2WeakCableId.FR), triggers, identifiers);
        CaptureController(ground, animator, animation.LayerIndex, triggers, identifiers);
    }

    /// <summary>空文字を除外して診断用集合へ登録します。</summary>
    /// <param name="names">登録先。</param>
    /// <param name="value">名前。</param>
    private static void AddName(HashSet<string> names, string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) names.Add(value);
    }

    /// <summary>各区間の接続と移動量を記録します。</summary>
    /// <param name="ground">対象参照。</param>
    /// <param name="label">区間名。</param>
    /// <param name="segment">区間設定。</param>
    /// <param name="start">開始区間か。</param>
    /// <param name="triggers">必要Triggerの集合。</param>
    /// <param name="identifiers">監視State/Tagの集合。</param>
    private static void AddSegment(S2P2BossGroundReferences ground, string label, S2P2GroundMotionSegment segment,
        bool start, HashSet<string> triggers, HashSet<string> identifiers)
    {
        if (segment == null)
        {
            Write(ground, $"{label}: 未設定", true);
            return;
        }

        if (start) AddName(triggers, segment.StartTrigger);
        AddName(identifiers, segment.StateIdentifier);
        Write(ground, $"{label}: State/Tag={segment.StateIdentifier}, Trigger={(start ? segment.StartTrigger : ground.Parameters.AdvanceTrigger)}, " +
            $"Curve={NameOf(segment.Curve)}, Speed={segment.Speed}, Translation={segment.Translation}, Euler={segment.Euler}",
            string.IsNullOrWhiteSpace(segment.StateIdentifier) || (start && string.IsNullOrWhiteSpace(segment.StartTrigger)));
    }

    /// <summary>開始・反復・終了の区間を登録します。</summary>
    /// <param name="ground">対象参照。</param>
    /// <param name="label">セット名。</param>
    /// <param name="set">モーションセット。</param>
    /// <param name="triggers">必要Trigger。</param>
    /// <param name="identifiers">監視State/Tag。</param>
    private static void AddSet(S2P2BossGroundReferences ground, string label, S2P2GroundMotionSet set,
        HashSet<string> triggers, HashSet<string> identifiers)
    {
        AddSegment(ground, label + ".Start", set?.Start, true, triggers, identifiers);
        AddSegment(ground, label + ".Loop", set?.Loop, false, triggers, identifiers);
        AddSegment(ground, label + ".End", set?.End, false, triggers, identifiers);
    }

    /// <summary>実Controllerのパラメータ・State・Transitionを読み取り専用で取得します。</summary>
    /// <param name="ground">対象参照。</param>
    /// <param name="animator">イベント受信先Animator。</param>
    /// <param name="layer">監視レイヤー。</param>
    /// <param name="triggers">必要Trigger。</param>
    /// <param name="identifiers">監視State/Tag。</param>
    private static void CaptureController(S2P2BossGroundReferences ground, Animator animator, int layer,
        HashSet<string> triggers, HashSet<string> identifiers)
    {
        RuntimeAnimatorController runtime = animator.runtimeAnimatorController;
        Write(ground, $"Animator={animator.name}, Controller={NameOf(runtime)}, Layer={layer}, RootMotion={animator.applyRootMotion}, " +
            $"Speed={animator.speed}, Culling={animator.cullingMode}, UpdateMode={animator.updateMode}", animator.applyRootMotion);
        while (runtime is AnimatorOverrideController overrideController)
        {
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            overrideController.GetOverrides(overrides);
            foreach (var pair in overrides)
                Write(ground, $"Override: {NameOf(pair.Key)} -> {NameOf(pair.Value)}, Loop={(pair.Value != null && pair.Value.isLooping)}");

            runtime = overrideController.runtimeAnimatorController;
        }
        if (!(runtime is AnimatorController controller) || layer < 0 || layer >= controller.layers.Length)
        {
            Write(ground, "AnimatorControllerまたは監視Layerを取得できません。", true);
            return;
        }

        foreach (var parameter in controller.parameters)
            Write(ground, $"Parameter: {parameter.name}, Type={parameter.type}, DefaultInt={parameter.defaultInt}, DefaultBool={parameter.defaultBool}, DefaultFloat={parameter.defaultFloat}");
        foreach (string trigger in triggers)
            if (!controller.parameters.Any(p => p.name == trigger && p.type == AnimatorControllerParameterType.Trigger))
                Write(ground, $"必要Triggerの登録/型不正: {trigger}", true);
        if (!controller.parameters.Any(p => p.name == ground.Parameters.PhaseParameter && p.type == AnimatorControllerParameterType.Int))
            Write(ground, $"必要Intの登録/型不正: {ground.Parameters.PhaseParameter}", true);

        // 入れ子のStateMachineもフルパスで対応付けます。
        var states = new Dictionary<AnimatorState, string>();
        var machines = new Dictionary<AnimatorStateMachine, string>();
        var selected = controller.layers[layer];
        CollectPaths(selected.stateMachine, selected.name, states, machines);
        var conditions = new HashSet<string>();
        foreach (var item in states)
        {
            var state = item.Key;
            string fullPath = item.Value;
            Write(ground, $"State: {fullPath}, FullHash={Animator.StringToHash(fullPath)}, ShortHash={Animator.StringToHash(state.name)}, " +
                $"Tag={state.tag}, TagHash={Animator.StringToHash(state.tag ?? string.Empty)}, Motion={NameOf(state.motion)}, Loop={(state.motion is AnimationClip clip && clip.isLooping)}");
            foreach (var transition in state.transitions)
                CaptureTransition(ground, fullPath, transition, states, machines, conditions);
        }

        foreach (var item in machines)
        {
            Write(ground, $"StateMachine: {item.Value}, DefaultState={NameOf(item.Key.defaultState)}");
            foreach (var transition in item.Key.anyStateTransitions)
                CaptureTransition(ground, item.Value + ".AnyState", transition, states, machines, conditions);
            foreach (var transition in item.Key.entryTransitions)
                CaptureTransition(ground, item.Value + ".Entry", transition, states, machines, conditions);
            foreach (var child in item.Key.stateMachines)
                foreach (var transition in item.Key.GetStateMachineTransitions(child.stateMachine))
                    CaptureTransition(ground, machines[child.stateMachine], transition, states, machines, conditions);
        }

        foreach (string trigger in triggers)
            if (!conditions.Contains(trigger)) Write(ground, $"監視Layer内の遷移条件でTriggerが見つかりません: {trigger}", true);
        foreach (string identifier in identifiers)
            if (!states.Any(item => item.Key.name == identifier || item.Key.tag == identifier || item.Value == identifier))
                Write(ground, $"監視Layer内にState/Tagが見つかりません: {identifier}", true);
    }

    /// <summary>StateMachineの階層とStateのフルパスを収集します。</summary>
    /// <param name="machine">対象StateMachine。</param>
    /// <param name="prefix">レイヤーを含む階層名。</param>
    /// <param name="states">Stateと名前の対応。</param>
    /// <param name="machines">StateMachineと名前の対応。</param>
    private static void CollectPaths(AnimatorStateMachine machine, string prefix,
        Dictionary<AnimatorState, string> states, Dictionary<AnimatorStateMachine, string> machines)
    {
        if (machine == null || machines.ContainsKey(machine)) return;
        machines.Add(machine, prefix);
        foreach (var child in machine.states) states[child.state] = prefix + "." + child.state.name;
        foreach (var child in machine.stateMachines)
            CollectPaths(child.stateMachine, prefix + "." + child.stateMachine.name, states, machines);
    }

    /// <summary>遷移元・遷移先と全条件を記録します。</summary>
    /// <param name="ground">対象参照。</param>
    /// <param name="source">遷移元の階層名。</param>
    /// <param name="transition">遷移情報。</param>
    /// <param name="states">Stateの名前対応。</param>
    /// <param name="machines">StateMachineの名前対応。</param>
    /// <param name="conditions">出現した条件パラメータ。</param>
    private static void CaptureTransition(S2P2BossGroundReferences ground, string source, AnimatorTransitionBase transition,
        Dictionary<AnimatorState, string> states, Dictionary<AnimatorStateMachine, string> machines, HashSet<string> conditions)
    {
        if (transition == null) return;

        string destination = transition.isExit ? "Exit" :
            transition.destinationState != null && states.TryGetValue(transition.destinationState, out string statePath) ? statePath :
            transition.destinationStateMachine != null && machines.TryGetValue(transition.destinationStateMachine, out string machinePath) ? machinePath : "(未特定)";
        var conditionList = transition.conditions;
        foreach (var condition in conditionList) conditions.Add(condition.parameter);
        string detail = string.Join(", ", conditionList.Select(c => $"{c.parameter} {c.mode} {c.threshold}"));
        string timing = transition is AnimatorStateTransition stateTransition
            ? $", HasExitTime={stateTransition.hasExitTime}, ExitTime={stateTransition.exitTime}, Duration={stateTransition.duration}, FixedDuration={stateTransition.hasFixedDuration}, Offset={stateTransition.offset}, CanTransitionToSelf={stateTransition.canTransitionToSelf}, Interruption={stateTransition.interruptionSource}"
            : string.Empty;
        Write(ground, $"Transition: {source} -> {destination}, Name={transition.name}, Conditions=[{detail}], Mute={transition.mute}, Solo={transition.solo}{timing}" +
            (conditionList.Length == 0 ? " (条件なし: 自動遷移候補)" : ""));
    }

    /// <summary>Unityオブジェクトの名前または未設定を返します。</summary>
    /// <param name="value">診断対象。</param>
    /// <returns>表示名。</returns>
    private static string NameOf(Object value) => value != null ? value.name : "未設定";

    /// <summary>設定診断をConsoleと直近ログの指定経路へ送ります。</summary>
    /// <param name="ground">対象参照。</param>
    /// <param name="message">診断内容。</param>
    /// <param name="warning">警告か。</param>
    private static void Write(S2P2BossGroundReferences ground, string message, bool warning = false) =>
        S2P2GroundActionLog.Snapshot(ground.Parameters, ground, message, warning);
}
