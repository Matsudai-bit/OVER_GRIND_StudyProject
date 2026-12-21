using UnityEngine;

/// <summary>破壊された脚に対応した専用のけ反りアニメーションを再生します。</summary>
public sealed class S2P2BossRecoilState : BossActionStateBase<S2P2BossRecoilState>
{
    // 破壊された脚
    private readonly S2P2WeakCableId m_cableId;
    // 開始時にキャッシュしたAnimator
    private Animator m_animator;
    // 現在のレイヤー・状態
    private int m_layerIndex;
    // のけ反りStateのフルパスハッシュ。
    private int m_stateHash;
    // 設定不備検出用タイマー
    private float m_elapsed;
    // のけ反りの監視時間。
    private float m_watchdog;
    // 再生を指示したフレーム（旧StateInfoの誤読を防止）
    private int m_startFrame;

    /// <summary>破壊された脚を指定してのけ反りStateを生成します。</summary>
    /// <param name="cableId">破壊された弱点ID。</param>
    public S2P2BossRecoilState(S2P2WeakCableId cableId)
    {
        m_cableId = cableId;
    }

    /// <summary>脚別アニメーションを先頭から再生します。</summary>
    /// <returns>true：開始成功。false：必須設定不足。</returns>
    protected override bool TryStartAction()
    {
        // 必要な参照と処理条件を確認します。
        if (Owner.PhaseController == null ||
            !Owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossReferences>(out var references) ||
            references.AnimationParameters == null || references.StateParameters == null)
        {
            Debug.LogError("[S2P2 Recoil] 必須パラメータが設定されていません。", Owner);
            return false;
        }

        // 専用リアクションは移動を停止。既に発生した波や子蜘蛛は操作しない。
        Owner.Motor?.StopHorizontalMovement();

        var settings = references.AnimationParameters;
        m_animator = Owner.AnimationController?.CurrentAnimator;
        m_layerIndex = settings.LayerIndex;
        m_watchdog = references.StateParameters.RecoilWatchdogSeconds;
        string statePath = settings.GetRecoilStatePath(m_cableId);
        if (m_animator == null || string.IsNullOrEmpty(statePath) ||
            m_layerIndex < 0 || m_layerIndex >= m_animator.layerCount)
        {
            Debug.LogError($"[S2P2 Recoil] {m_cableId} のAnimator参照が不正です。", Owner);
            return false;
        }

        m_stateHash = Animator.StringToHash(statePath);
        if (!m_animator.HasState(m_layerIndex, m_stateHash))
        {
            Debug.LogError($"[S2P2 Recoil] Animator Stateが見つかりません: {statePath}", Owner);
            return false;
        }

        m_elapsed = 0f;
        m_startFrame = Time.frameCount;

        // 同じ脚以外への割り込みにも、最新のStateを先頭から確実に再生する。
        m_animator.Play(m_stateHash, m_layerIndex, 0f);

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>再生中のクリップの末端を監視します。</summary>
    /// <param name="deltaTime">前フレームからの秒数。</param>
    protected override void UpdateAction(float deltaTime)
    {
        // 必要な参照と処理条件を確認します。
        if (m_animator == null)
        {
            FailAction();
            return;
        }

        // Animatorが新しい再生要求を評価した次のフレームから確認する。
        if (m_startFrame == Time.frameCount) return;
        m_elapsed += deltaTime;

        var info = m_animator.GetCurrentAnimatorStateInfo(m_layerIndex);
        if (info.fullPathHash == m_stateHash && info.loop)
        {
            Debug.LogError("[S2P2 Recoil] のけ反りクリップはLoop Timeを無効にしてください。", Owner);
            FailAction();
            return;
        }
        if (info.fullPathHash == m_stateHash && !m_animator.IsInTransition(m_layerIndex) &&
            info.normalizedTime >= 1f)
        {
            CompleteAction();
            return;
        }

        // 未設定・誤った遷移・停止状態による永久待機を避ける安全装置。
        if (m_elapsed >= m_watchdog)
        {
            Debug.LogError($"[S2P2 Recoil] {m_cableId} の再生終了を確認できませんでした。", Owner);
            FailAction();
        }
    }

    /// <summary>のけ反りState所有の移動だけを停止します。</summary>
    protected override void StopAction()
    {
        Owner?.Motor?.StopHorizontalMovement();
        m_animator = null;
    }
}
