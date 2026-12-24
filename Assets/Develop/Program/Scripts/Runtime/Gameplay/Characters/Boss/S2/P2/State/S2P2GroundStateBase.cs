using System;
using UnityEngine;

/// <summary>地上Stateの参照・アニメーション・攻撃セッションを共通化します。</summary>
public abstract class S2P2GroundStateBase<TState> : BossActionStateBase<TState>
    where TState : StateBase<BossController>
{
    // 地上モーションの実行担当。
    protected readonly S2P2GroundMotionRunner m_motion = new();
    // 地上の攻撃イベントと判定の所有管理。
    protected readonly S2P2GroundAttackSession m_attack = new();
    // 地上行動で使用する参照。
    protected S2P2BossGroundReferences m_ground;
    // P2共通の参照。
    protected S2P2BossReferences m_refs;
    // ボスの現フェーズ共通参照。
    protected BossPhaseReferences m_phaseRefs;
    /// <summary>地上行動に使用するパラメータ。</summary>
    protected S2P2BossGroundParameterAsset Parameters => m_ground.Parameters;
    /// <summary>プレイヤーのTransform。</summary>
    protected Transform Player => m_phaseRefs?.PlayerTransform;
    /// <summary>距離・方向判定の基準となるOrigin。</summary>
    protected Transform Origin => m_phaseRefs?.Origin;
    /// <summary>ボスの移動に使用するRigidbody。</summary>
    protected Rigidbody Body => Owner.Motor.Body;

    /// <summary>行動共通の必須参照を取得します。</summary>
    /// <param name="allow">指定した攻撃種類を許可する判定関数。</param>
    /// <param name="onAttack">攻撃開始時に実行する任意の通知処理。</param>
    /// <returns>true：共通参照・モーション・攻撃セッションを初期化できました。false：必要な設定が不足しています。</returns>
    protected bool InitializeGround(Func<S2P2BossAttackType, bool> allow, Action<S2P2BossAttackType> onAttack = null)
    {
        // 現在のPhaseから必要な参照を取得し、欠けている項目を識別します。
        var phase = Owner.PhaseController;
        TraceInfo("State開始");
        if (phase == null) return ReportStartFailure("PhaseController");
        if (!phase.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out m_ground))
            return ReportStartFailure("S2P2BossGroundReferences");
        if (!phase.TryGetCurrentPhaseComponent<S2P2BossReferences>(out m_refs))
            return ReportStartFailure("S2P2BossReferences");
        if (!phase.TryGetCurrentPhaseComponent<BossPhaseReferences>(out m_phaseRefs))
            return ReportStartFailure("BossPhaseReferences");
        if (m_refs.StateParameters == null) return ReportStartFailure("StateParameters");
        if (m_refs.DecisionParameters == null) return ReportStartFailure("DecisionParameters");
        if (m_ground.Parameters == null) return ReportStartFailure("GroundParameters");
        if (m_phaseRefs.PlayerTransform == null) return ReportStartFailure("PlayerTransform");
        if (Origin == null) return ReportStartFailure("BossPhaseReferences.Origin");

        // セッションの詳細な失敗は各担当クラスに記録させます。
        if (!m_motion.Initialize(Owner, m_refs, m_ground.Parameters)) return ReportStartFailure("MotionRunner初期化");
        if (!m_attack.Initialize(Owner, m_ground, m_motion, allow, onAttack)) return ReportStartFailure("AttackSession初期化");
        TraceInfo("State初期化完了");
        return true;
    }

    /// <summary>地上Stateの正常な進行情報を通知します。</summary>
    /// <param name="message">現在の状態。</param>
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    protected void TraceInfo(string message) => S2P2GroundActionLog.Info(Owner, GetType().Name, message);

    /// <summary>地上Stateの中止・失敗理由を通知します。</summary>
    /// <param name="reason">中止理由。</param>
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    protected void TraceWarning(string reason) => S2P2GroundActionLog.Warn(Owner, GetType().Name, reason);

    /// <summary>State初期化時の不足項目を通知します。</summary>
    /// <param name="item">取得できなかった参照または初期化処理。</param>
    /// <returns>初期化失敗としてfalse。</returns>
    private bool ReportStartFailure(string item)
    {
        Debug.LogError($"[S2P2 Ground] 初期化失敗: {item}。PhaseRootの参照を確認してください。", Owner);
        TraceWarning($"開始中止: {item}");
        return false;
    }

    /// <summary>実際の前方に対する対象の水平角を取得します。</summary>
    /// <param name="target">水平角を求める対象のワールド座標。</param>
    /// <returns>ボス前方から対象方向までの符号付き水平角（度）。</returns>
    protected float GetSignedAngle(Vector3 target)
    {
        // 以降の処理に必要な値を計算します。
        if (Origin == null || Body == null) return float.PositiveInfinity;
        Vector3 direction = Vector3.ProjectOnPlane(target - Origin.position, Vector3.up);
        return direction.sqrMagnitude <= 0.0001f ? 0f :
            Vector3.SignedAngle(Vector3.ProjectOnPlane(Body.rotation * Vector3.forward, Vector3.up),
                direction, Vector3.up);
    }

    /// <summary>プレイヤーまでの水平距離を取得します。</summary>
    protected float PlayerDistance => Player == null || Origin == null ? float.PositiveInfinity :
        Vector3.ProjectOnPlane(Player.position - Origin.position, Vector3.up).magnitude;

    /// <summary>区間完了時に判定を解除し、次の区間は派生Stateが決めます。</summary>
    /// <param name="deltaTime">前回更新からの経過秒数。</param>
    protected sealed override void UpdateAction(float deltaTime)
    {
        // モーションの進行と攻撃セッションの異常を監視します。
        m_motion.Tick(deltaTime);
        if (m_motion.Failed || m_attack.Failed)
        {
            TraceWarning($"実行中止: MotionFailed={m_motion.Failed}, AttackFailed={m_attack.Failed}（詳細は直前のログ）");
            FailAction();
            return;
        }

        // 区間完了後に所有判定を解除し、派生Stateへ遷移判断を委譲します。
        if (!m_motion.IsCompleted) return;
        m_attack.CloseSegment();
        OnSegmentCompleted();
    }

    /// <summary>区間の正常完了後に各State固有の処理を実行します。</summary>
    protected abstract void OnSegmentCompleted();

    /// <summary>保留中の移動姿勢を物理更新で適用します。</summary>
    protected override void UpdatePhysicsAction() => m_motion.FixedTick();

    /// <summary>現在の攻撃セッションとモーション再生を終了します。</summary>
    protected override void StopAction()
    {
        TraceInfo("State停止処理（正常終了・中止共通）");
        m_attack.Stop();
        m_motion.Stop();
    }
}
