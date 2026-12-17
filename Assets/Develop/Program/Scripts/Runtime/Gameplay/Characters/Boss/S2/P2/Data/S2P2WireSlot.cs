using System;
using UnityEngine;

/// <summary>一つの細ワイヤー経路の始点と着弾点を保持します。</summary>
[Serializable]
public sealed class S2P2WireSlot
{
    // ワイヤーID
    [SerializeField] private S2P2WireSlotId m_id;
    // モデル側の射出位置
    [SerializeField] private Transform m_launchOrigin;
    // ステージ側の接続位置
    [SerializeField] private Transform m_groundAnchor;

    /// <summary>ワイヤーID。</summary>
    public S2P2WireSlotId Id => m_id;
    /// <summary>射出口。</summary>
    public Transform LaunchOrigin => m_launchOrigin;
    /// <summary>接地アンカー。</summary>
    public Transform GroundAnchor => m_groundAnchor;
}
