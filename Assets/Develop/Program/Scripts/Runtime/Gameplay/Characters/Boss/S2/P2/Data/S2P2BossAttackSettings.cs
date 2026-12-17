/// <summary>P2の本体攻撃をAttackIdentifierへ変換します。
/// AnimatorはState側で管理し、Trigger名を必須としません。</summary>
public sealed class S2P2BossAttackSettings : BossAttackSettings<S2P2BossAttackType>
{
    /// <summary>Triggerによる再生を必須としない設定です。</summary>
    public override bool RequiresAnimationTrigger => false;
}
