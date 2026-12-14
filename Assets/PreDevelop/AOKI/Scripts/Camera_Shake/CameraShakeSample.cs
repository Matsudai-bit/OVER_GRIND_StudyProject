using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// 1フレーム分の位置・回転オフセット量を表します。
    /// </summary>
    public readonly struct CameraShakeSample
    {
        /// <summary>ゼロ判定用の微小閾値。</summary>
        private const float ZERO_EPSILON_SQR = 0.0000001f;

        /// <summary>位置オフセット。</summary>
        public Vector3 Position { get; }

        /// <summary>回転オフセット（オイラー角）。</summary>
        public Vector3 Rotation { get; }

        /// <summary>オフセットがゼロのサンプルを取得します。</summary>
        public static CameraShakeSample Zero => new CameraShakeSample(Vector3.zero, Vector3.zero);

        /// <summary>
        /// 位置・回転ともに実質ゼロかどうかを取得します。
        /// </summary>
        public bool IsZero => Position.sqrMagnitude <= ZERO_EPSILON_SQR && Rotation.sqrMagnitude <= ZERO_EPSILON_SQR;

        /// <summary>
        /// 振動サンプルを生成します。
        /// </summary>
        /// <param name="position">位置オフセット。</param>
        /// <param name="rotation">回転オフセット。</param>
        public CameraShakeSample(Vector3 position, Vector3 rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        /// <summary>
        /// 2つのサンプルを加算します。
        /// </summary>
        public static CameraShakeSample operator +(CameraShakeSample a, CameraShakeSample b)
        {
            return new CameraShakeSample(a.Position + b.Position, a.Rotation + b.Rotation);
        }

        /// <summary>
        /// サンプルにスカラー倍率を掛けます。
        /// </summary>
        public static CameraShakeSample operator *(CameraShakeSample a, float multiplier)
        {
            return new CameraShakeSample(a.Position * multiplier, a.Rotation * multiplier);
        }
    }
}