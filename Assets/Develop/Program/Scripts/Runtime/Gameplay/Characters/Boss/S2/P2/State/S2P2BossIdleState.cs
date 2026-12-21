using UnityEngine;

/// <summary>P2地上で次の行動を待機するStateです。</summary>
public sealed class S2P2BossIdleState : BossActionStateBase<S2P2BossIdleState>
{
    // 待機経過時間
    private float m_elapsed;
    // 待機時間
    private float m_duration;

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
        Owner.Motor?.StopHorizontalMovement();

        var settings = references.AnimationParameters;
        var animator = Owner.AnimationController?.CurrentAnimator;

        // 仮素材の段階でも待機ロジックの動作確認を可能にする。
        if (settings != null && animator != null &&
            !string.IsNullOrEmpty(settings.IdleStatePath) &&
            settings.LayerIndex >= 0 && settings.LayerIndex < animator.layerCount &&
            animator.HasState(settings.LayerIndex, Animator.StringToHash(settings.IdleStatePath)))
        {
            animator.Play(Animator.StringToHash(settings.IdleStatePath), settings.LayerIndex, 0f);
        }
        else
        {
            Debug.LogWarning("[S2P2 Idle] Idleアニメーション未設定。待機タイマーのみ実行します。", Owner);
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
        if (m_elapsed >= m_duration) CompleteAction();
    }
}
