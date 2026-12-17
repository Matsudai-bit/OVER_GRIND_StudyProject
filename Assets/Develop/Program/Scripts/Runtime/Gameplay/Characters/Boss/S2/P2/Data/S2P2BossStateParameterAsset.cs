using UnityEngine;

/// <summary>P2の状態動作に関する共通パラメータです。</summary>
[CreateAssetMenu(fileName = "S2P2BossStateParameters", menuName = "Game/Boss/S2/P2/State Parameters")]
public sealed class S2P2BossStateParameterAsset : ScriptableObject
{
    [Header("待機")]
    // 地上での再評価待機時間
    [SerializeField, Min(0f)] private float m_idleDuration = 0.5f;

    [Header("方向転換")]
    // 正面方向の許容誤差（片側）
    [SerializeField, Range(0f, 180f)] private float m_turnTolerance = 45f;
    // 一ループあたりの基本回転量
    [SerializeField, Min(0.01f)] private float m_turnAnglePerLoop = 40f;

    [Header("ダウン")]
    // 落下アニメーション終了後のダウン時間
    [SerializeField, Min(0f)] private float m_downDuration = 5f;

    [Header("安全装置")]
    // のけ反りアニメーション設定異常時の安全用上限。通常の再生時間指定ではない
    [SerializeField, Min(0.1f)] private float m_recoilWatchdogSeconds = 10f;

    /// <summary>待機時間。</summary>
    public float IdleDuration => Mathf.Max(0f, m_idleDuration);
    /// <summary>方向転換の許容角（片側）。</summary>
    public float TurnTolerance => Mathf.Clamp(m_turnTolerance, 0f, 180f);
    /// <summary>1ループあたりの回転角。</summary>
    public float TurnAnglePerLoop => Mathf.Max(0.01f, m_turnAnglePerLoop);
    /// <summary>落下後のダウン時間。</summary>
    public float DownDuration => Mathf.Max(0f, m_downDuration);
    /// <summary>のけ反りの安全用タイムアウト。</summary>
    public float RecoilWatchdogSeconds => Mathf.Max(0.1f, m_recoilWatchdogSeconds);
}
