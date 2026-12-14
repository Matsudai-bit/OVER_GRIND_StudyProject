namespace CameraShakeSystem
{
    /// <summary>
    /// Timeline 評価中のカメラ振動サンプルを保持します。
    /// </summary>
    public static class CameraShakeTimelineDriver
    {
        /// <summary>現在サンプルを書き込んでいる所有者。</summary>
        private static object s_activeOwner;

        /// <summary>
        /// 現在の Timeline 振動サンプルを取得します。
        /// </summary>
        public static CameraShakeSample CurrentSample { get; private set; } = CameraShakeSample.Zero;

        /// <summary>
        /// 現在の振動サンプルを設定します。
        /// </summary>
        /// <param name="owner">サンプルを設定する所有者。</param>
        /// <param name="sample">設定する振動サンプル。</param>
        public static void SetSample(object owner, CameraShakeSample sample)
        {
            s_activeOwner = owner;
            CurrentSample = sample;
        }

        /// <summary>
        /// 保持している振動サンプルをゼロにリセットします。
        /// </summary>
        /// <param name="owner">リセットを要求する所有者</param>
        public static void Reset(object owner = null)
        {
            if (owner != null && s_activeOwner != null && !ReferenceEquals(s_activeOwner, owner))
            {
                return;
            }

            s_activeOwner = null;
            CurrentSample = CameraShakeSample.Zero;
        }
    }
}