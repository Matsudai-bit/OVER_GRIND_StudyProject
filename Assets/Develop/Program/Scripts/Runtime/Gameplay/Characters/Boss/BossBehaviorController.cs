using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Behavior;

/// <summary>
/// フェーズごとのBehavior Graph実行オブジェクトを管理します。
/// </summary>
[DisallowMultipleComponent]
public sealed class BossBehaviorController : MonoBehaviour
{
    /// <summary>
    /// フェーズごとのBehavior Graph参照です。
    /// </summary>
    [Serializable]
    private sealed class PhaseBehaviorEntry
    {
        // 対象フェーズ
        [SerializeField]
        private BossPhaseID m_phaseID;

        // Behavior Graphを実行するGameObject
        [SerializeField]
        private GameObject m_behaviorObject;

        /// <summary>
        /// 対象フェーズを取得します。
        /// </summary>
        public BossPhaseID PhaseID => m_phaseID;

        /// <summary>
        /// Behavior Graph実行オブジェクトを取得します。
        /// </summary>
        public GameObject BehaviorObject => m_behaviorObject;
    }

    // フェーズごとのBehavior Graph実行オブジェクト
    [SerializeField, Header("フェーズ別Behavior")]
    private List<PhaseBehaviorEntry> m_phaseBehaviors = new();

    // 現在使用しているBehavior Graph実行オブジェクト
    private GameObject m_currentBehaviorObject;

    // 一時的に停止したAgentと対象フェーズ
    private readonly Dictionary<BossPhaseID, List<BehaviorGraphAgent>> m_stoppedAgents = new();

    /// <summary>
    /// 使用するフェーズのBehavior Graphへ切り替えます。
    /// </summary>
    /// <param name="phaseID">使用するフェーズ。</param>
    public void SetPhase(BossPhaseID phaseID)
    {
        m_currentBehaviorObject = null;

        foreach (PhaseBehaviorEntry entry in m_phaseBehaviors)
        {
            if (entry == null || entry.BehaviorObject == null)
            {
                continue;
            }

            bool isTargetPhase = entry.PhaseID == phaseID;
            entry.BehaviorObject.SetActive(isTargetPhase);

            if (isTargetPhase)
            {
                m_currentBehaviorObject = entry.BehaviorObject;
            }
        }

        // 必要な参照と処理条件を確認します。
        if (m_stoppedAgents.TryGetValue(phaseID, out var stopped))
        {
            foreach (var agent in stopped)
                if (agent != null) agent.enabled = true;
            m_stoppedAgents.Remove(phaseID);
        }
    }

    /// <summary>指定フェーズのGraphだけを実際に停止します。GameObjectは無効化しません。</summary>
    /// <param name="phaseID">停止対象フェーズ。</param>
    public void StopBehaviorExecution(BossPhaseID phaseID)
    {
        // すでに停止済みのフェーズを二重に停止しません。
        if (m_stoppedAgents.ContainsKey(phaseID)) return;

        // 対象フェーズの実行中Agentだけを停止し、復帰対象として記録します。
        var stopped = new List<BehaviorGraphAgent>();
        foreach (var entry in m_phaseBehaviors)
        {
            if (entry == null || entry.PhaseID != phaseID || entry.BehaviorObject == null) continue;
            foreach (var agent in entry.BehaviorObject.GetComponentsInChildren<BehaviorGraphAgent>(true))
            {
                if (agent == null || !agent.enabled) continue;
                agent.enabled = false;
                stopped.Add(agent);
            }
        }
        m_stoppedAgents.Add(phaseID, stopped);
    }

    /// <summary>
    /// 現在のBehavior Graphを停止します（従来互換）。
    /// </summary>
    public void StopBehavior()
    {
        // 必要な参照と処理条件を確認します。
        if (m_currentBehaviorObject == null)
        {
            return;
        }

        //m_currentBehaviorObject.SetActive(false);
        m_currentBehaviorObject = null;
    }
}
