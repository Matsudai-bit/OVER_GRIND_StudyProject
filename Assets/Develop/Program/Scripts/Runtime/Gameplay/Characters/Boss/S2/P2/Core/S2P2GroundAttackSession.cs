using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>現在の地上行動が所有する足裏Hitboxのイベント処理と解除を担当します。</summary>
public sealed class S2P2GroundAttackSession
{
    // セッションが有効化した攻撃識別子。
    private readonly HashSet<AttackIdentifier> m_enabled = new();
    // 攻撃セッションの所有者。
    private BossController m_owner;
    // P2攻撃識別子の設定。
    private S2P2BossAttackSettings m_settings;
    // アニメーションイベントの受信先。
    private S2P2GroundAnimationEventReceiver m_receiver;
    // 現在区間のモーション実行担当。
    private S2P2GroundMotionRunner m_runner;
    // 攻撃種類の許可条件。
    private Func<S2P2BossAttackType, bool> m_allow;
    // 攻撃判定の有効化成功時に呼ぶ処理。
    private Action<S2P2BossAttackType> m_started;
    /// <summary>実行中に失敗が発生したか。</summary>
    public bool Failed { get; private set; }

    /// <summary>現在StateのClipイベントのみを受信するセッションを開始します。</summary>
    /// <param name="owner">行動を所有するボス本体のコントローラ。</param>
    /// <param name="refs">P2で使用するシーン参照設定。</param>
    /// <param name="runner">実行対象のモーションランナー。</param>
    /// <param name="allow">指定した攻撃種類を許可する判定関数。</param>
    /// <param name="started">攻撃判定の有効化成功時に呼ぶ任意の処理。</param>
    /// <returns>true：必要な参照を取得しイベントを購読しました。false：参照が不足しています。</returns>
    public bool Initialize(BossController owner, S2P2BossGroundReferences refs, S2P2GroundMotionRunner runner,
        Func<S2P2BossAttackType, bool> allow, Action<S2P2BossAttackType> started = null)
    {
        // セッションの所有者・イベント受信先・攻撃許可条件を記録します。
        m_owner = owner;
        m_receiver = refs.EventReceiver;
        m_runner = runner;
        m_allow = allow;
        m_started = started;

        // 現在のAnimatorとP2攻撃設定の対応を検証します。
        if (m_receiver == null || m_receiver.GetComponent<Animator>() != owner.AnimationController?.CurrentAnimator ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossAttackSettings>(out m_settings))
        {
            S2P2GroundActionLog.Warn(owner, "Attack",
                $"初期化失敗: EventReceiver={m_receiver != null}, " +
                $"Animator一致={m_receiver != null && m_receiver.GetComponent<Animator>() == owner.AnimationController?.CurrentAnimator}, " +
                $"AttackSettings={m_settings != null}");
            return false;
        }

        // 有効な参照を取得した後にのみイベントを購読します。
        m_receiver.AttackEvent += OnAttackEvent;
        return true;
    }

    /// <summary>区間終了時にイベント漏れによる攻撃判定の残留を防止します。</summary>
    public void CloseSegment()
    {
        foreach (var id in m_enabled)
        {
            m_owner.AttackHitboxRegistry?.DisableHitboxes(id);
            S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "Attack", $"区間終了でHitbox解除: {id}");
        }
        m_enabled.Clear();
    }

    /// <summary>他Stateの判定に触れず、自分が所有した判定と購読のみを終了します。</summary>
    public void Stop()
    {
        // 必要な参照と処理条件を確認します。
        if (m_receiver != null) m_receiver.AttackEvent -= OnAttackEvent;
        CloseSegment();
    }

    /// <summary>有効なアニメーションイベントに応じて所有する攻撃判定を切り替えます。</summary>
    /// <param name="evt">受信したアニメーションイベント。</param>
    /// <param name="enable">true：攻撃判定を有効にする。false：無効にする。</param>
    private void OnAttackEvent(AnimationEvent evt, bool enable)
    {
        // 現在実行中の区間から発生したAnimatorイベントに限定します。
        if (evt == null || !evt.isFiredByAnimator || !m_runner.AcceptsEvent(evt.animatorStateInfo) ||
            m_owner.GetStateExecutionStatus() != StateExecutionStatus.RUNNING)
        {
            // 旧区間の残留イベントも含むため、警告ではなく受付対象外として記録します。
            if (evt != null && evt.isFiredByAnimator)
            {
                S2P2GroundActionLog.Info(m_owner, "Attack",
                    $"イベント受付対象外: Type={evt.intParameter}, StateHash={evt.animatorStateInfo.fullPathHash}, " +
                    $"NormalizedTime={evt.animatorStateInfo.normalizedTime:F3}, 実行状態={m_owner.GetStateExecutionStatus()}");
            }

            if (S2P2GroundActionLog.IsDetailEnabled(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT))
                S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "Attack",
                $"受付対象外: Event={evt != null}, FromAnimator={evt != null && evt.isFiredByAnimator}, " +
                $"MotionAccepted={evt != null && evt.isFiredByAnimator && m_runner.AcceptsEvent(evt.animatorStateInfo)}, Status={m_owner.GetStateExecutionStatus()}");
            return;
        }

        S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "Attack",
            $"受付成功: Type={evt.intParameter}, Enable={enable}, StateHash={evt.animatorStateInfo.fullPathHash}");

        // 許可されている攻撃種類を共通の攻撃識別子へ解決します。
        var type = (S2P2BossAttackType)evt.intParameter;
        if (!m_allow(type) || !m_settings.TryGetAttackIdentifier(type, out var id))
        {
            Debug.LogError($"[S2P2 Ground] 無効な攻撃イベント: {type}", m_owner);
            S2P2GroundActionLog.Warn(m_owner, "Attack", $"イベント拒否: 攻撃種別={type} の許可条件またはAttackIdentifier設定が不正");
            Failed = true;
            return;
        }

        // このセッションが所有した判定だけを無効化します。
        if (!enable)
        {
            bool removed = m_enabled.Remove(id);
            if (removed) m_owner.AttackHitboxRegistry.DisableHitboxes(id);
            S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "Attack",
                $"Hitbox無効化要求: Type={type}, Owned={removed}");
            return;
        }

        // 多重有効化を防ぎ、共通の攻撃設定に従って判定を有効にします。
        if (m_enabled.Contains(id))
        {
            S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "Attack", $"重複Startを無視: {type}");
            return;
        }
        if (!m_owner.TryEnableAttackHitboxes(id))
        {
            Debug.LogError($"[S2P2 Ground] 攻撃設定・ダメージ設定を確認してください: {type}", m_owner);
            S2P2GroundActionLog.Warn(m_owner, "Attack", $"Hitbox有効化失敗: {type}");
            Failed = true;
            return;
        }

        // 有効化に成功した判定を追跡し、追加処理へ通知します。
        m_enabled.Add(id);
        S2P2GroundActionLog.Info(m_owner, "Attack", $"Hitbox有効化: {type}");
        m_started?.Invoke(type);
    }

    /// <summary>旋回・移動時の4脚の着地攻撃を許可します。</summary>
    /// <param name="type">検証するP2本体攻撃種類。</param>
    /// <returns>true：4脚の着地攻撃です。false：それ以外の攻撃です。</returns>
    public static bool IsFootAttack(S2P2BossAttackType type) =>
        (int)type >= (int)S2P2BossAttackType.TURN_FOOT_FL && (int)type <= (int)S2P2BossAttackType.TURN_FOOT_RR;
}
