using UnityEngine;

/// <summary>脚別踏みつけを再生し、独立した波の終了とクリップ末端を待って復帰します。</summary>
public sealed class S2P2BossStompState : S2P2GroundStateBase<S2P2BossStompState>
{
    // 今回の踏みつけで選んだ前脚。
    private S2P2WeakCableId m_leg;
    // 今回の脚に対応する攻撃種類。
    private S2P2BossAttackType m_attackType;
    // 脚別の踏みつけモーションセット。
    private S2P2GroundMotionSet m_set;
    // 着地イベントから発生した独立波。
    private GroundShockwave m_wave;
    // 選択した脚の波発生Transform。
    private Transform m_origin;
    // 現在再生中の踏みつけ区間。
    private S2P2GroundAnimationPhase m_phase;
    // 着地イベントを受信したか。
    private bool m_impact;
    // 波の開始処理が失敗したか。
    private bool m_waveFailed;

    /// <summary>実行条件と前脚・波の発生参照を確定し踏みつけを開始します。</summary>
    /// <returns>true：踏みつけの開始区間を再生できました。false：実行条件や参照を満たしません。</returns>
    protected override bool TryStartAction()
    {
        // 必要参照と踏みつけの実行条件を検証します。
        if (!InitializeGround(type => type == m_attackType, OnImpact)) return false;
        if (!Owner.TryGetComponent<BossStateCoolTimeManager>(out var manager))
            return RejectStart("BossStateCoolTimeManager未設定");
        if (!manager.IsReady<S2P2BossStompState>()) return RejectStart("クールタイム中");
        if (m_ground.HasActiveWave) return RejectStart("前回の衝撃波が残留中");

        TraceInfo($"踏みつけ開始判定: 距離={PlayerDistance:F2}/{Parameters.StompRange:F2}m, " +
            $"角度={GetSignedAngle(Player.position):F2}° (許容±{m_refs.StateParameters.TurnTolerance:F2}°)");
        if (PlayerDistance > Parameters.StompRange) return RejectStart("攻撃可能距離外");
        if (Mathf.Abs(GetSignedAngle(Player.position)) > m_refs.StateParameters.TurnTolerance)
            return RejectStart("正面許容角度外");

        // プレイヤー位置に応じて前脚を選び、攻撃・波の発生地点・モーションを対応させます。
        m_leg = S2P2BossDecision.SelectStompLeg(Body.rotation * Vector3.right,
            Vector3.ProjectOnPlane(Player.position - Origin.position, Vector3.up), m_ground.PreviousStompLeg);
        m_attackType = m_leg == S2P2WeakCableId.FL ? S2P2BossAttackType.STOMP_FL : S2P2BossAttackType.STOMP_FR;
        m_origin = m_leg == S2P2WeakCableId.FL ? m_refs.StompWaveOriginFL : m_refs.StompWaveOriginFR;
        m_set = Parameters.GetStomp(m_leg);
        TraceInfo($"選択脚={m_leg}, 攻撃={m_attackType}, 波Origin={(m_origin != null ? m_origin.name : "未設定")}");

        // 当たり判定に必須な設定と視覚表現の警告を区別します。
        string waveError = null;
        string visualWarning = null;
        if (m_origin == null || m_set == null || m_set.Start == null || m_set.Loop == null || m_set.End == null ||
            !m_ground.TryValidateStompWave(m_phaseRefs.EffectEmitter, out waveError, out visualWarning))
        {
            Debug.LogError("[S2P2 Stomp] 波パラメータ・発生Transform・クリップ設定を確認してください。", Owner);
            return RejectStart($"波または脚別設定が不正: Origin={m_origin != null}, " +
                $"Parameters={m_ground.StompWaveParameters != null}, START={m_set?.Start != null}, " +
                $"LOOP={m_set?.Loop != null}, END={m_set?.End != null}, 波検証={waveError ?? "未実施"}");
        }

        // 表示不備は着地時に生成メッシュで補完します。Stateを失敗にしません。
        S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.SHOCKWAVE, "Shockwave",
            $"波設定検証成功: Mode={m_ground.StompWaveVisualMode}, Parameters={m_ground.StompWaveParameters.name}, " +
            $"Origin={m_origin.name}, Position={m_origin.position}, VisualWarning={visualWarning}");
        if (!string.IsNullOrEmpty(visualWarning))
            S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.SHOCKWAVE, "Shockwave",
                $"表示設定の警告（着地時は生成メッシュを使用）: {visualWarning}", true);

        // 開始区間を再生できた場合だけ踏みつけ履歴を更新します。
        m_phase = S2P2GroundAnimationPhase.START;
        if (!TryPlay(m_set.Start)) return RejectStart("START再生要求失敗");
        m_ground.RecordStomp(m_leg);
        return true;
    }

    /// <summary>踏みつけ開始の拒否理由を通知します。</summary>
    /// <param name="reason">実行を開始できない理由。</param>
    /// <returns>開始失敗としてfalse。</returns>
    private bool RejectStart(string reason)
    {
        TraceWarning($"踏みつけ開始中止: {reason}");
        return false;
    }

    /// <summary>踏みつけ開始クリップの着地イベントで一度だけ独立波を発生させます。</summary>
    /// <param name="type">着地イベントで有効化された攻撃種類。</param>
    private void OnImpact(S2P2BossAttackType type)
    {
        // 開始Clipでの重複着地イベントを無視します。
        if (m_phase != S2P2GroundAnimationPhase.START || m_impact)
        {
            S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.SHOCKWAVE, "Shockwave",
                $"波生成を省略: Phase={m_phase}, ImpactAlreadyReceived={m_impact}");
            return;
        }
        m_impact = true;
        TraceInfo($"着地イベント受信: {type}, 波発生位置={m_origin.position}");

        // ボスStateとは独立した波を生成し、開始できなかった場合は破棄します。
        if (!m_ground.TrySpawnStompWave(m_origin.position, m_phaseRefs.EffectEmitter, out m_wave, out string error))
        {
            m_waveFailed = true;
            Debug.LogError($"[S2P2 Stomp] 衝撃波開始失敗: {error}", Owner);
            TraceWarning($"衝撃波開始失敗: {error}");
            return;
        }

        // 成功した波をPhaseRootに登録し、後続の地上攻撃選択でも参照できるようにします。
        m_ground.TrackWave(m_wave);
        TraceInfo("衝撃波生成成功");
        S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.SHOCKWAVE, "Shockwave",
            $"波生成成功: Instance={m_wave.GetInstanceID()}, Position={m_origin.position}, " +
            $"Requested={m_ground.StompWaveVisualMode}, Actual={m_wave.ActiveVisualMode}");
    }

    /// <summary>波の発生・完了状態に応じて反復または復帰区間へ進みます。</summary>
    protected override void OnSegmentCompleted()
    {
        TraceInfo($"区間終了: {m_phase}, 着地={m_impact}, 波生成失敗={m_waveFailed}, 波稼働中={m_wave != null && !m_wave.IsCompleted}");

        // 復帰Clipの末端で行動を完了し、クールタイムを開始します。
        if (m_phase == S2P2GroundAnimationPhase.END)
        {
            TraceInfo($"踏みつけ完了条件成立: クールタイム={m_refs.DecisionParameters.StompCoolTime:F2}s");
            CompleteAction(m_refs.DecisionParameters.StompCoolTime);
            return;
        }

        // 波の開始イベント漏れや生成失敗を検出します。
        if (!m_impact || m_waveFailed)
        {
            Debug.LogError("[S2P2 Stomp] 開始Clipに有効な踏みつけAttackStartイベントがありません。", Owner);
            TraceWarning(m_waveFailed ? "踏みつけ中止: 波初期化失敗" : "踏みつけ中止: 有効な着地イベント未受信");
            FailAction();
            return;
        }

        // 波の消滅まではLoopを反復。終了しても再生中のLoopは途中終了しない。
        if (m_wave != null && !m_wave.IsCompleted)
        {
            m_phase = S2P2GroundAnimationPhase.LOOP;
            TraceInfo("LOOP継続: 衝撃波の終了待ち");
            if (!TryPlay(m_set.Loop)) FailAction();
        }
        else
        {
            m_phase = S2P2GroundAnimationPhase.END;
            TraceInfo("ENDへ移行: 衝撃波終了");
            if (!TryPlay(m_set.End)) FailAction();
        }
    }

    /// <summary>指定踏みつけ区間を現在のPhase値と速度倍率で再生します。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <returns>true：踏みつけ区間を再生できました。false：再生できませんでした。</returns>
    private bool TryPlay(S2P2GroundMotionSegment segment)
    {
        if (m_motion.TryPlay(segment, m_phase, segment.Euler, m_set.SpeedMultiplier, false))
            return true;

        TraceWarning($"踏みつけ中止: {m_phase} の再生要求失敗");
        return false;
    }
}
