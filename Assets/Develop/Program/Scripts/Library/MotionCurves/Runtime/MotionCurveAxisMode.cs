namespace MotionCurves
{
    /// <summary>軸カーブの意味を表します。</summary>
    public enum MotionCurveAxisMode
    {
        // 始端から終端への進行度
        PROGRESS,
        // 始端・終端が同じでも途中の変位を保持
        EXCURSION
    }
}
