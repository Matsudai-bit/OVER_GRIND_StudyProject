using MotionCurves;
using UnityEngine;

/// <summary>P2地上で次の行動を待機するStateです。</summary>
public sealed class S2P2BossIdleState : BossActionStateBase<S2P2BossIdleState>
{
    // 待機経過時間
    private float m_elapsed;
    // 待機時間
    private float m_duration;
    // 自分が発行した待機Triggerの解除に使用するAnimator。
    private Animator m_animator;
    // 発行済みの待機Trigger名。
    private string m_idleTrigger;

    /// <summary>待機アニメーションとタイマーを開始します。</summary>
    /// <returns>true：開始成功。false：必須設定不足。</returns>
    protected override bool TryStartAction()
    {
        // 必要な参照と処理条件を確認します。
        if (Owner.PhaseController == null ||
            !Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var references) ||
            references.StateParameters == null)
        {
            Debug.LogError("[S2P2 Idle] StateParameters がありません。", Owner);
            return false;
        }

        m_elapsed = 0f;
        m_duration = references.StateParameters.IdleDuration;
        S2P2GroundActionLog.Info(Owner, "Idle", $"待機開始: {m_duration:F2}s");
        Owner.Motor?.StopHorizontalMovement();

        var settings = references.AnimationParameters;
        var animator = Owner.AnimationController?.CurrentAnimator;

        // 仮素材の段階でも待機タイマーの動作確認を可能にします。
        if (settings != null && animator != null && animator.isActiveAndEnabled &&
            settings.LayerIndex >= 0 && settings.LayerIndex < animator.layerCount &&
            AnimatorTriggerPlayback.HasParameter(animator, settings.IdleTrigger, AnimatorControllerParameterType.Trigger))
        {
            // 既に待機を再生中ならTriggerを再発行せず、ループを継続します。
            var state = animator.IsInTransition(settings.LayerIndex)
                ? animator.GetNextAnimatorStateInfo(settings.LayerIndex)
                : animator.GetCurrentAnimatorStateInfo(settings.LayerIndex);
            if (!AnimatorTriggerPlayback.MatchesState(state, settings.IdleStateIdentifier))
            {
                m_animator = animator;
                m_idleTrigger = settings.IdleTrigger;
                animator.ResetTrigger(m_idleTrigger);
                animator.SetTrigger(m_idleTrigger);
                TraceAnimator($"ResetTrigger / SetTrigger({m_idleTrigger})", animator, settings);
            }
            else
            {
                TraceAnimator("既存Idle継続（Triggerなし）", animator, settings);
            }
        }
        else
        {
            Debug.LogWarning("[S2P2 Idle] Idle Trigger未設定。待機タイマーのみ実行します。", Owner);
            TraceAnimator("Idle要求なし（設定・Animator・Triggerを確認）", animator, settings);
        }

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>待機時間の経過を監視します。</summary>
    /// <param name="deltaTime">前フレームからの秒数。</param>
    protected override void UpdateAction(float deltaTime)
    {
        m_elapsed += deltaTime;

        // 必要な参照と処理条件を確認します。
        if (m_elapsed >= m_duration)
        {
            S2P2GroundActionLog.Info(Owner, "Idle", $"待機完了: {m_elapsed:F2}s");
            if (Owner.PhaseController != null &&
                Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var references) && references != null)
                TraceAnimator("待機タイマー完了", Owner.AnimationController?.CurrentAnimator, references.AnimationParameters);

            CompleteAction();
        }
    }

    /// <summary>未消費の待機Triggerだけを解除します。</summary>
    protected override void StopAction()
    {
        // 割り込みや次の行動に古い再生要求を残さないようにします。
        if (m_animator != null && AnimatorTriggerPlayback.HasParameter(m_animator, m_idleTrigger,
            AnimatorControllerParameterType.Trigger))
        {
            m_animator.ResetTrigger(m_idleTrigger);
            S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.IDLE, "Idle", $"Stop / ResetTrigger({m_idleTrigger})");
        }

        m_animator = null;
        m_idleTrigger = null;
    }
    /// <summary>Idleの開始・終了時の実Animator状態を通知します。</summary>
    /// <param name="message">診断の理由。</param>
    /// <param name="animator">対象Animator。</param>
    /// <param name="settings">アニメーション接続設定。</param>
    private void TraceAnimator(string message, Animator animator, S2P2BossAnimationParameterAsset settings)
    {
        if (!S2P2GroundActionLog.IsDetailEnabled(Owner, S2P2GroundDiagnosticCategory.IDLE)) return;

        int layer = settings != null ? settings.LayerIndex : -1;
        bool valid = animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null &&
            settings != null && layer >= 0 && layer < animator.layerCount;
        bool matches = valid && AnimatorTriggerPlayback.MatchesState(animator.IsInTransition(layer)
            ? animator.GetNextAnimatorStateInfo(layer) : animator.GetCurrentAnimatorStateInfo(layer), settings.IdleStateIdentifier);
        S2P2GroundActionLog.Detail(Owner, S2P2GroundDiagnosticCategory.IDLE, "Idle",
            $"{message}: Expected={settings?.IdleStateIdentifier}, Matched={matches}, Elapsed={m_elapsed:F2}/{m_duration:F2}s, {AnimatorTriggerPlayback.DescribeAnimator(animator, layer)}");
    }
}
