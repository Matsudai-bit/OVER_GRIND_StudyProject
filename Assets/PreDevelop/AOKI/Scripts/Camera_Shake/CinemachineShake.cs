using UnityEngine;
using Unity.Cinemachine;
using CameraShakeSystem;

/// <summary>
/// CameraShakeManager および Timeline の出力を Cinemachine カメラへ適用する拡張コンポーネントです。
/// 実行中は CinemachineBrain と他拡張（ロックオン等）の完了後に LateUpdate で加算するため、
/// 他の CinemachineExtension に補正値をリセットされても揺れが消えません。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)]
[AddComponentMenu("Cinemachine/Extensions/Cinemachine Shake")]
public sealed class CinemachineShake : CinemachineExtension
{
    private const float POSITION_EPSILON_SQR = 1e-8f;
    private const float ROTATION_EPSILON_DEG = 0.001f;

    /// <summary>互換再生用のフォールバックプリセット。</summary>
    private static CameraShakePreset s_compatPreset;

    /// <summary>直前に LateUpdate で揺れを適用した状態（多重適用・ドリフト防止用）。</summary>
    private static CinemachineShake s_lastOwner;
    private static Transform s_lastTargetTransform;
    private static Vector3 s_lastWrittenPosition;
    private static Quaternion s_lastWrittenRotation = Quaternion.identity;
    private static Vector3 s_lastAppliedWorldPositionOffset;
    private static Quaternion s_lastAppliedLocalRotationOffset = Quaternion.identity;
    private static bool s_hasAppliedOffset;
    private static int s_lastAppliedFrame = -1;

    [Header("このカメラでの個別倍率")]
    [Tooltip("この仮想カメラに適用する振動の個別倍率。")]
    [SerializeField, Range(0f, 2f)] private float m_cameraMultiplier = 1f;

    [Header("動作確認用（読み取り専用）")]
    [Tooltip("現在フレームに適用中の位置オフセット。")]
    [SerializeField] private Vector3 m_debugCurrentPositionOffset;

    [Tooltip("現在フレームに適用中の回転オフセット。")]
    [SerializeField] private Vector3 m_debugCurrentRotationOffset;

    private CinemachineBrain m_cachedBrain;
    private int m_lastEvaluatedFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_compatPreset = null;
        s_lastOwner = null;
        s_lastTargetTransform = null;
        s_lastWrittenPosition = Vector3.zero;
        s_lastWrittenRotation = Quaternion.identity;
        s_lastAppliedWorldPositionOffset = Vector3.zero;
        s_lastAppliedLocalRotationOffset = Quaternion.identity;
        s_hasAppliedOffset = false;
        s_lastAppliedFrame = -1;
    }

    private void OnDisable()
    {
        if (Application.isPlaying && s_lastOwner == this)
        {
            RestorePreviousOffsetIfNeeded();
        }
    }

    /// <summary>
    /// Cinemachine のパイプライン最終ステージ後に呼ばれます。
    /// 実行中はアクティブ判定のみ記録し、実際の適用は LateUpdate で行います。
    /// </summary>
    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize)
        {
            return;
        }

        if (Application.isPlaying)
        {
            m_lastEvaluatedFrame = Time.frameCount;
            return;
        }

        // Edit モード（Timeline プレビュー等）では従来通り CameraState へ直接反映
        if (m_cameraMultiplier <= 0f)
        {
            return;
        }

        CameraShakeSample sample = EvaluateSample();
        m_debugCurrentPositionOffset = sample.Position;
        m_debugCurrentRotationOffset = sample.Rotation;

        if (sample.IsZero)
        {
            return;
        }

        Quaternion currentOrientation = state.RawOrientation * state.OrientationCorrection;
        state.PositionCorrection += currentOrientation * sample.Position;
        state.OrientationCorrection *= Quaternion.Euler(sample.Rotation);
    }

    /// <summary>
    /// CinemachineBrain が Main Camera の位置・回転を確定させた後に揺れを加算します。
    /// </summary>
    private void LateUpdate()
    {
        if (!Application.isPlaying || s_lastAppliedFrame == Time.frameCount)
        {
            return;
        }

        RestorePreviousOffsetIfNeeded();

        if (m_lastEvaluatedFrame != Time.frameCount || m_cameraMultiplier <= 0f)
        {
            m_debugCurrentPositionOffset = Vector3.zero;
            m_debugCurrentRotationOffset = Vector3.zero;
            return;
        }

        CinemachineBrain brain = ResolveBrain();
        if (brain == null)
        {
            return;
        }

        CameraShakeSample sample = EvaluateSample();
        m_debugCurrentPositionOffset = sample.Position;
        m_debugCurrentRotationOffset = sample.Rotation;

        if (sample.IsZero)
        {
            return;
        }

        Transform camTransform = brain.OutputCamera != null
            ? brain.OutputCamera.transform
            : brain.transform;

        Vector3 worldPosOffset = camTransform.rotation * sample.Position;
        Quaternion localRotOffset = Quaternion.Euler(sample.Rotation);

        camTransform.position += worldPosOffset;
        camTransform.rotation = camTransform.rotation * localRotOffset;

        s_lastOwner = this;
        s_lastTargetTransform = camTransform;
        s_lastWrittenPosition = camTransform.position;
        s_lastWrittenRotation = camTransform.rotation;
        s_lastAppliedWorldPositionOffset = worldPosOffset;
        s_lastAppliedLocalRotationOffset = localRotOffset;
        s_hasAppliedOffset = true;
        s_lastAppliedFrame = Time.frameCount;
    }

    private CameraShakeSample EvaluateSample()
    {
        CameraShakeSample managerSample = (Application.isPlaying && CameraShakeManager.Instance != null)
            ? CameraShakeManager.Instance.CurrentOutput
            : CameraShakeSample.Zero;

        CameraShakeSample timelineSample = CameraShakeTimelineDriver.CurrentSample;
        return (managerSample + timelineSample) * m_cameraMultiplier;
    }

    private CinemachineBrain ResolveBrain()
    {
        if (m_cachedBrain != null && m_cachedBrain.isActiveAndEnabled)
        {
            return m_cachedBrain;
        }

        Camera mainCam = Camera.main;
        if (mainCam != null && mainCam.TryGetComponent(out CinemachineBrain brain))
        {
            m_cachedBrain = brain;
            return m_cachedBrain;
        }

        m_cachedBrain = FindFirstObjectByType<CinemachineBrain>();
        return m_cachedBrain;
    }

    /// <summary>
    /// 前フレームに Brain 側が上書きしていなかった場合のみオフセットを戻し、揺れの蓄積を防ぎます。
    /// </summary>
    private static void RestorePreviousOffsetIfNeeded()
    {
        if (!s_hasAppliedOffset)
        {
            return;
        }

        if (s_lastTargetTransform != null &&
            (s_lastTargetTransform.position - s_lastWrittenPosition).sqrMagnitude < POSITION_EPSILON_SQR &&
            Quaternion.Angle(s_lastTargetTransform.rotation, s_lastWrittenRotation) < ROTATION_EPSILON_DEG)
        {
            s_lastTargetTransform.position -= s_lastAppliedWorldPositionOffset;
            s_lastTargetTransform.rotation =
                s_lastTargetTransform.rotation * Quaternion.Inverse(s_lastAppliedLocalRotationOffset);
        }

        s_lastOwner = null;
        s_lastTargetTransform = null;
        s_hasAppliedOffset = false;
    }

    /// <summary>
    /// 既存スクリプト互換用の簡易再生メソッドです。
    /// </summary>
    /// <param name="duration">振動時間（秒）。</param>
    /// <param name="magnitude">振動の強さ。</param>
    /// <param name="isOverwrite">既存振動を上書き停止するかどうか。</param>
    public void Shake(float duration, float magnitude, bool isOverwrite = false)
    {
        if (CameraShakeManager.Instance == null || duration <= 0f || magnitude <= 0f)
        {
            return;
        }

        if (isOverwrite)
        {
            CameraShakeManager.Instance.StopAll();
        }

        // 互換用プリセットを初回のみ生成
        if (s_compatPreset == null)
        {
            s_compatPreset = ScriptableObject.CreateInstance<CameraShakePreset>();
            s_compatPreset.hideFlags = HideFlags.HideAndDontSave;
        }

        CameraShakeManager.Instance.Play2D(s_compatPreset, false, magnitude);
    }

    /// <summary>
    /// 既存スクリプト互換用の停止メソッドです。
    /// </summary>
    public void StopShake()
    {
        CameraShakeTimelineDriver.Reset();
        CameraShakeManager.Instance?.StopAll();
    }
}