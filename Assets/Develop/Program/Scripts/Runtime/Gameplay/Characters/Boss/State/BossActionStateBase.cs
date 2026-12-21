using System;
using UnityEngine;

/// <summary>
/// ボスの行動Stateに共通する実行状態と正常終了時のクールタイムを管理します。
/// 既存のStateBaseおよびBossStateCoolTimeManagerを使用します。
/// </summary>
/// <typeparam name="TState">クールタイムを共有する具体的なState型。</typeparam>
public abstract class BossActionStateBase<TState> : StateBase<BossController>
    where TState : StateBase<BossController>
{
    // 正常終了時に再使用時間を登録する既存Manager
    private BossStateCoolTimeManager m_coolTimeManager;
    // 正常終了・失敗・OnExitで終了処理が重複しないためのフラグ
    private bool m_hasStopped;

    /// <summary>Stateを開始します。</summary>
    protected sealed override void OnStartState()
    {
        // 必要な参照と処理条件を確認します。
        if (Owner == null) return;

        m_hasStopped = false;
        m_coolTimeManager = Owner.GetComponent<BossStateCoolTimeManager>();
        Owner.SetStateExecutionStatus(StateExecutionStatus.RUNNING);

        try
        {
            if (!TryStartAction()) FailAction();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, Owner);
            FailAction();
        }
    }

    /// <summary>実行中のみ行動を更新します。</summary>
    /// <param name="deltaTime">前フレームからの秒数。</param>
    protected sealed override void OnUpdate(float deltaTime)
    {
        if (Owner != null && Owner.GetStateExecutionStatus() == StateExecutionStatus.RUNNING)
            UpdateAction(Mathf.Max(0f, deltaTime));
    }

    /// <summary>実行中のみ物理更新します。</summary>
    protected sealed override void OnFixedUpdate()
    {
        if (Owner != null && Owner.GetStateExecutionStatus() == StateExecutionStatus.RUNNING)
            UpdatePhysicsAction();
    }

    /// <summary>派生Stateが所有するリソースを解除し、割り込みを失敗として扱います。</summary>
    protected sealed override void OnExitState()
    {
        // 行動固有の終了処理を一度だけ実行します。
        try
        {
            TryStopActionOnce();
        }
        finally
        {
            // 途中終了した行動を成功扱いにせず、完了していない場合は失敗へ更新します。
            if (Owner != null && Owner.GetStateExecutionStatus() == StateExecutionStatus.RUNNING)
                Owner.SetStateExecutionStatus(StateExecutionStatus.FAILED);
            m_coolTimeManager = null;
        }
    }

    /// <summary>正常終了を通知します。クールタイム登録は成功通知より先に実行します。</summary>
    /// <param name="coolTime">クールタイム秒数。0は登録不要。</param>
    protected void CompleteAction(float coolTime = 0f)
    {
        // 必要な参照と処理条件を確認します。
        if (Owner == null || Owner.GetStateExecutionStatus() != StateExecutionStatus.RUNNING)
            return;
        if (coolTime > 0f && m_coolTimeManager == null)
        {
            Debug.LogError($"[{GetType().Name}] BossStateCoolTimeManager が未設定です。", Owner);
            FailAction();
            return;
        }

        // 所有する判定・イベント等を先に解除してから成功通知する。
        if (!TryStopActionOnce())
        {
            FailAction();
            return;
        }
        m_coolTimeManager?.StartCoolTime<TState>(Mathf.Max(0f, coolTime));
        Owner.SetStateExecutionStatus(StateExecutionStatus.SUCCEEDED);
    }

    /// <summary>クールタイムを登録せず失敗を通知します。</summary>
    protected void FailAction()
    {
        // 必要な参照と処理条件を確認します。
        if (Owner == null || Owner.GetStateExecutionStatus() != StateExecutionStatus.RUNNING) return;
        TryStopActionOnce();
        Owner.SetStateExecutionStatus(StateExecutionStatus.FAILED);
    }

    /// <summary>所有する処理の終了を一度だけ実行します。</summary>
    /// <returns>true：停止処理が完了済み、または今回正常に完了しました。false：停止中に例外が発生しました。</returns>
    private bool TryStopActionOnce()
    {
        // 同じ行動の終了処理の多重実行を防止します。
        if (m_hasStopped) return true;
        m_hasStopped = true;

        // 派生Stateの終了処理を実行し、例外時も呼び出し側へ失敗を返します。
        try
        {
            StopAction();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, Owner);
            return false;
        }
    }

    /// <summary>派生Stateの開始処理。</summary>
    /// <returns>true：開始成功。false：開始失敗。</returns>
    protected abstract bool TryStartAction();
    /// <summary>派生Stateの毎フレーム処理。</summary>
    /// <param name="deltaTime">経過秒数。</param>
    protected abstract void UpdateAction(float deltaTime);
    /// <summary>派生Stateの任意の物理更新。</summary>
    protected virtual void UpdatePhysicsAction() { }
    /// <summary>派生Stateが所有している処理のみを終了させます。</summary>
    protected virtual void StopAction() { }
}
