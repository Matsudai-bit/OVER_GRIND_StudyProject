using UnityEngine;

/// <summary>P2の既存Asset参照を共通のフェーズパラメータへ供給します。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossPhaseParameterProvider : BossPhaseParameterProvider
{
    // 既存のP2参照設定（Assetの二重管理を避けます）
    [SerializeField, Header("P2参照")]
    private S2P2BossReferences m_references;

    /// <summary>P2の設定を型別に登録します。既存Referencesの利用も継続できます。</summary>
    /// <returns>フェーズパラメータ。参照不足時は空データ。</returns>
    public override BossPhaseParameters CreatePhaseParameters()
    {
        // 必要な参照と処理条件を確認します。
        if (m_references == null) m_references = GetComponent<S2P2BossReferences>();
        if (m_references == null)
        {
            Debug.LogWarning("[S2P2] P2 Referencesが未設定です。", this);
            return BossPhaseParameters.Empty;
        }
        return BossPhaseParameters.Create(m_references.DecisionParameters,
            m_references.StateParameters, m_references.AnimationParameters);
    }
}
