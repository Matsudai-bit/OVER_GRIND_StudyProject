using UnityEngine;

/// <summary>独立して広がる地上衝撃波の設定。ボス・ワイヤーに依存しません。</summary>
[CreateAssetMenu(fileName = "GroundShockwaveParameters", menuName = "Game/Combat/Ground Shockwave Parameters")]
public sealed class GroundShockwaveParameterAsset : ScriptableObject
{
    // リング外周の開始半径。
    [Header("リング形状（m）")]
    [SerializeField, Min(0.01f)] private float m_startRadius = 1f;
    // リング外周の最大半径。
    [SerializeField, Min(0.01f)] private float m_maxRadius = 20f;
    // リング判定の幅。
    [SerializeField, Min(0.01f)] private float m_width = 0.8f;
    // リング判定の高さ。
    [SerializeField, Min(0.01f)] private float m_height = 1f;
    // 凸判定によるリングの分割数。
    [SerializeField, Range(8, 128)] private int m_segmentCount = 32;
    // 半径拡大速度（Unity単位/秒）。
    [Header("拡大・余韻")]
    [SerializeField, Min(0.01f)] private float m_speed = 10f;
    // 判定解除後にVFXを残す秒数。
    [SerializeField, Min(0f)] private float m_effectTailSeconds = 1f;
    // 波で適用する攻撃ダメージ。
    [Header("攻撃設定")]
    [SerializeField, Min(0)] private int m_damage = 0;
    // 波の攻撃識別子。
    [SerializeField] private AttackIdentifier m_attackIdentifier;
    // 攻撃対象のレイヤーマスク。
    [SerializeField] private LayerMask m_targetLayers;
    // 分割判定に設定するレイヤー番号。
    [SerializeField, Range(0, 31)] private int m_hitboxLayer;

    /// <summary>拡大開始時の外周半径。</summary>
    public float StartRadius => m_startRadius;
    /// <summary>拡大終了時の外周半径。</summary>
    public float MaxRadius => m_maxRadius;
    /// <summary>リングの幅。</summary>
    public float Width => m_width;
    /// <summary>リング判定の高さ。</summary>
    public float Height => m_height;
    /// <summary>リングを構成する凸判定の分割数。</summary>
    public int SegmentCount => m_segmentCount;
    /// <summary>波の半径拡大速度（Unity単位/秒）。</summary>
    public float Speed => m_speed;
    /// <summary>判定終了後にエフェクトを残す秒数。</summary>
    public float EffectTailSeconds => m_effectTailSeconds;
    /// <summary>波の攻撃ダメージ値。</summary>
    public int Damage => m_damage;
    /// <summary>波の攻撃識別子。</summary>
    public AttackIdentifier AttackIdentifier => m_attackIdentifier;
    /// <summary>波が攻撃対象とするレイヤーマスク。</summary>
    public LayerMask TargetLayers => m_targetLayers;
    /// <summary>波の攻撃判定オブジェクトに設定するレイヤー番号。</summary>
    public int HitboxLayer => m_hitboxLayer;

    /// <summary>無効な設定の波を発生させないための検証です。</summary>
    /// <param name="error">設定不備の詳細を返す出力先。</param>
    /// <returns>true：形状、拡大および攻撃設定が有効です。false：不正値または設定不足があります。</returns>
    public bool TryValidate(out string error)
    {
        error = "半径・幅・高さ・速度・余韻を確認してください。開始半径は幅より大きくします。";

        // 必要な参照と処理条件を確認します。
        if (!IsFinite(m_startRadius) || !IsFinite(m_maxRadius) ||
            !IsFinite(m_width) || !IsFinite(m_height) || !IsFinite(m_speed) ||
            !IsFinite(m_effectTailSeconds) || m_width <= 0f || m_startRadius <= m_width ||
            m_maxRadius <= m_startRadius || m_height <= 0f || m_speed <= 0f || m_effectTailSeconds < 0f ||
            m_segmentCount < 8 || m_segmentCount > 128) return false;
        error = "AttackIdentifier・対象Layer・Hitbox Layer・ダメージを設定してください。";
        if (m_attackIdentifier == null || m_targetLayers.value == 0 || m_hitboxLayer < 0 ||
            m_hitboxLayer > 31 || m_damage <= 0) return false;
        error = string.Empty;

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>数値がNaN・無限大でないことを確認します。</summary>
    /// <param name="value">検証・設定対象の値。</param>
    /// <returns>true：有限値です。false：NaNまたは無限大です。</returns>
    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
