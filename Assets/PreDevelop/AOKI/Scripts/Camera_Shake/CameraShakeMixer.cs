using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// 複数のカメラ振動を1つの位置・回転オフセットに集約します。
    /// </summary>
    public sealed class CameraShakeMixer
    {
        /// <summary>強度評価における回転成分の重み係数。</summary>
        private const float ROTATION_STRENGTH_WEIGHT = 0.1f;

        /// <summary>現在の合成モード。</summary>
        private CameraShakeBlendMode m_mode;

        /// <summary>合成結果のサンプル。</summary>
        private CameraShakeSample m_result;

        /// <summary>現在採用されている最大優先度。</summary>
        private int m_bestPriority;

        /// <summary>現在採用されている最大強度。</summary>
        private float m_bestStrength;

        /// <summary>有効なサンプルが1つ以上追加されたかどうか。</summary>
        private bool m_hasSample;

        /// <summary>
        /// 合成処理を初期化して開始します。
        /// </summary>
        /// <param name="mode">使用する合成モード。</param>
        public void Begin(CameraShakeBlendMode mode)
        {
            m_mode = mode;
            m_result = CameraShakeSample.Zero;
            m_bestPriority = int.MinValue;
            m_bestStrength = 0f;
            m_hasSample = false;
        }

        /// <summary>
        /// 振動サンプルを現在の合成モードに従って追加します。
        /// </summary>
        /// <param name="sample">追加する振動サンプル。</param>
        /// <param name="priority">振動の優先度。</param>
        public void Add(CameraShakeSample sample, int priority)
        {
            if (sample.IsZero)
            {
                return;
            }

            switch (m_mode)
            {
                case CameraShakeBlendMode.PRIORITY:
                    if (!m_hasSample || priority > m_bestPriority)
                    {
                        m_bestPriority = priority;
                        m_result = sample;
                    }
                    else if (priority == m_bestPriority)
                    {
                        m_result += sample;
                    }
                    break;

                case CameraShakeBlendMode.STRONGEST:
                    float strength = sample.Position.magnitude + sample.Rotation.magnitude * ROTATION_STRENGTH_WEIGHT;
                    if (!m_hasSample || strength > m_bestStrength)
                    {
                        m_bestStrength = strength;
                        m_result = sample;
                    }
                    break;

                case CameraShakeBlendMode.ADDITIVE:
                default:
                    m_result += sample;
                    break;
            }

            m_hasSample = true;
        }

        /// <summary>
        /// 全体強度と上限クランプを適用した最終出力サンプルを取得します。
        /// </summary>
        /// <param name="masterStrength">全体強度倍率（0 1）。</param>
        /// <param name="maxPositionOffset">位置オフセットの最大許容量。</param>
        /// <param name="maxRotationOffset">回転オフセットの最大許容量。</param>
        /// <returns>クランプ済みの最終振動サンプル。</returns>
        public CameraShakeSample GetOutput(float masterStrength, float maxPositionOffset, float maxRotationOffset)
        {
            CameraShakeSample scaled = m_result * Mathf.Clamp01(masterStrength);
            Vector3 clampedPos = Vector3.ClampMagnitude(scaled.Position, Mathf.Max(0f, maxPositionOffset));
            Vector3 clampedRot = Vector3.ClampMagnitude(scaled.Rotation, Mathf.Max(0f, maxRotationOffset));
            return new CameraShakeSample(clampedPos, clampedRot);
        }
    }
}