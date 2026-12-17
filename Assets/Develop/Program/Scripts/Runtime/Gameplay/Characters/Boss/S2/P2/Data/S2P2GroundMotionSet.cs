using System;
using UnityEngine;

/// <summary>開始・反復・終了の3区間の設定。</summary>
[Serializable]
public sealed class S2P2GroundMotionSet
{
    [SerializeField] private S2P2GroundMotionSegment m_start = new();
    [SerializeField] private S2P2GroundMotionSegment m_loop = new();
    [SerializeField] private S2P2GroundMotionSegment m_end = new();
    [SerializeField, Min(0.01f), Tooltip("全区間の再生速度倍率")]
    private float m_speedMultiplier = 1f;
    public S2P2GroundMotionSegment Start => m_start;
    public S2P2GroundMotionSegment Loop => m_loop;
    public S2P2GroundMotionSegment End => m_end;
    public float SpeedMultiplier => m_speedMultiplier;
}
