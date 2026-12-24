using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CameraShakeSystem
{
    /// <summary>
    /// Timeline 上でカメラ振動クリップを配置するトラックです。
    /// </summary>
    [TrackColor(0.95f, 0.45f, 0.2f)]
    [TrackClipType(typeof(CameraShakeClip))]
    public sealed class CameraShakeTrack : TrackAsset
    {
        /// <summary>
        /// トラック用のミキサー Playable を生成します。
        /// </summary>
        /// <param name="graph">PlayableGraph。</param>
        /// <param name="go">バインド先の GameObject。</param>
        /// <param name="inputCount">入力クリップ数。</param>
        /// <returns>生成されたミキサー Playable。</returns>
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
        {
            return ScriptPlayable<CameraShakeMixerBehaviour>.Create(graph, inputCount);
        }

        /// <summary>
        /// クリップ作成時にプリセットの既定長と表示名を反映します。
        /// </summary>
        /// <param name="clip">作成された TimelineClip。</param>
        protected override void OnCreateClip(TimelineClip clip)
        {
            base.OnCreateClip(clip);
            if (clip.asset is CameraShakeClip shakeClip && shakeClip.Preset != null)
            {
                clip.duration = shakeClip.Preset.Duration;
                clip.displayName = shakeClip.Preset.name;
            }
        }
    }
}