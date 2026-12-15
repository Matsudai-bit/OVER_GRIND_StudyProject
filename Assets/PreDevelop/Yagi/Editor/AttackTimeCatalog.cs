using System.Collections.Generic;
using UnityEngine;

/// <summary>攻撃時間一覧に表示するPrefabを保持します。ゲーム本体には影響しません。</summary>
public sealed class AttackTimeCatalog : ScriptableObject
{
    [SerializeField] private List<GameObject> m_players = new();
    [SerializeField] private List<GameObject> m_bosses = new();
    [SerializeField] private List<GameObject> m_interactObjects = new();

    /// <summary>登録されたPlayer Prefabを取得します。</summary>
    public IReadOnlyList<GameObject> Players => m_players;
    /// <summary>登録されたBoss Prefabを取得します。</summary>
    public IReadOnlyList<GameObject> Bosses => m_bosses;
    /// <summary>登録されたInteractObject Prefabを取得します。</summary>
    public IReadOnlyList<GameObject> InteractObjects => m_interactObjects;
}
