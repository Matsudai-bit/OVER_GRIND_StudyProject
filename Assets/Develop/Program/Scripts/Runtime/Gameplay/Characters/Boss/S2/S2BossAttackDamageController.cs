/// <summary>ボス2のフェーズ共通の攻撃ダメージ管理です。</summary>
public sealed class S2BossAttackDamageController : AttackDamageController<S2BossHitboxId>
{
    /// <summary>ボス2では未設定の本体攻撃が既定ダメージで有効化されないようにします。</summary>
    public override bool RequiresValidDamageSettings => true;
}
