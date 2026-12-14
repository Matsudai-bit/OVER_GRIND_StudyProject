using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CameraShakeSystem
{
    /// <summary>
    /// Timeline 上に配置するカメラ振動クリップです。
    /// </summary>
    [Serializable]
    public sealed class CameraShakeClip : PlayableAsset, ITimelineClipAsset
    {
        [Header("振動プリセット")]
        [Tooltip("再生する振動プリセット。")]
        [SerializeField] private CameraShakePreset m_preset;

        [Header("クリップ個別設定")]
        [Tooltip("クリップ個別の強度倍率。")]
        [SerializeField, Min(0f)] private float m_strengthMultiplier = 1f;

        [Tooltip("ノイズ生成用のシード値。")]
        [SerializeField] private float m_seed = 0f;

        [Tooltip("ON: クリップ長の間、プリセットの Duration 周期でループします\nOFF: クリップ全体の長さに合わせて減衰カーブを伸縮します")]
        [SerializeField] private bool m_loopPattern = false;

        /// <summary>
        /// 使用する振動プリセットを取得または設定します。
        /// </summary>
        public CameraShakePreset Preset
        {
            get => m_preset;
            set => m_preset = value;
        }

        /// <summary>
        /// クリップの既定の長さを取得します。
        /// </summary>
        public override double duration => m_preset != null ? m_preset.Duration : base.duration;

        /// <summary>
        /// クリップがサポートする機能を取得します。
        /// </summary>
        public ClipCaps clipCaps => ClipCaps.Blending;

        /// <summary>
        /// 再生用の Playable を生成します。
        /// </summary>
        /// <param name="graph">PlayableGraph。</param>
        /// <param name="owner">所有者の GameObject。</param>
        /// <returns>生成された Playable。</returns>
        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            // Behaviour を生成し、Inspector の設定値を転写
            var playable = ScriptPlayable<CameraShakeBehaviour>.Create(graph);
            CameraShakeBehaviour behaviour = playable.GetBehaviour();
            behaviour.Preset = m_preset;
            behaviour.StrengthMultiplier = m_strengthMultiplier;
            behaviour.Seed = m_seed;
            behaviour.LoopPattern = m_loopPattern;
            return playable;
        }
    }
}