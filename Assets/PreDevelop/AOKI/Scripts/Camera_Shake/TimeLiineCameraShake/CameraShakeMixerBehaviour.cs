using UnityEngine;
using UnityEngine.Playables;

namespace CameraShakeSystem
{
    /// <summary>
    /// Timeline 上の複数クリップを評価・合成し、最終的な揺れを出力します。
    /// </summary>
    public sealed class CameraShakeMixerBehaviour : PlayableBehaviour
    {
        /// <summary>
        /// 毎フレーム全入力クリップの振動を評価・合成します。
        /// </summary>
        /// <param name="playable">ミキサーの Playable。</param>
        /// <param name="info">フレーム情報。</param>
        /// <param name="playerData">バインドされたプレイヤーデータ。</param>
        public override void ProcessFrame(Playable playable, FrameData info, object playerData)
        {
            int inputCount = playable.GetInputCount();
            if (inputCount == 0)
            {
                CameraShakeTimelineDriver.Reset(this);
                return;
            }

            CameraShakeSample totalSample = CameraShakeSample.Zero;
            bool hasActiveClip = false;

            // 全入力クリップを走査し、重み付きで加算合成
            for (int i = 0; i < inputCount; i++)
            {
                float inputWeight = playable.GetInputWeight(i);
                if (inputWeight <= 0f)
                {
                    continue;
                }

                var inputPlayable = (ScriptPlayable<CameraShakeBehaviour>)playable.GetInput(i);
                CameraShakeBehaviour behaviour = inputPlayable.GetBehaviour();

                if (behaviour.Preset == null || behaviour.Preset.Pattern == null)
                {
                    continue;
                }

                hasActiveClip = true;

                double elapsedTime = System.Math.Max(0d, inputPlayable.GetTime());
                double clipDuration = inputPlayable.GetDuration();

                // ループ設定に応じて評価時間と周期を決定
                float evalDuration;
                float evalTime;
                if (behaviour.LoopPattern)
                {
                    evalDuration = behaviour.Preset.Duration;
                    evalTime = Mathf.Repeat((float)elapsedTime, evalDuration);
                }
                else
                {
                    evalDuration = Mathf.Max(CameraShakePreset.MIN_DURATION, (float)clipDuration);
                    evalTime = Mathf.Clamp((float)elapsedTime, 0f, evalDuration);
                }

                CameraShakeSample sample = behaviour.Preset.Pattern.Evaluate(evalTime, evalDuration, behaviour.Seed)
                    * (behaviour.StrengthMultiplier * inputWeight);

                totalSample += sample;
            }

            // 有効なクリップがあり、かつ揺れがゼロでなければドライバーへ反映
            if (hasActiveClip && !totalSample.IsZero)
            {
                CameraShakeTimelineDriver.SetSample(this, totalSample);
            }
            else
            {
                CameraShakeTimelineDriver.Reset(this);
            }
        }

        /// <summary>
        /// PlayableGraph 停止時にドライバーのサンプルをリセットします。
        /// </summary>
        /// <param name="playable">ミキサーの Playable。</param>
        public override void OnGraphStop(Playable playable)
        {
            CameraShakeTimelineDriver.Reset(this);
        }
    }
}