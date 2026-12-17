using System;
using UnityEngine;

/// <summary>弱点ケーブルと脚の演出接続先を関連付けます。</summary>
[Serializable]
public sealed class S2P2WeakCableSlot
{
    // 脚ID
    [SerializeField] private S2P2WeakCableId m_id;
    // 既存の破壊可能部位
    [SerializeField] private BossBreakablePart m_part;
    // 破壊演出・継続演出の基準
    [SerializeField] private Transform m_effectAnchor;

    /// <summary>弱点ケーブルID。</summary>
    public S2P2WeakCableId Id => m_id;
    /// <summary>破壊可能部位。</summary>
    public BossBreakablePart Part => m_part;
    /// <summary>エフェクト発生位置。</summary>
    public Transform EffectAnchor => m_effectAnchor;
}
