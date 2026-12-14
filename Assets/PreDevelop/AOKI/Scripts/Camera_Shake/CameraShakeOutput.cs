namespace CameraShakeSystem
{
    /// <summary>
    /// Cinemachine カメラへ渡す最終出力値を一元保持します。
    /// </summary>
    public sealed class CameraShakeOutput
    {
        /// <summary>
        /// 現在の最終出力サンプルを取得します。
        /// </summary>
        public CameraShakeSample CurrentSample { get; private set; } = CameraShakeSample.Zero;

        /// <summary>
        /// 最終出力サンプルを更新します。
        /// </summary>
        /// <param name="sample">適用する振動サンプル。</param>
        public void Apply(CameraShakeSample sample)
        {
            CurrentSample = sample;
        }

        /// <summary>
        /// 最終出力サンプルをゼロにリセットします。
        /// </summary>
        public void Reset()
        {
            CurrentSample = CameraShakeSample.Zero;
        }
    }
}