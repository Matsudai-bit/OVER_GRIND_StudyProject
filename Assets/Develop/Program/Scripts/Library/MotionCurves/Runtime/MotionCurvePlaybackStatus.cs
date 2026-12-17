namespace MotionCurves
{
    /// <summary>時間入力と姿勢出力の進行状態です。</summary>
    public enum MotionCurvePlaybackStatus
    {
        NOT_STARTED,
        WAITING,
        RUNNING,
        END_SAMPLED,
        STATE_LOST,
        CANCELLED
    }
}
