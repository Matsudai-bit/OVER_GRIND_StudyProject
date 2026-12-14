namespace CameraShakeSystem
{
    /// <summary>
    /// 再生中の個別カメラ振動を操作するためのハンドルです。
    /// </summary>
    public sealed class CameraShakeHandle
    {
        /// <summary>操作対象の振動インスタンス。</summary>
        private readonly CameraShakeInstance m_instance;

        /// <summary>
        /// ハンドルを生成します。
        /// </summary>
        /// <param name="instance">操作対象の振動インスタンス。</param>
        internal CameraShakeHandle(CameraShakeInstance instance)
        {
            m_instance = instance;
        }

        /// <summary>
        /// 現在も再生中かどうかを取得します。
        /// </summary>
        public bool IsPlaying => m_instance != null && m_instance.IsPlaying;

        /// <summary>
        /// 強度の個別倍率を変更します。
        /// </summary>
        /// <param name="strength">新しい強度倍率。</param>
        public void SetStrengthMultiplier(float strength)
        {
            m_instance?.SetStrengthMultiplier(strength);
        }

        /// <summary>
        /// この振動を停止します。
        /// </summary>
        public void Stop()
        {
            m_instance?.Stop();
        }
    }
}