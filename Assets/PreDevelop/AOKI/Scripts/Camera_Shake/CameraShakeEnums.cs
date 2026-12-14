namespace CameraShakeSystem
{
    /// <summary>
    /// カメラ振動の空間計算モードです。
    /// </summary>
    public enum CameraShakeSpace
    {
        TWO_DIMENSIONAL,
        AT_POSITION,
        FOLLOW_TARGET
    }

    /// <summary>
    /// 複数のカメラ振動が同時に再生された際の合成方式です。
    /// </summary>
    public enum CameraShakeBlendMode
    {
        ADDITIVE,
        PRIORITY,
        STRONGEST
    }
}