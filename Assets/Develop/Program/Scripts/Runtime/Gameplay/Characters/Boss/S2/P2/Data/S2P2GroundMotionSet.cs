using System;
using UnityEngine;

/// <summary>開始・反復・終了の3区間の設定。</summary>
[Serializable]
public sealed class S2P2GroundMotionSet
{
    // 開始モーション区間。
    [SerializeField] private S2P2GroundMotionSegment m_start = new();
    // 反復モーション区間。
    [SerializeField] private S2P2GroundMotionSegment m_loop = new();
    // 終了モーション区間。
    [SerializeField] private S2P2GroundMotionSegment m_end = new();
    // モーションセット全体の再生速度倍率。
    [SerializeField, Min(0.01f), Tooltip("全区間の再生速度倍率")]
    private float m_speedMultiplier = 1f;
    /// <summary>開始区間のモーション。</summary>
    public S2P2GroundMotionSegment Start => m_start;
    /// <summary>反復区間のモーション。</summary>
    public S2P2GroundMotionSegment Loop => m_loop;
    /// <summary>終了区間のモーション。</summary>
    public S2P2GroundMotionSegment End => m_end;
    /// <summary>モーションセット全体に適用する速度倍率。</summary>
    public float SpeedMultiplier => m_speedMultiplier;
}
