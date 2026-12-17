using UnityEngine;

/// <summary>攻撃設定のInspectorと識別情報の共通基底です。</summary>
public abstract class BossAttackSettingsBase : MonoBehaviour
{
    /// <summary>従来の攻撃設定でAnimator Triggerが必須かを取得します。</summary>
    public virtual bool RequiresAnimationTrigger => true;
}
