using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>4本の弱点ケーブルを監視し、重複のない破壊進捗を管理します。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossWeakCableObjective : BossPhaseObjective
{
    // 弱点部位の設定
    [SerializeField, Header("接続先")] private S2P2BossReferences m_references;
    // のけ反り・完了の調停
    [SerializeField] private S2P2BossInterruptCoordinator m_coordinator;

    // 破壊部位から脚IDへの対応
    private readonly Dictionary<BossBreakablePart, S2P2WeakCableId> m_parts = new();
    // 破壊済みIDの集合
    private readonly HashSet<S2P2WeakCableId> m_broken = new();
    // Start実行済みか
    private bool m_initialized;
    // イベント購読の状態
    private bool m_isMonitoring;

    /// <summary>破壊された脚と破壊本数を通知します。VFXや機能低下の購読先に使用します。</summary>
    public event Action<S2P2WeakCableId, int> CableBroken;

    /// <summary>破壊済みケーブル本数。</summary>
    public int BrokenCount => m_broken.Count;
    /// <summary>弱点の監視が有効か。</summary>
    public bool IsMonitoring => m_isMonitoring;

    /// <summary>指定した弱点が破壊済みか確認します。</summary>
    /// <param name="id">脚ID。</param>
    /// <returns>true：破壊済み。false：未破壊。</returns>
    public bool IsBroken(S2P2WeakCableId id) => m_broken.Contains(id);

    /// <summary>他コンポーネントのAwake完了後に監視を開始します。</summary>
    private void Start()
    {
        m_initialized = true;
        StartMonitoring();
    }

    /// <summary>初期化後に弱点破壊の監視を再開します。</summary>
    private void OnEnable()
    {
        if (m_initialized) StartMonitoring();
    }

    /// <summary>弱点破壊のイベント監視を停止します。</summary>
    private void OnDisable()
    {
        StopMonitoring();
    }

    /// <summary>参照を検証して4つのBrokenイベントを購読します。</summary>
    private void StartMonitoring()
    {
        if (m_isMonitoring) return;

        // 必要な参照と処理条件を確認します。
        if (m_references == null) m_references = GetComponent<S2P2BossReferences>();
        if (m_coordinator == null) m_coordinator = GetComponent<S2P2BossInterruptCoordinator>();

        if (m_references == null || m_coordinator == null || !m_references.ValidateWeakCables())
        {
            Debug.LogError("[S2P2] 弱点Objectiveの初期化失敗。4本分の一意な設定を確認してください。", this);
            return;
        }

        for (int index = 0; index < S2P2BossReferences.SLOT_COUNT; ++index)
        {
            var id = (S2P2WeakCableId)index;
            if (!m_references.TryGetWeakCableSlot(id, out var slot)) continue;
            m_parts.Add(slot.Part, id);
            slot.Part.Broken += HandleBroken;
        }
        m_isMonitoring = true;

        // 監視開始前に破壊済みの部位があっても進捗を漏らさない。
        foreach (var pair in m_parts)
            if (pair.Key != null && pair.Key.IsBroken) HandleBroken(pair.Key);
    }

    /// <summary>購読を解除します。破壊進捗は維持します。</summary>
    private void StopMonitoring()
    {
        foreach (var pair in m_parts)
            if (pair.Key != null) pair.Key.Broken -= HandleBroken;
        m_parts.Clear();
        m_isMonitoring = false;
    }

    /// <summary>一意の破壊のみを計上し、のけ反り・P2完了判断を調停器へ渡します。</summary>
    /// <param name="part">破壊された部位。</param>
    private void HandleBroken(BossBreakablePart part)
    {
        // 必要な参照と処理条件を確認します。
        if (!m_isMonitoring || IsCompleted || part == null ||
            !m_parts.TryGetValue(part, out var id) || !m_broken.Add(id))
            return;

        // 進捗と割り込みを先に確定させ、外部演出から結果を上書きされないようにする。
        m_coordinator.NotifyCableBroken(id, m_broken.Count == S2P2BossReferences.SLOT_COUNT);
        CableBroken?.Invoke(id, m_broken.Count);
    }

    /// <summary>最後のリアクションまたはダウン姿勢保持の完了後だけObjectiveを達成します。</summary>
    internal void CompleteFromCoordinator()
    {
        // 必要な参照と処理条件を確認します。
        if (m_broken.Count != S2P2BossReferences.SLOT_COUNT)
        {
            Debug.LogError("[S2P2] 全ケーブル破壊前の完了要求を拒否しました。", this);
            return;
        }
        CompleteObjective();
    }
}
