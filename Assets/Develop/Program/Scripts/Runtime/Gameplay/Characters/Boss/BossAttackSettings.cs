using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ボスの攻撃設定を管理します。
/// </summary>
/// <typeparam name="TAttackType">攻撃種類。</typeparam>
public abstract class BossAttackSettings<TAttackType> : BossAttackSettingsBase
    where TAttackType : Enum
{
    /// <summary>
    /// 攻撃ごとの設定です。
    /// </summary>
    [Serializable]
    protected sealed class AttackSetting
    {
        // 攻撃種類
        [SerializeField]
        private TAttackType m_attackType;

        // 攻撃ID
        [SerializeField]
        private AttackIdentifier m_attackIdentifier;

        // Animator Trigger名
        [SerializeField]
        private string m_animationTriggerName;

        /// <summary>
        /// 攻撃種類を取得します。
        /// </summary>
        public TAttackType AttackType => m_attackType;

        /// <summary>
        /// 攻撃IDを取得します。
        /// </summary>
        public AttackIdentifier AttackIdentifier =>
            m_attackIdentifier;

        /// <summary>
        /// Animator Trigger名を取得します。
        /// </summary>
        public string AnimationTriggerName =>
            m_animationTriggerName;
    }

    // 攻撃設定一覧
    [SerializeField]
    private List<AttackSetting> m_attackSettings = new();

    /// <summary>
    /// 指定攻撃の設定を取得します。
    /// </summary>
    /// <param name="attackType">対象の攻撃種類。</param>
    /// <param name="attackIdentifier">対応する攻撃識別子を返す出力先。</param>
    /// <param name="animationTriggerName">取得したAnimator Trigger名。</param>
    /// <returns>true：指定した攻撃設定が見つかり必要項目が設定済みです。false：未登録または設定不備です。</returns>
    public bool TryGetAttackSetting(
        TAttackType attackType,
        out AttackIdentifier attackIdentifier,
        out string animationTriggerName)
    {
        EqualityComparer<TAttackType> comparer =
            EqualityComparer<TAttackType>.Default;

        // 必要な参照と処理条件を確認します。
        if (m_attackSettings == null)
        {
            attackIdentifier = null;
            animationTriggerName = string.Empty;
            return false;
        }

        foreach (AttackSetting attackSetting in m_attackSettings)
        {
            if (attackSetting == null ||
                !comparer.Equals(
                    attackSetting.AttackType,
                    attackType))
            {
                continue;
            }

            attackIdentifier =
                attackSetting.AttackIdentifier;

            animationTriggerName =
                attackSetting.AnimationTriggerName;

            return attackIdentifier != null &&
                   (!RequiresAnimationTrigger ||
                    !string.IsNullOrEmpty(animationTriggerName));
        }

        attackIdentifier = null;
        animationTriggerName = string.Empty;

        // 処理結果を呼び出し元へ返します。
        return false;
    }

    /// <summary>アニメーション設定とは独立して攻撃IDを取得します。</summary>
    /// <param name="attackType">攻撃種類。</param>
    /// <param name="attackIdentifier">取得した攻撃ID。</param>
    /// <returns>true：IDを取得しました。false：未登録です。</returns>
    public bool TryGetAttackIdentifier(TAttackType attackType, out AttackIdentifier attackIdentifier)
    {
        attackIdentifier = null;

        // 必要な参照と処理条件を確認します。
        if (m_attackSettings == null) return false;

        foreach (AttackSetting setting in m_attackSettings)
        {
            if (setting == null || !EqualityComparer<TAttackType>.Default.Equals(setting.AttackType, attackType))
                continue;

            attackIdentifier = setting.AttackIdentifier;
            return attackIdentifier != null;
        }

        // 処理結果を呼び出し元へ返します。
        return false;
    }
}
