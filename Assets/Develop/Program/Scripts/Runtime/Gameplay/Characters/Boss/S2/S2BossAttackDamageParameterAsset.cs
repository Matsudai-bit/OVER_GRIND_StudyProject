using UnityEngine;

/// <summary>ボス2の攻撃・Hitbox別ダメージパラメータです。</summary>
[CreateAssetMenu(fileName = "S2BossAttackDamageParameter",
    menuName = "Game/Parameters/Boss/S2 Boss Attack Damage Parameter")]
public sealed class S2BossAttackDamageParameterAsset : AttackDamageParameterAsset<S2BossHitboxId>
{
}
