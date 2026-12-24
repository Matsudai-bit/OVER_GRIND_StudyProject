using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CameraShakeSystem
{
    /// <summary>
    /// カメラ振動の再生、ユーザー設定、最終出力を管理します。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class CameraShakeManager : MonoBehaviour
    {
        /// <summary>ゲーム全体のカメラ振動管理者を取得します。</summary>
        public static CameraShakeManager Instance { get; private set; }

        [Header("振動設定")]
        [Tooltip("複数振動の合成方式。")]
        [SerializeField] private CameraShakeBlendMode m_blendMode = CameraShakeBlendMode.ADDITIVE;

        [Tooltip("Time.timeScale に連動して一時停止するかどうか。")]
        [SerializeField] private bool m_pauseWithTimeScale = true;

        [Tooltip("シーン遷移時に全振動を停止するかどうか。")]
        [SerializeField] private bool m_stopOnSceneChange = true;

        [Header("安全上限（加算合成時の破綻防止）")]
        [Tooltip("位置オフセットの最大許容量。")]
        [SerializeField, Min(0.01f)] private float m_maxPositionOffset = 1.5f;

        [Tooltip("回転オフセットの最大許容量。")]
        [SerializeField, Min(0.1f)] private float m_maxRotationOffset = 15f;

        [Header("3D振動の受信位置（プレイヤー）")]
        [Tooltip("3D 距離減衰の基準となる Transform。")]
        [SerializeField] private Transform m_listener;

        [Header("振動要求イベント（任意）")]
        [Tooltip("イベント経由で再生要求を受け取るアセット。")]
        [SerializeField] private CameraShakeRequestEvent m_requestEvent;

        /// <summary>再生中の振動インスタンス一覧。</summary>
        private readonly List<CameraShakeInstance> m_instances = new List<CameraShakeInstance>();

        /// <summary>振動サンプルの合成器。</summary>
        private readonly CameraShakeMixer m_mixer = new CameraShakeMixer();

        /// <summary>最終出力値の保持オブジェクト。</summary>
        private readonly CameraShakeOutput m_output = new CameraShakeOutput();

        /// <summary>ユーザー設定の保持オブジェクト。</summary>
        private CameraShakeSettings m_settings;

        /// <summary>手動一時停止中かどうか。</summary>
        private bool m_isPaused;

        /// <summary>アプリケーションがフォーカス中かどうか。</summary>
        private bool m_hasFocus = true;

        /// <summary>アプリケーションが一時停止中かどうか。</summary>
        private bool m_isApplicationPaused;

        /// <summary>イベント購読済みかどうか。</summary>
        private bool m_isSubscribed;

        /// <summary>ユーザー設定を取得します。</summary>
        public CameraShakeSettings Settings => m_settings;

        /// <summary>3D 振動の受信位置を取得します。</summary>
        public Transform Listener => m_listener;

        /// <summary>現在一時停止中かどうかを取得します。</summary>
        public bool IsPaused => m_isPaused;

        /// <summary>現在フレームの最終出力サンプルを取得します。</summary>
        public CameraShakeSample CurrentOutput => m_output.CurrentSample;

        /// <summary>振動の出力が許可されている状態かどうか。</summary>
        private bool CanOutput => isActiveAndEnabled && m_settings != null && m_settings.IsEnabled &&
            !m_isPaused && m_hasFocus && !m_isApplicationPaused &&
            (!m_pauseWithTimeScale || Time.timeScale > 0f);

        private void Awake()
        {
            // シングルトンの重複防止と永続化
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            m_settings = new CameraShakeSettings();
            m_hasFocus = Application.isFocused;
        }

        private void OnEnable()
        {
            if (Instance != this || m_isSubscribed)
            {
                return;
            }

            if (m_requestEvent != null)
            {
                m_requestEvent.OnRequested += OnRequested;
            }

            SceneManager.activeSceneChanged += OnSceneChanged;
            m_isSubscribed = true;
        }

        private void OnDisable()
        {
            if (Instance != this)
            {
                return;
            }

            if (m_isSubscribed)
            {
                if (m_requestEvent != null)
                {
                    m_requestEvent.OnRequested -= OnRequested;
                }

                SceneManager.activeSceneChanged -= OnSceneChanged;
                m_isSubscribed = false;
            }

            StopAll();
            m_settings?.Save();
        }

        private void OnDestroy()
        {
            if (Instance != this)
            {
                return;
            }

            StopAll();
            Instance = null;
        }

        private void OnApplicationQuit()
        {
            if (Instance != this)
            {
                return;
            }

            StopAll();
            m_settings?.Save();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            m_hasFocus = hasFocus;
            if (!hasFocus && Instance == this)
            {
                m_output.Reset();
            }
        }

        private void OnApplicationPause(bool isPaused)
        {
            m_isApplicationPaused = isPaused;
            if (isPaused && Instance == this)
            {
                m_output.Reset();
            }
        }

        /// <summary>
        /// シーン遷移時のリセット処理を行います。
        /// </summary>
        /// <param name="current">遷移前のシーン。</param>
        /// <param name="next">遷移後のシーン。</param>
        private void OnSceneChanged(Scene current, Scene next)
        {
            // リトライ・再プレイ時に一時停止状態や前シーンの参照が残らないようリセット
            m_isPaused = false;
            m_listener = null;
            CameraShakeTimelineDriver.Reset();

            if (m_stopOnSceneChange)
            {
                StopAll();
            }
        }

        /// <summary>
        /// イベント経由の振動リクエストを処理します。
        /// </summary>
        /// <param name="request">再生リクエスト情報。</param>
        private void OnRequested(CameraShakeRequest request)
        {
            Play(request);
        }

        /// <summary>
        /// 2D カメラ振動を再生します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>再生操作用ハンドル。</returns>
        public CameraShakeHandle Play2D(CameraShakePreset preset,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return Play(CameraShakeRequest.Create2D(preset, loopOverride, strengthMultiplier));
        }

        /// <summary>
        /// 指定座標から距離減衰付きカメラ振動を再生します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="position">発生源のワールド座標。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>再生操作用ハンドル。</returns>
        public CameraShakeHandle Play3DAtPosition(CameraShakePreset preset, Vector3 position,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return Play(CameraShakeRequest.Create3DAtPosition(preset, position, loopOverride, strengthMultiplier));
        }

        /// <summary>
        /// 指定 Transform に追従するカメラ振動を再生します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="target">追従対象の Transform。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>再生操作用ハンドル。</returns>
        public CameraShakeHandle Play3DFollowing(CameraShakePreset preset, Transform target,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return Play(CameraShakeRequest.Create3DFollowing(preset, target, loopOverride, strengthMultiplier));
        }

        /// <summary>
        /// 指定の振動要求を登録します。
        /// </summary>
        /// <param name="request">再生リクエスト情報。</param>
        /// <returns>再生操作用ハンドル（登録失敗時は null）。</returns>
        public CameraShakeHandle Play(CameraShakeRequest request)
        {
            if (Instance != this || !CanOutput || request.Preset == null || request.Preset.Pattern == null)
            {
                return null;
            }

            if (request.Space == CameraShakeSpace.FOLLOW_TARGET && request.Target == null)
            {
                return null;
            }

            CameraShakeInstance instance = new CameraShakeInstance(request);
            m_instances.Add(instance);
            return new CameraShakeHandle(instance);
        }

        /// <summary>
        /// UnityEvent からプリセットを 2D 再生します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        public void Play2DFromEvent(CameraShakePreset preset)
        {
            Play2D(preset);
        }

        /// <summary>
        /// 3D 振動の受信位置を設定します。
        /// </summary>
        /// <param name="listener">受信位置となる Transform。</param>
        public void SetListener(Transform listener)
        {
            m_listener = listener;
        }

        /// <summary>
        /// カメラ振動機能を有効化または無効化します。
        /// </summary>
        /// <param name="isEnabled">有効化するかどうか。</param>
        public void SetEnabled(bool isEnabled)
        {
            if (Instance != this || m_settings == null)
            {
                return;
            }

            m_settings.SetEnabled(isEnabled);
            if (!isEnabled)
            {
                StopAll();
            }
        }

        /// <summary>
        /// 全体の振動強度を設定します。
        /// </summary>
        /// <param name="strength">全体強度（0 1）。</param>
        public void SetMasterStrength(float strength)
        {
            if (Instance != this || m_settings == null)
            {
                return;
            }

            m_settings.SetMasterStrength(strength);
            if (m_settings.MasterStrength <= 0f)
            {
                m_output.Reset();
            }
        }

        /// <summary>
        /// 設定を保存します。オプション画面確定時に呼び出します。
        /// </summary>
        public void SaveSettings()
        {
            m_settings?.Save();
        }

        /// <summary>
        /// 振動の合成方式を変更します。
        /// </summary>
        /// <param name="mode">新しい合成方式。</param>
        public void SetBlendMode(CameraShakeBlendMode mode)
        {
            m_blendMode = mode;
        }

        /// <summary>
        /// 振動再生を一時停止または再開します。
        /// </summary>
        /// <param name="isPaused">一時停止するかどうか。</param>
        public void SetPaused(bool isPaused)
        {
            if (Instance != this)
            {
                return;
            }

            m_isPaused = isPaused;
            if (isPaused)
            {
                m_output.Reset();
            }
        }

        /// <summary>
        /// 指定 Transform に追従する振動を停止します。
        /// </summary>
        /// <param name="target">停止対象の Transform。</param>
        public void Stop3DFollowing(Transform target)
        {
            if (target == null)
            {
                return;
            }

            foreach (CameraShakeInstance instance in m_instances)
            {
                if (instance.Space == CameraShakeSpace.FOLLOW_TARGET && instance.Target == target)
                {
                    instance.Stop();
                }
            }
        }

        /// <summary>
        /// 現在登録されている全振動を停止し、出力をリセットします。
        /// </summary>
        public void StopAll()
        {
            foreach (CameraShakeInstance instance in m_instances)
            {
                instance.Stop();
            }

            m_instances.Clear();
            m_output.Reset();
            CameraShakeTimelineDriver.Reset();
        }

        /// <summary>
        /// CinemachineBrain より先に実行され、当フレームの揺れ量を確定させます。
        /// </summary>
        private void LateUpdate()
        {
            if (Instance != this)
            {
                return;
            }

            if (!CanOutput || m_instances.Count == 0)
            {
                m_output.Reset();
                return;
            }

            // リスナー未設定時はメインカメラをフォールバックとして使用
            Transform listener = m_listener != null
                ? m_listener
                : (Camera.main != null ? Camera.main.transform : null);

            m_mixer.Begin(m_blendMode);
            float deltaTime = m_pauseWithTimeScale ? Time.deltaTime : Time.unscaledDeltaTime;

            // 全インスタンスを評価・合成し、終了済みのものを除去
            for (int i = m_instances.Count - 1; i >= 0; --i)
            {
                CameraShakeInstance instance = m_instances[i];
                if (instance.TryEvaluate(listener, out CameraShakeSample sample))
                {
                    m_mixer.Add(sample, instance.Priority);
                }

                instance.Advance(deltaTime);
                if (!instance.IsPlaying)
                {
                    m_instances.RemoveAt(i);
                }
            }

            m_output.Apply(m_mixer.GetOutput(m_settings.MasterStrength, m_maxPositionOffset, m_maxRotationOffset));
        }
    }
}