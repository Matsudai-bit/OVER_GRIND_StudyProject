using UnityEngine;

/// <summary>P2の行動選択確率と再使用時間を管理します。</summary>
[CreateAssetMenu(fileName = "S2P2BossDecisionParameters", menuName = "Game/Boss/S2/P2/Decision Parameters")]
public sealed class S2P2BossDecisionParameterAsset : ScriptableObject
{
    [Header("地上の行動選択")]
    // 初回踏みつけ確率
    [SerializeField, Range(0f, 1f)] private float m_stompProbability = 0.4f;
    // 壁行動後の踏みつけ確率
    [SerializeField, Range(0f, 1f)] private float m_stompAfterWallProbability = 0.8f;

    [Header("壁の行動選択")]
    // 子蜘蛛射出の優先選択確率
    [SerializeField, Range(0f, 1f)] private float m_spiderProbability = 0.4f;
    // 子蜘蛛を選択しなかった場合の電撃波選択確率
    [SerializeField, Range(0f, 1f)] private float m_wireShockwaveProbability = 0.65f;

    [Header("クールタイム（秒・調整値）")]
    // 各行動のクールタイム。未確定の数値は0を初期値にする
    [SerializeField, Min(0f)] private float m_stompCoolTime;
    // 壁張り付き行動のクールタイム。
    [SerializeField, Min(0f)] private float m_wallAttachCoolTime;
    // 子蜘蛛射出のクールタイム。
    [SerializeField, Min(0f)] private float m_spiderCoolTime;
    // ワイヤー電撃波のクールタイム。
    [SerializeField, Min(0f)] private float m_wireShockwaveCoolTime;
    // チャージ行動のクールタイム。
    [SerializeField, Min(0f)] private float m_chargeCoolTime;

    /// <summary>初回踏みつけ選択確率。</summary>
    public float StompProbability => Mathf.Clamp01(m_stompProbability);
    /// <summary>壁行動後の踏みつけ選択確率。</summary>
    public float StompAfterWallProbability => Mathf.Clamp01(m_stompAfterWallProbability);
    /// <summary>子蜘蛛射出の選択確率。</summary>
    public float SpiderProbability => Mathf.Clamp01(m_spiderProbability);
    /// <summary>後続の電撃波選択確率。</summary>
    public float WireShockwaveProbability => Mathf.Clamp01(m_wireShockwaveProbability);
    /// <summary>踏みつけクールタイム。</summary>
    public float StompCoolTime => Mathf.Max(0f, m_stompCoolTime);
    /// <summary>壁張り付きクールタイム。</summary>
    public float WallAttachCoolTime => Mathf.Max(0f, m_wallAttachCoolTime);
    /// <summary>子蜘蛛射出クールタイム。</summary>
    public float SpiderCoolTime => Mathf.Max(0f, m_spiderCoolTime);
    /// <summary>電撃波クールタイム。</summary>
    public float WireShockwaveCoolTime => Mathf.Max(0f, m_wireShockwaveCoolTime);
    /// <summary>突進クールタイム。</summary>
    public float ChargeCoolTime => Mathf.Max(0f, m_chargeCoolTime);
}
