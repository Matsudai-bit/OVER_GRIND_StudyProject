using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// ユーザーのカメラ振動設定を管理します。
    /// </summary>
    public sealed class CameraShakeSettings
    {
        /// <summary>有効フラグの保存キー。</summary>
        private const string KEY_ENABLED = "CameraShake_Enabled";

        /// <summary>全体強度の保存キー。</summary>
        private const string KEY_STRENGTH = "CameraShake_MasterStrength";

        /// <summary>カメラ振動機能が有効かどうかを取得します。</summary>
        public bool IsEnabled { get; private set; }

        /// <summary>全体の振動強度（0 1）を取得します。</summary>
        public float MasterStrength { get; private set; }

        /// <summary>
        /// PlayerPrefs から設定を読み込んで初期化します。
        /// </summary>
        public CameraShakeSettings()
        {
            IsEnabled = PlayerPrefs.GetInt(KEY_ENABLED, 1) == 1;
            MasterStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_STRENGTH, 1f));
        }

        /// <summary>
        /// 有効状態を設定します。
        /// </summary>
        /// <param name="isEnabled">有効化するかどうか。</param>
        public void SetEnabled(bool isEnabled)
        {
            IsEnabled = isEnabled;
        }

        /// <summary>
        /// 全体強度を設定します。
        /// </summary>
        /// <param name="strength">全体強度（0 1）。</param>
        public void SetMasterStrength(float strength)
        {
            MasterStrength = Mathf.Clamp01(strength);
        }

        /// <summary>
        /// 現在の設定を PlayerPrefs に保存します。
        /// </summary>
        public void Save()
        {
            PlayerPrefs.SetInt(KEY_ENABLED, IsEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(KEY_STRENGTH, MasterStrength);
            PlayerPrefs.Save();
        }
    }
}