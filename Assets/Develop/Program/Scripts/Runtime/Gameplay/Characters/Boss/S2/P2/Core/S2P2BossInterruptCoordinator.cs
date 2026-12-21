using UnityEngine;

/// <summary>
/// Stage2 P2の状態変更要求を一箇所に集約し、優先度によって解決します。
/// BossController.Updateより前に予約し、LateUpdateで実際のStateを確認します。
/// </summary>
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class S2P2BossInterruptCoordinator : MonoBehaviour
{
    [Header("接続先")]
    // 既存ボス制御
    [SerializeField] private BossController m_owner;
    // 4本の弱点破壊条件
    [SerializeField] private S2P2BossWeakCableObjective m_objective;
    // 任意：既存のゲームプレイ停止中に新規Stateを始めないための接続先
    [SerializeField] private BossGameplayControl m_gameplayControl;

    // 同一フレーム内で競合する要求のうち最優先の候補
    private S2P2BossStateTicket m_pending;
    // 実際にStateMachineへ変更を予約した要求
    private S2P2BossStateTicket m_active;
    // 4本目を破壊した後は通常・Down・Recoil要求を遮断する
    private bool m_finalRequested;
    // Down中の4本目破壊による直接完了要求
    private bool m_completeInDown;
    // フェーズ完了の多重通知を防ぐ
    private bool m_completionSent;
    // 外部のゲームプレイ停止により最終リアクションが中断された場合の再試行ID
    private S2P2WeakCableId m_lastCableId;

    /// <summary>最後の弱点切断後、通常行動を停止しているか。</summary>
    public bool IsCompletionPending => m_finalRequested;
    /// <summary>現在参加可能なP2状態か。</summary>
    public bool IsAvailable => isActiveAndEnabled && m_owner != null &&
        m_owner.isActiveAndEnabled && !m_owner.IsStateExecutionSuspended && (m_gameplayControl == null || m_gameplayControl.IsControlEnabled) &&
        m_objective != null && m_objective.IsMonitoring &&
        m_owner.PhaseController != null && m_owner.PhaseController.CurrentPhase == BossPhaseID.PHASE_2 &&
        !m_owner.PhaseController.IsTransitioning && m_owner.StateMachine != null;

    /// <summary>ボス本体と弱点Objectiveへの参照を解決します。</summary>
    private void Awake()
    {
        // 必要な参照と処理条件を確認します。
        if (m_owner == null) m_owner = GetComponentInParent<BossController>();
        if (m_objective == null) m_objective = GetComponent<S2P2BossWeakCableObjective>();
    }

    /// <summary>通常行動の要求を受け付けます。特殊状態が優先されます。</summary>
    /// <typeparam name="TState">要求するState型。</typeparam>
    /// <param name="ticket">追跡用チケット。</param>
    /// <param name="args">Stateコンストラクタへの引数。</param>
    /// <returns>true：予約受付。false：受付不可。</returns>
    public bool TryRequestNormal<TState>(out S2P2BossStateTicket ticket, params object[] args)
        where TState : StateBase<BossController>
    {
        ticket = null;

        // 必要な参照と処理条件を確認します。
        if (!IsAvailable || m_finalRequested || m_pending != null ||
            (m_active != null && !m_active.IsFinished))
            return false;
        return TryQueue<TState>(S2P2BossRequestPriority.NORMAL, false, out ticket, args);
    }

    /// <summary>細ワイヤー全切断時のダウンを要求します。</summary>
    /// <typeparam name="TState">Downと立ち上がりを統合し、姿勢維持契約を実装したState。</typeparam>
    /// <param name="ticket">追跡用チケット。</param>
    /// <param name="args">Stateコンストラクタへの引数。</param>
    /// <returns>true：予約受付。false：受付不可。</returns>
    public bool TryRequestDown<TState>(out S2P2BossStateTicket ticket, params object[] args)
        where TState : StateBase<BossController>, IS2P2BossPhaseCompletionHold
    {
        ticket = null;
        if (!IsAvailable || m_finalRequested || IsDownExecuting())
            return false;
        return TryQueue<TState>(S2P2BossRequestPriority.DOWN, false, out ticket, args);
    }

    /// <summary>ユニークな弱点ケーブルの破壊通知を受け取ります。</summary>
    /// <param name="id">破壊された脚。</param>
    /// <param name="isLastCable">4本目かどうか。</param>
    internal void NotifyCableBroken(S2P2WeakCableId id, bool isLastCable)
    {
        // ダメージ通知はゲームプレイ停止中でも失わず、再開後に処理します。
        if (!isActiveAndEnabled || m_owner == null || m_finalRequested)
            return;

        if (isLastCable)
        {
            m_finalRequested = true;
            m_lastCableId = id;
            if (IsDownExecuting())
            {
                m_pending?.Cancel();
                m_pending = null;
                m_completeInDown = true;
                return;
            }

            // 4本目がDown開始前に切れた場合には最後ののけ反りを優先します。
            TryQueue<S2P2BossRecoilState>(
                S2P2BossRequestPriority.PHASE_COMPLETION, true, out _, id);
            return;
        }

        // Down中は弱点の破壊数だけを更新。追加のけ反りは行いません。
        if (IsDownExecuting())
            return;
        TryQueue<S2P2BossRecoilState>(S2P2BossRequestPriority.RECOIL, true, out _, id);
    }

    /// <summary>外部の強制Idleに備え、通常の状態予約を破棄します。</summary>
    /// <returns>true：Idleへ移行可能。false：P2完了処理を優先。</returns>
    public bool TryCancelForForcedIdle()
    {
        if (m_finalRequested || m_completionSent) return false;
        m_pending?.Cancel();
        m_active?.Cancel();
        m_pending = null;
        m_active = null;

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>Graphが停止した際、未実行の通常要求だけを取り消します。</summary>
    /// <param name="ticket">取り消す要求。</param>
    public void CancelQueuedNormal(S2P2BossStateTicket ticket)
    {
        if (ticket != null && ReferenceEquals(ticket, m_pending) &&
            ticket.Priority == S2P2BossRequestPriority.NORMAL)
        {
            ticket.Cancel();
            m_pending = null;
        }
    }

    /// <summary>優先度と同優先度の置換可否に従って要求をキューへ登録します。</summary>
    /// <param name="priority">State変更要求の優先度。</param>
    /// <param name="replaceEqual">同じ優先度の要求を置き換えることを許可するか。</param>
    /// <param name="ticket">受付に成功したState変更要求の追跡チケット。</param>
    /// <param name="args">State生成時に渡すコンストラクタ引数。</param>
    /// <returns>true：状態変更要求を予約しました。false：条件により受け付けませんでした。</returns>
    private bool TryQueue<TState>(S2P2BossRequestPriority priority, bool replaceEqual,
        out S2P2BossStateTicket ticket, params object[] args)
        where TState : StateBase<BossController>
    {
        ticket = null;

        // 必要な参照と処理条件を確認します。
        if (m_pending != null &&
            !S2P2BossRequestPolicy.CanReplace(m_pending.Priority, priority, replaceEqual))
            return false;

        m_pending?.Cancel();

        // 呼び出し側による引数配列の書き換えから予約を保護します。
        object[] requestArgs = args == null ? System.Array.Empty<object>() : (object[])args.Clone();
        ticket = new S2P2BossStateTicket(typeof(TState), priority,
            () => m_owner.StateMachine.ChangeState<TState>(requestArgs));
        m_pending = ticket;

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>現在のStateが実行中のDown（立ち上がり含む）であるか判定します。</summary>
    /// <returns>true：ダウンStateを実行中です。false：実行していません。</returns>
    private bool IsDownExecuting()
    {
        return m_owner != null && m_owner.StateMachine != null && m_active != null &&
            m_active.Priority == S2P2BossRequestPriority.DOWN &&
            m_active.IsExecuting(m_owner.StateMachine.GetNowState(), m_owner.GetStateExecutionStatus());
    }

    /// <summary>BossControllerのStateMachine更新前に、最優先の要求を一件だけ渡します。</summary>
    private void Update()
    {
        if (!IsAvailable || m_completionSent) return;

        if (m_completeInDown)
        {
            // Downの姿勢保持はState自身へ委譲し、ForceIdleを呼ばない。
            var state = m_owner.StateMachine.GetNowState();
            if (state is IS2P2BossPhaseCompletionHold hold)
            {
                hold.HoldForPhaseCompletion();
                m_active?.Cancel();
                m_owner.SetStateExecutionStatus(StateExecutionStatus.SUCCEEDED);
                m_completeInDown = false;
                SendCompletion();
                return;
            }

            // 外部の直接State変更等は未対応。ダウン姿勢を保証できない状態で完了しない。
            Debug.LogError("[S2P2] Down姿勢維持対象が失われました。直接State変更を確認してください。", this);
            m_completeInDown = false;
            return;
        }

        // 必要な参照と処理条件を確認します。
        if (m_pending == null) return;
        m_active?.Cancel();
        m_active = m_pending;
        m_pending = null;
        m_active.Dispatch(m_owner.StateMachine.GetNowState());
    }

    /// <summary>StateMachineの更新後、実行世代と結果を追跡します。</summary>
    private void LateUpdate()
    {
        // 必要な参照と処理条件を確認します。
        if (!IsAvailable || m_completionSent || m_active == null) return;

        var previousStatus = m_active.Status;
        m_active.Observe(m_owner.StateMachine.GetNowState(), m_owner.GetStateExecutionStatus());
        if (previousStatus == S2P2BossRequestStatus.DISPATCHED &&
            m_active.Status == S2P2BossRequestStatus.FAILED)
        {
            Debug.LogWarning("[S2P2] State開始または変更予約に失敗しました。Animator/直接変更要求を確認してください。", this);
        }

        if (m_active.Priority == S2P2BossRequestPriority.PHASE_COMPLETION &&
            m_active.Status == S2P2BossRequestStatus.CANCELLED && m_pending == null)
        {
            // ForceIdle等で専用Stateを失った場合は、再開後に最後のリアクションを再要求。
            TryQueue<S2P2BossRecoilState>(S2P2BossRequestPriority.PHASE_COMPLETION, true, out _, m_lastCableId);
            return;
        }

        if (m_active.Priority == S2P2BossRequestPriority.PHASE_COMPLETION &&
            m_active.IsFinished && m_active.Status != S2P2BossRequestStatus.CANCELLED)
        {
            // 素材欠損時にも戦闘を永久停止させない。正常時は必ず最終のけ反り完了後。
            if (m_active.Status == S2P2BossRequestStatus.FAILED)
                Debug.LogError("[S2P2] 最終のけ反りが失敗したため、P2完了の安全経路へ移行します。", this);
            SendCompletion();
        }
    }

    /// <summary>フェーズObjectiveへ一度だけ完了を通知します。</summary>
    private void SendCompletion()
    {
        // 必要な参照と処理条件を確認します。
        if (m_completionSent || m_objective == null) return;
        m_completionSent = true;
        m_objective.CompleteFromCoordinator();
    }

    /// <summary>フェーズルート無効化時にP2からの新しい予約を停止します。</summary>
    private void OnDisable()
    {
        m_pending?.Cancel();
        m_active?.Cancel();
        m_pending = null;
        m_active = null;

        // ケーブルの破壊進捗はリセットしない。戦闘の再開始はシーンを再生成する。
    }
}
