/// <summary>状態変更要求自身の実行状態。</summary>
public enum S2P2BossRequestStatus
{
    QUEUED,
    DISPATCHED,
    RUNNING,
    SUCCEEDED,
    FAILED,
    CANCELLED
}
