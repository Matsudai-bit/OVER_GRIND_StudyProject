using System;
using UnityEngine;

/// <summary>一つの壁地点に関連した到着姿勢と接続点を保持します。</summary>
[Serializable]
public sealed class S2P2WallSlot
{
    // 壁地点ID
    [SerializeField] private S2P2WallSlotId m_id;
    // 壁面でのボスRootの到着姿勢
    [SerializeField] private Transform m_attachPose;
    // 太ワイヤー接続点
    [SerializeField] private Transform m_wireAnchor;
    // ダウン時の着地姿勢
    [SerializeField] private Transform m_downLandingPose;
    // 突進時の代替着地姿勢
    [SerializeField] private Transform m_chargeFallbackPose;

    /// <summary>壁地点ID。</summary>
    public S2P2WallSlotId Id => m_id;
    /// <summary>ボスRootの壁到着姿勢。</summary>
    public Transform AttachPose => m_attachPose;
    /// <summary>太ワイヤー接続点。</summary>
    public Transform WireAnchor => m_wireAnchor;
    /// <summary>ダウン時の着地姿勢。</summary>
    public Transform DownLandingPose => m_downLandingPose;
    /// <summary>突進時の代替着地姿勢。</summary>
    public Transform ChargeFallbackPose => m_chargeFallbackPose;
}
