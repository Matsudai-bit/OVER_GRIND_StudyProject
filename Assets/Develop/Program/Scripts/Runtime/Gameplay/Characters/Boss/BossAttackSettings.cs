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
    public bool TryGetAttackSetting(
        TAttackType attackType,
        out AttackIdentifier attackIdentifier,
        out string animationTriggerName)
    {
        EqualityComparer<TAttackType> comparer =
            EqualityComparer<TAttackType>.Default;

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

        return false;
    }

    /// <summary>アニメーション設定とは独立して攻撃IDを取得します。</summary>
    /// <param name="attackType">攻撃種類。</param>
    /// <param name="attackIdentifier">取得した攻撃ID。</param>
    /// <returns>true：IDを取得しました。false：未登録です。</returns>
    public bool TryGetAttackIdentifier(TAttackType attackType, out AttackIdentifier attackIdentifier)
    {
        attackIdentifier = null;
        if (m_attackSettings == null) return false;

        foreach (AttackSetting setting in m_attackSettings)
        {
            if (setting == null || !EqualityComparer<TAttackType>.Default.Equals(setting.AttackType, attackType))
                continue;

            attackIdentifier = setting.AttackIdentifier;
            return attackIdentifier != null;
        }
        return false;
    }
}
