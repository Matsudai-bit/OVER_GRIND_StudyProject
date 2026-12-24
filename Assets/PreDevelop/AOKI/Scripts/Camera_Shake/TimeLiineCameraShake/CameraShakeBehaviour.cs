using UnityEngine.Playables;

namespace CameraShakeSystem
{
    /// <summary>
    /// Timeline クリップ単位のカメラ振動パラメータです。
    /// </summary>
    public sealed class CameraShakeBehaviour : PlayableBehaviour
    {
        /// <summary>使用する振動プリセット。</summary>
        public CameraShakePreset Preset;

        /// <summary>クリップ個別の強度倍率。</summary>
        public float StrengthMultiplier = 1f;

        /// <summary>ノイズ生成用のシード値。</summary>
        public float Seed = 0f;

        /// <summary>プリセット周期でループさせるかどうか。</summary>
        public bool LoopPattern = false;
    }
}