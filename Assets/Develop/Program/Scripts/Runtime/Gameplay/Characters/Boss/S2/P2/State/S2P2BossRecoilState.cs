using MotionCurves;
using UnityEngine;

/// <summary>破壊された脚に対応する専用のけ反りアニメーションを監視します。</summary>
public sealed class S2P2BossRecoilState : BossActionStateBase<S2P2BossRecoilState>
{
    // 破壊された脚。
    private readonly S2P2WeakCableId m_cableId;
    // Trigger要求と実際の再生開始・終了の監視。
    private readonly AnimatorTriggerPlayback m_animation = new();
    // 設定不備検出用タイマー。
    private float m_elapsed;
    // のけ反りの監視上限時間。
    private float m_watchdog;

    /// <summary>破壊された脚を指定してのけ反りStateを生成します。</summary>
    /// <param name="cableId">破壊された弱点ID。</param>
    public S2P2BossRecoilState(S2P2WeakCableId cableId)
    {
        m_cableId = cableId;
    }

    /// <summary>脚別Triggerでのけ反りを要求します。</summary>
    /// <returns>true：開始要求に成功しました。false：必須設定が不足しています。</returns>
    protected override bool TryStartAction()
    {
        // 現在フェーズのパラメータを取得します。
        if (Owner.PhaseController == null ||
            !Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var references) ||
            references.AnimationParameters == null || references.StateParameters == null)
        {
            Debug.LogError("[S2P2 Recoil] 必須パラメータが設定されていません。", Owner);
            return false;
        }

        // 専用リアクション中は移動を止めます。発生済みの独立波には触れません。
        Owner.Motor?.StopHorizontalMovement();
        var settings = references.AnimationParameters;
        var animator = Owner.AnimationController?.CurrentAnimator;
        m_elapsed = 0f;
        m_watchdog = references.StateParameters.RecoilWatchdogSeconds;

        // 再生要求と監視対象を分離して設定します。
        if (!m_animation.TryBegin(animator, settings.LayerIndex, settings.GetRecoilTrigger(m_cableId),
            settings.GetRecoilStateIdentifier(m_cableId), out string error))
        {
            Debug.LogError($"[S2P2 Recoil] {m_cableId}: {error}", Owner);
            return false;
        }

        return true;
    }

    /// <summary>実際のクリップの末端を監視します。</summary>
    /// <param name="deltaTime">前フレームからの経過秒数。</param>
    protected override void UpdateAction(float deltaTime)
    {
        // 再生開始待ちと再生中を区別し、完了時だけ状態を終了します。
        m_elapsed += deltaTime;
        var status = m_animation.Poll(out _, out string error);
        if (status == AnimatorTriggerPlayback.Status.COMPLETED)
        {
            CompleteAction();
            return;
        }

        // 不正な遷移・未設定による永久待機を防止します。
        if (status == AnimatorTriggerPlayback.Status.FAILED || m_elapsed >= m_watchdog)
        {
            Debug.LogError($"[S2P2 Recoil] {m_cableId} の再生を完了できませんでした。{error}", Owner);
            FailAction();
        }
    }

    /// <summary>自分の未消費Triggerと残留移動を解除します。</summary>
    protected override void StopAction()
    {
        m_animation.Cancel();
        Owner?.Motor?.StopHorizontalMovement();
    }
}
