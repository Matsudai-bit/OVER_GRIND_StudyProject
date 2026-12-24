using System.Collections.Generic;
using UnityEngine;

/// <summary>ボス2のフェーズ別本体攻撃設定を適用・解除します。</summary>
[DisallowMultipleComponent]
public sealed class S2BossPhaseAttackSettingsProvider : BossPhaseAttackSettingsProvider
{
    // フェーズ専用ダメージ設定
    [SerializeField, Header("攻撃ダメージ設定")]
    private S2BossAttackDamageParameterAsset m_parameterAsset;
    // IDと実際の判定の対応
    [SerializeField, Header("Hitbox対応")]
    private List<AttackHitboxBinding<S2BossHitboxId>> m_hitboxBindings = new();
    // 攻撃と使用判定の対応
    [SerializeField, Header("攻撃Hitbox設定")]
    private List<AttackHitboxGroup<S2BossHitboxId>> m_hitboxGroups = new();
    // BossRootのダメージ管理
    [SerializeField, Header("参照")]
    private S2BossAttackDamageController m_attackDamageController;
    // BossRootのHitbox管理
    [SerializeField]
    private AttackHitboxRegistry m_attackHitboxRegistry;

    /// <summary>このフェーズのダメージAssetを取得します。</summary>
    public S2BossAttackDamageParameterAsset ParameterAsset => m_parameterAsset;

    /// <summary>全設定を検証し、成功した場合のみランタイムへ適用します。</summary>
    /// <returns>true：適用しました。false：不備があります。</returns>
    public override bool ApplyDamageSettings()
    {
        ResolveReferences();
        if (!HasOwnRootReferences())
        {
            Debug.LogError("[S2] BossRootのDamageController / HitboxRegistryを確認してください。", this);
            return false;
        }

        // 過去の設定が残らないように、再適用時も先に解除します。
        ClearDamageSettings();

        if (!BossPhaseAttackSettingsUtility.TryBuild(m_parameterAsset, m_hitboxBindings,
                m_hitboxGroups, out var runtimeGroups, out var error))
        {
            Debug.LogWarning("[S2] 攻撃設定未適用: " + error, this);
            return false;
        }

        if (!m_attackDamageController.SetDamageSettings(m_parameterAsset, m_hitboxBindings))
            return false;

        if (!m_attackHitboxRegistry.SetHitboxGroups(runtimeGroups))
        {
            ClearDamageSettings();
            return false;
        }

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>本体の攻撃設定を解除します。独立した電撃波・子蜘蛛には触れません。</summary>
    public override void ClearDamageSettings()
    {
        ResolveReferences();

        // 別のボスの参照を誤指定しても、そのボスの設定を解除しません。
        if (!HasOwnRootReferences()) return;
        m_attackHitboxRegistry.ClearHitboxGroups();
        m_attackDamageController.ClearDamageSettings();
    }

    /// <summary>親のBossRootから未設定参照を取得します。</summary>
    private void ResolveReferences()
    {
        // 必要な参照と処理条件を確認します。
        if (m_attackDamageController == null)
            m_attackDamageController = GetComponentInParent<S2BossAttackDamageController>(true);
        if (m_attackHitboxRegistry == null)
            m_attackHitboxRegistry = GetComponentInParent<AttackHitboxRegistry>(true);
    }

    /// <summary>同じBossRootへの参照かを確認します。</summary>
    /// <returns>true：ダメージ管理とRegistryが同じBossRootに属します。false：参照が不正です。</returns>
    private bool HasOwnRootReferences()
    {
        // 処理対象の参照を取得します。
        var owner = GetComponentInParent<BossController>(true);
        return owner != null && m_attackDamageController != null && m_attackHitboxRegistry != null &&
            m_attackDamageController.gameObject == owner.gameObject &&
            m_attackHitboxRegistry.gameObject == owner.gameObject &&
            owner.GetComponent<AttackDamageControllerBase>() == m_attackDamageController &&
            (owner.AttackDamageController == null || owner.AttackDamageController == m_attackDamageController);
    }

    /// <summary>Inspector追加時に本体攻撃設定への参照を補完します。</summary>
    private void Reset() => ResolveReferences();
}
