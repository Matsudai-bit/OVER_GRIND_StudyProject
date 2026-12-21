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
    protected Transform Player => m_phaseRefs.PlayerTransform;
    /// <summary>ボスの移動に使用するRigidbody。</summary>
    protected Rigidbody Body => Owner.Motor.Body;

    /// <summary>行動共通の必須参照を取得します。</summary>
    /// <param name="allow">指定した攻撃種類を許可する判定関数。</param>
    /// <param name="onAttack">攻撃開始時に実行する任意の通知処理。</param>
    /// <returns>true：共通参照・モーション・攻撃セッションを初期化できました。false：必要な設定が不足しています。</returns>
    protected bool InitializeGround(Func<S2P2BossAttackType, bool> allow, Action<S2P2BossAttackType> onAttack = null)
    {
        // 現在のPhaseから地上行動・汎用・P2固有の参照を解決し、両セッションを初期化します。
        var phase = Owner.PhaseController;
        if (phase != null &&
            phase.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out m_ground) &&
            phase.TryGetCurrentPhaseComponent<S2P2BossReferences>(out m_refs) &&
            phase.TryGetCurrentPhaseComponent<BossPhaseReferences>(out m_phaseRefs) &&
            m_refs.StateParameters != null && m_refs.DecisionParameters != null &&
            m_ground.Parameters != null && m_phaseRefs.PlayerTransform != null &&
            m_motion.Initialize(Owner, m_refs, m_ground.Parameters) &&
            m_attack.Initialize(Owner, m_ground, m_motion, allow, onAttack)) return true;

        // 必須設定が不足している場合は原因調査用のログを出力します。
        Debug.LogError("[S2P2 Ground] PhaseRootの参照・Animator・ActionPhase・攻撃設定を確認してください。", Owner);
        return false;
    }

    /// <summary>実際の前方に対する対象の水平角を取得します。</summary>
    /// <param name="target">水平角を求める対象のワールド座標。</param>
    /// <returns>ボス前方から対象方向までの符号付き水平角（度）。</returns>
    protected float GetSignedAngle(Vector3 target)
    {
        // 以降の処理に必要な値を計算します。
        Vector3 direction = Vector3.ProjectOnPlane(target - Body.position, Vector3.up);
        return direction.sqrMagnitude <= 0.0001f ? 0f :
            Vector3.SignedAngle(Vector3.ProjectOnPlane(Body.rotation * Vector3.forward, Vector3.up),
                direction, Vector3.up);
    }

    /// <summary>プレイヤーまでの水平距離を取得します。</summary>
    protected float PlayerDistance => Player == null ? float.PositiveInfinity :
        Vector3.ProjectOnPlane(Player.position - Body.position, Vector3.up).magnitude;

    /// <summary>区間完了時に判定を解除し、次の区間は派生Stateが決めます。</summary>
    /// <param name="deltaTime">前回更新からの経過秒数。</param>
    protected sealed override void UpdateAction(float deltaTime)
    {
        // モーションの進行と攻撃セッションの異常を監視します。
        m_motion.Tick(deltaTime);
        if (m_motion.Failed || m_attack.Failed)
        {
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
        m_attack.Stop();
        m_motion.Stop();
    }
}
