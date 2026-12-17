/// <summary>ボス2本体のHitboxを識別します。値は既存Asset互換のため固定します。</summary>
public enum S2BossHitboxId
{
    FOOT_FL = 0, // 左前脚
    FOOT_FR = 1, // 右前脚
    FOOT_RL = 2, // 左後脚
    FOOT_RR = 3, // 右後脚
    FANG = 4,    // 挟角
    BODY = 5     // 本体の接触判定
}
