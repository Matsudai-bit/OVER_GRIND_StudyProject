using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>現在の地上行動が所有する足裏Hitboxのイベント処理と解除を担当します。</summary>
public sealed class S2P2GroundAttackSession
{
    private readonly HashSet<AttackIdentifier> m_enabled = new();
    private BossController m_owner;
    private S2P2BossAttackSettings m_settings;
    private S2P2GroundAnimationEventReceiver m_receiver;
    private S2P2GroundMotionRunner m_runner;
    private Func<S2P2BossAttackType, bool> m_allow;
    private Action<S2P2BossAttackType> m_started;
    public bool Failed { get; private set; }

    /// <summary>現在StateのClipイベントのみを受信するセッションを開始します。</summary>
    public bool Initialize(BossController owner, S2P2BossGroundReferences refs, S2P2GroundMotionRunner runner,
        Func<S2P2BossAttackType, bool> allow, Action<S2P2BossAttackType> started = null)
    {
        m_owner = owner;
        m_receiver = refs.EventReceiver;
        m_runner = runner;
        m_allow = allow;
        m_started = started;
        if (m_receiver == null || m_receiver.GetComponent<Animator>() != owner.AnimationController?.CurrentAnimator ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossAttackSettings>(out m_settings))
            return false;
        m_receiver.AttackEvent += OnAttackEvent;
        return true;
    }

    /// <summary>区間終了時にイベント漏れによる攻撃判定の残留を防止します。</summary>
    public void CloseSegment()
    {
        foreach (var id in m_enabled) m_owner.AttackHitboxRegistry?.DisableHitboxes(id);
        m_enabled.Clear();
    }

    /// <summary>他Stateの判定に触れず、自分が所有した判定と購読のみを終了します。</summary>
    public void Stop()
    {
        if (m_receiver != null) m_receiver.AttackEvent -= OnAttackEvent;
        CloseSegment();
    }

    private void OnAttackEvent(AnimationEvent evt, bool enable)
    {
        if (evt == null || !evt.isFiredByAnimator || m_runner.StateHash == 0 ||
            evt.animatorStateInfo.fullPathHash != m_runner.StateHash || m_runner.IsCompleted || m_runner.Failed ||
            m_owner.GetStateExecutionStatus() != StateExecutionStatus.RUNNING) return;

        var type = (S2P2BossAttackType)evt.intParameter;
        if (!m_allow(type) || !m_settings.TryGetAttackIdentifier(type, out var id))
        {
            Debug.LogError($"[S2P2 Ground] 無効な攻撃イベント: {type}", m_owner);
            Failed = true;
            return;
        }
        if (!enable)
        {
            if (m_enabled.Remove(id)) m_owner.AttackHitboxRegistry.DisableHitboxes(id);
            return;
        }
        if (m_enabled.Contains(id)) return;
        if (!m_owner.TryEnableAttackHitboxes(id))
        {
            Debug.LogError($"[S2P2 Ground] 攻撃設定・ダメージ設定を確認してください: {type}", m_owner);
            Failed = true;
            return;
        }
        m_enabled.Add(id);
        m_started?.Invoke(type);
    }

    /// <summary>旋回・移動時の4脚の着地攻撃を許可します。</summary>
    public static bool IsFootAttack(S2P2BossAttackType type) =>
        (int)type >= (int)S2P2BossAttackType.TURN_FOOT_FL && (int)type <= (int)S2P2BossAttackType.TURN_FOOT_RR;
}
