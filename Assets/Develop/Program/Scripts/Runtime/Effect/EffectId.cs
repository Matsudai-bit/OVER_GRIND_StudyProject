/// <summary>
/// エフェクトを識別します。
/// 一度割り当てた数値は変更・再利用しないでください。
/// </summary>
public enum EffectId
{
    NONE = 0,

    // ==============================
    // 共通エフェクト（1～49）
    // ==============================

    COMMON_EXPLOSION = 1,
    COMMON_HIT = 2,


    // ==============================
    // プレイヤー（50～99）
    // ==============================

    PLAYER_MOVE_WALK_I = 50,
    PLAYER_ATTACK_NORMAL_I = 51,
    PLAYER_ATTACK_NORMAL_L = 52,
    PLAYER_ATTACK_NORMAL_O = 53,
    PLAYER_ATTACK_VBOOST_NORMAL_I = 63,
    PLAYER_ATTACK_VBOOST_NORMAL_L = 64,
    PLAYER_ATTACK_VBOOST_NORMAL_O = 65,
    PLAYER_MOVE_WALK_L = 54,   // 右足歩行
    PLAYER_BOOST_LOOP = 55,
    PLAYER_SP_VCharge_L_V0 = 56,
    PLAYER_SP_VCharge_L_V1 = 57,
    PLAYER_SP_VCharge_L_V2 = 58,
    PLAYER_SP_VCharge_L_V3 = 59,
    PLAYER_MOVE_VBOOST_I = 60,
    PLAYER_MOVE_VBOOST_L = 61,
    PLAYER_MOVE_VBOOST_O = 62,
    PLAYER_MOVE_RAILGRIND_L = 66,
    PLAYER_MOVE_RAILLANDING_O = 67, // レールへの着地


    // ==============================
    // ボス（100以上）
    // ==============================

    BOSS_UPLIFT = 105, // 隆起エフェクト
    BOSS_BREAK_WEAKPOINT = 111,

    S1_BOSS_MISSILE_EXPLOSION = 102,
    S1_BOSS_MISSILE_LAUNCH = 103,
    S1P1_BOSS_ATTACK = 100,
    S1P1_BOSS_CHARGE = 101,
    S1P2_BOSS_SMOKE = 104,
    S1P3_BOSS_STAN_SMOKE = 106,
    S1P3_BOSS_OIL_LAUNCH = 107,
    S1P3_BOSS_OIL_LOOP = 108,
    S1P3_BOSS_MOVE_LOOP = 109,
    S1P3_BOSS_MOVE_SMOKE = 110,
    S2P2_BOSS_STOMP_WAVE = 112,
}