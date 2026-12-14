using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// 個別の再生状態を保持し、時間・距離減衰を評価します。
    /// </summary>
    internal sealed class CameraShakeInstance
    {
        /// <summary>ランダムシード生成用の上限値。</summary>
        private const float MAX_RANDOM_SEED = 100f;

        /// <summary>再生リクエスト情報。</summary>
        private readonly CameraShakeRequest m_request;

        /// <summary>1周期の再生時間。</summary>
        private readonly float m_duration;

        /// <summary>ループ再生するかどうか。</summary>
        private readonly bool m_loop;

        /// <summary>ノイズ生成用のシード値。</summary>
        private readonly float m_seed;

        /// <summary>現在の経過時間。</summary>
        private float m_elapsedTime;

        /// <summary>現在の強度倍率。</summary>
        private float m_strengthMultiplier;

        /// <summary>現在再生中かどうかを取得します。</summary>
        internal bool IsPlaying { get; private set; } = true;

        /// <summary>追従対象の Transform を取得します。</summary>
        internal Transform Target => m_request.Target;

        /// <summary>空間計算モードを取得します。</summary>
        internal CameraShakeSpace Space => m_request.Space;

        /// <summary>振動の優先度を取得します。</summary>
        internal int Priority => m_request.Preset.Pattern.Priority;

        /// <summary>
        /// 振動インスタンスを初期化します。
        /// </summary>
        /// <param name="request">再生リクエスト情報。</param>
        internal CameraShakeInstance(CameraShakeRequest request)
        {
            m_request = request;
            m_duration = request.Preset.Duration;
            m_loop = request.LoopOverride ?? request.Preset.Loop;
            m_strengthMultiplier = request.StrengthMultiplier;
            m_seed = Random.Range(0f, MAX_RANDOM_SEED);
        }

        /// <summary>
        /// 強度の個別倍率を設定します。
        /// </summary>
        /// <param name="strength">新しい強度倍率。</param>
        internal void SetStrengthMultiplier(float strength)
        {
            m_strengthMultiplier = Mathf.Max(0f, strength);
        }

        /// <summary>
        /// この振動を停止状態にします。
        /// </summary>
        internal void Stop()
        {
            IsPlaying = false;
        }

        /// <summary>
        /// 現在フレームの振動サンプルを評価します。
        /// </summary>
        /// <param name="listener">3D 距離減衰の基準となる受信位置。</param>
        /// <param name="sample">評価された振動サンプル。</param>
        /// <returns>
        /// true：有効なサンプルが評価されました。
        /// false：停止済みまたは無効な設定のため評価できません。
        /// </returns>
        internal bool TryEvaluate(Transform listener, out CameraShakeSample sample)
        {
            sample = CameraShakeSample.Zero;

            // 無効なリクエストや追従対象消失時は停止して終了
            if (!IsPlaying || m_request.Preset == null || m_request.Preset.Pattern == null)
            {
                Stop();
                return false;
            }

            if (Space == CameraShakeSpace.FOLLOW_TARGET && Target == null)
            {
                Stop();
                return false;
            }

            // 3D 振動の場合は受信位置との距離に応じた減衰率を計算
            float attenuation = 1f;
            if (Space != CameraShakeSpace.TWO_DIMENSIONAL)
            {
                if (listener == null)
                {
                    return false;
                }

                Vector3 position = Space == CameraShakeSpace.FOLLOW_TARGET
                    ? Target.position
                    : m_request.Position;
                attenuation = m_request.Preset.Pattern.EvaluateDistance(Vector3.Distance(listener.position, position));
            }

            sample = m_request.Preset.Pattern.Evaluate(m_elapsedTime, m_duration, m_seed)
                * (attenuation * m_strengthMultiplier);
            return true;
        }

        /// <summary>
        /// 経過時間を進め、終了判定を行います。
        /// </summary>
        /// <param name="deltaTime">経過時間（秒）。</param>
        internal void Advance(float deltaTime)
        {
            if (!IsPlaying)
            {
                return;
            }

            m_elapsedTime += Mathf.Max(0f, deltaTime);
            if (m_loop)
            {
                m_elapsedTime = Mathf.Repeat(m_elapsedTime, m_duration);
            }
            else if (m_elapsedTime >= m_duration)
            {
                Stop();
            }
        }
    }
}