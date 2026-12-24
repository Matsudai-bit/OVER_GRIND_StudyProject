using UnityEngine;
using UnityEngine.Playables;

/// <summary>
/// トラック上の複数のカメラシェイククリップを合成し、拡張コンポーネントへ適用するミキサーです。
/// </summary>
public class CameraShakeMixerBehaviour : PlayableBehaviour
{
    /// <summary>
    /// トラックにバインドされているシェイク拡張コンポーネントのキャッシュ。
    /// </summary>
    private CinemachineCameraShakeExtension m_boundExtension;

    /// <summary>
    /// 毎フレーム各クリップの重みに応じて揺れを合成し、バインド先へ設定します。
    /// </summary>
    /// <param name="playable">ミキサー自身の Playable。</param>
    /// <param name="info">フレーム評価情報。</param>
    /// <param name="playerData">トラックにバインドされたオブジェクト。</param>
    public override void ProcessFrame(Playable playable, FrameData info, object playerData)
    {
        CinemachineCameraShakeExtension shakeExtension = playerData as CinemachineCameraShakeExtension;
        if (shakeExtension == null)
        {
            return;
        }

        m_boundExtension = shakeExtension;

        int inputCount = playable.GetInputCount();
        Vector3 blendedPosition = Vector3.zero;
        Vector3 blendedRotation = Vector3.zero;

        // 有効な全クリップの揺れを現在のウェイトで合成する
        for (int i = 0; i < inputCount; i++)
        {
            float inputWeight = playable.GetInputWeight(i);
            if (inputWeight <= 0f)
            {
                continue;
            }

            ScriptPlayable<CameraShakeBehaviour> inputPlayable = (ScriptPlayable<CameraShakeBehaviour>)playable.GetInput(i);
            CameraShakeBehaviour inputBehaviour = inputPlayable.GetBehaviour();
            if (inputBehaviour == null)
            {
                continue;
            }

            double clipTime = inputPlayable.GetTime();
            double clipDuration = inputPlayable.GetDuration();
            inputBehaviour.EvaluateShake(clipTime, clipDuration, out Vector3 clipPosition, out Vector3 clipRotation);

            blendedPosition += clipPosition * inputWeight;
            blendedRotation += clipRotation * inputWeight;
        }

        shakeExtension.SetShakeOffset(blendedPosition, blendedRotation);
    }

    /// <summary>
    /// Playable 破棄時にシェイクの残存オフセットをリセットします。
    /// </summary>
    /// <param name="playable">破棄対象の Playable。</param>
    public override void OnPlayableDestroy(Playable playable)
    {
        ResetBoundExtension();
        m_boundExtension = null;
    }

    /// <summary>
    /// Timeline 停止時にシェイクの残存オフセットをリセットします。
    /// </summary>
    /// <param name="playable">停止対象の Playable。</param>
    public override void OnGraphStop(Playable playable)
    {
        ResetBoundExtension();
    }

    /// <summary>
    /// バインド先のシェイクオフセットを安全にリセットします。
    /// </summary>
    private void ResetBoundExtension()
    {
        if (m_boundExtension != null)
        {
            m_boundExtension.ResetShake();
        }
    }
}