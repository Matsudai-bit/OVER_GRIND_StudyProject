using UnityEngine;

/// <summary>独立して広がる地上衝撃波の設定。ボス・ワイヤーに依存しません。</summary>
[CreateAssetMenu(fileName = "GroundShockwaveParameters", menuName = "Game/Combat/Ground Shockwave Parameters")]
public sealed class GroundShockwaveParameterAsset : ScriptableObject
{
    [Header("リング形状（m）")]
    [SerializeField, Min(0.01f)] private float m_startRadius = 1f;
    [SerializeField, Min(0.01f)] private float m_maxRadius = 20f;
    [SerializeField, Min(0.01f)] private float m_width = 0.8f;
    [SerializeField, Min(0.01f)] private float m_height = 1f;
    [SerializeField, Range(8, 128)] private int m_segmentCount = 32;
    [Header("拡大・余韻")]
    [SerializeField, Min(0.01f)] private float m_speed = 10f;
    [SerializeField, Min(0f)] private float m_effectTailSeconds = 1f;
    [Header("攻撃設定")]
    [SerializeField, Min(0)] private int m_damage = 0;
    [SerializeField] private AttackIdentifier m_attackIdentifier;
    [SerializeField] private LayerMask m_targetLayers;
    [SerializeField, Range(0, 31)] private int m_hitboxLayer;

    public float StartRadius => m_startRadius;
    public float MaxRadius => m_maxRadius;
    public float Width => m_width;
    public float Height => m_height;
    public int SegmentCount => m_segmentCount;
    public float Speed => m_speed;
    public float EffectTailSeconds => m_effectTailSeconds;
    public int Damage => m_damage;
    public AttackIdentifier AttackIdentifier => m_attackIdentifier;
    public LayerMask TargetLayers => m_targetLayers;
    public int HitboxLayer => m_hitboxLayer;

    /// <summary>無効な設定の波を発生させないための検証です。</summary>
    public bool TryValidate(out string error)
    {
        error = "半径・幅・高さ・速度・余韻を確認してください。開始半径は幅より大きくします。";
        if (!IsFinite(m_startRadius) || !IsFinite(m_maxRadius) ||
            !IsFinite(m_width) || !IsFinite(m_height) || !IsFinite(m_speed) ||
            !IsFinite(m_effectTailSeconds) || m_width <= 0f || m_startRadius <= m_width ||
            m_maxRadius <= m_startRadius || m_height <= 0f || m_speed <= 0f || m_effectTailSeconds < 0f ||
            m_segmentCount < 8 || m_segmentCount > 128) return false;
        error = "AttackIdentifier・対象Layer・Hitbox Layer・ダメージを設定してください。";
        if (m_attackIdentifier == null || m_targetLayers.value == 0 || m_hitboxLayer < 0 ||
            m_hitboxLayer > 31 || m_damage <= 0) return false;
        error = string.Empty;
        return true;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
