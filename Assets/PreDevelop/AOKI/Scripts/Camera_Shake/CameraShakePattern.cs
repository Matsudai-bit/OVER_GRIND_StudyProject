using System;
using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// 位置・回転の揺れ幅と距離減衰の共通設定です。
    /// </summary>
    [Serializable]
    public sealed class CameraShakePattern
    {
        /// <summary>回転ノイズ用のシードオフセット値。</summary>
        private const float ROTATION_SEED_OFFSET = 37.3f;

        /// <summary>Y 軸ノイズ用のシードオフセット値。</summary>
        private const float NOISE_Y_SEED_OFFSET = 11.7f;

        /// <summary>Z 軸ノイズ用のシードオフセット値。</summary>
        private const float NOISE_Z_SEED_OFFSET = 23.1f;

        [Header("位置の揺れ（ローカル座標オフセット）")]
        [Tooltip("位置の最大揺れ幅。")]
        [SerializeField] private Vector3 m_positionAmplitude = new Vector3(0.2f, 0.2f, 0f);

        [Tooltip("位置の振動周波数。")]
        [SerializeField, Min(0.1f)] private float m_positionFrequency = 25f;

        [Tooltip("時間経過に伴う位置振幅の減衰カーブ。")]
        [SerializeField] private AnimationCurve m_positionCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        [Header("回転の揺れ（ローカル角度オフセット）")]
        [Tooltip("回転の最大揺れ幅（度）。")]
        [SerializeField] private Vector3 m_rotationAmplitude = new Vector3(0.5f, 0.5f, 1.5f);

        [Tooltip("回転の振動周波数。")]
        [SerializeField, Min(0.1f)] private float m_rotationFrequency = 25f;

        [Tooltip("時間経過に伴う回転振幅の減衰カーブ。")]
        [SerializeField] private AnimationCurve m_rotationCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        [Header("競合制御")]
        [Tooltip("PRIORITY モード時に参照される優先度。")]
        [SerializeField] private int m_priority = 0;

        [Header("距離減衰（3D再生時のみ）")]
        [Tooltip("減衰が始まる最小距離。")]
        [SerializeField, Min(0f)] private float m_minDistance = 2f;

        [Tooltip("振動がゼロになる最大距離。")]
        [SerializeField, Min(0f)] private float m_maxDistance = 20f;

        [Tooltip("距離に応じた減衰カーブ。")]
        [SerializeField] private AnimationCurve m_distanceCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        /// <summary>
        /// 優先度を取得します。大きいほど優先されます。
        /// </summary>
        public int Priority => m_priority;

        /// <summary>
        /// 経過時間と進行度から位置・回転オフセットを評価します。
        /// </summary>
        /// <param name="elapsedTime">経過時間（秒）。</param>
        /// <param name="duration">1周期の長さ（秒）。</param>
        /// <param name="seed">ノイズ生成用シード値。</param>
        /// <returns>評価された振動サンプル。</returns>
        public CameraShakeSample Evaluate(float elapsedTime, float duration, float seed)
        {
            float progress = duration > 0f ? Mathf.Clamp01(elapsedTime / duration) : 1f;

            // 位置オフセットの計算
            float posEnvelope = EvaluateCurve(m_positionCurve, progress);
            Vector3 posNoise = SampleNoise3D(seed, elapsedTime * m_positionFrequency);
            Vector3 position = Vector3.Scale(m_positionAmplitude, posNoise) * posEnvelope;

            // 回転オフセットの計算
            float rotEnvelope = EvaluateCurve(m_rotationCurve, progress);
            Vector3 rotNoise = SampleNoise3D(seed + ROTATION_SEED_OFFSET, elapsedTime * m_rotationFrequency);
            Vector3 rotation = Vector3.Scale(m_rotationAmplitude, rotNoise) * rotEnvelope;

            return new CameraShakeSample(position, rotation);
        }

        /// <summary>
        /// 距離から振動の減衰倍率を取得します。
        /// </summary>
        /// <param name="distance">発生源と受信位置の距離。</param>
        /// <returns>減衰倍率（0 1）。</returns>
        public float EvaluateDistance(float distance)
        {
            float minDistance = Mathf.Max(0f, m_minDistance);
            float maxDistance = Mathf.Max(minDistance, m_maxDistance);

            if (distance <= minDistance)
            {
                return 1f;
            }

            if (distance >= maxDistance)
            {
                return 0f;
            }

            return EvaluateCurve(m_distanceCurve, (distance - minDistance) / (maxDistance - minDistance));
        }

        /// <summary>
        /// 3軸分のパーリンノイズ（-1 1）をサンプリングします。
        /// </summary>
        /// <param name="seed">ノイズのシード値。</param>
        /// <param name="time">サンプリング時間。</param>
        /// <returns>3軸のノイズベクトル。</returns>
        private static Vector3 SampleNoise3D(float seed, float time)
        {
            return new Vector3(
                Mathf.PerlinNoise(seed, time) * 2f - 1f,
                Mathf.PerlinNoise(seed + NOISE_Y_SEED_OFFSET, time) * 2f - 1f,
                Mathf.PerlinNoise(seed + NOISE_Z_SEED_OFFSET, time) * 2f - 1f);
        }

        /// <summary>
        /// AnimationCurve を安全に評価し 0 1 にクランプします。
        /// </summary>
        /// <param name="curve">評価対象のカーブ。</param>
        /// <param name="progress">正規化された進行度（0 1）。</param>
        /// <returns>評価値（0 1）。</returns>
        private static float EvaluateCurve(AnimationCurve curve, float progress)
        {
            return Mathf.Clamp01(curve == null || curve.length == 0 ? 1f : curve.Evaluate(progress));
        }
    }
}