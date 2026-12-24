using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// CinemachineCameraShakeExtension を制御するための Timeline カスタムトラックです。
/// </summary>
[TrackColor(0.85f, 0.35f, 0.25f)]
[TrackClipType(typeof(CameraShakeClip))]
[TrackBindingType(typeof(CinemachineCameraShakeExtension))]
public class CameraShakeTrack : TrackAsset
{
    /// <summary>
    /// トラック全体のクリップをブレンドするためのミキサーを生成します。
    /// </summary>
    /// <param name="graph">PlayableGraph。</param>
    /// <param name="go">PlayableDirector を持つ GameObject。</param>
    /// <param name="inputCount">トラック上のクリップ数。</param>
    /// <returns>生成されたミキサー Playable。</returns>
    public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount)
    {
        return ScriptPlayable<CameraShakeMixerBehaviour>.Create(graph, inputCount);
    }
}