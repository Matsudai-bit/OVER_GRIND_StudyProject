using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// 再利用可能なカメラ振動プリセットです。再生状態は保持しません。
    /// </summary>
    [CreateAssetMenu(fileName = "CameraShakePreset", menuName = "Camera Shake/Camera Shake Preset")]
    public sealed class CameraShakePreset : ScriptableObject
    {
        /// <summary>許容される最小再生時間（秒）。</summary>
        public const float MIN_DURATION = 0.001f;

        [Header("再生設定")]
        [Tooltip("1周期の長さ（秒）。")]
        [SerializeField, Min(MIN_DURATION)] private float m_duration = 0.25f;

        [Tooltip("ループ再生するかどうか。")]
        [SerializeField] private bool m_loop = false;

        [Header("振動パターン")]
        [Tooltip("振動の振幅・周波数・減衰設定。")]
        [SerializeField] private CameraShakePattern m_pattern = new CameraShakePattern();

        /// <summary>
        /// 1周期の長さを取得します。
        /// </summary>
        public float Duration => Mathf.Max(MIN_DURATION, m_duration);

        /// <summary>
        /// ループ再生の既定値を取得します。
        /// </summary>
        public bool Loop => m_loop;

        /// <summary>
        /// 振動パターンを取得します。
        /// </summary>
        public CameraShakePattern Pattern => m_pattern;
    }
}