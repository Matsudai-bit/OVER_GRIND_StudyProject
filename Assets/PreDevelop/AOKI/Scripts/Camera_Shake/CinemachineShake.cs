using UnityEngine;
using Unity.Cinemachine;
using CameraShakeSystem;

/// <summary>
/// CameraShakeManager および Timeline の出力を Cinemachine カメラへ適用する拡張コンポーネントです。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("Cinemachine/Extensions/Cinemachine Shake")]
public sealed class CinemachineShake : CinemachineExtension
{
    /// <summary>互換再生用のフォールバックプリセット。</summary>
    private static CameraShakePreset s_compatPreset;

    [Header("このカメラでの個別倍率")]
    [Tooltip("この仮想カメラに適用する振動の個別倍率。")]
    [SerializeField, Range(0f, 2f)] private float m_cameraMultiplier = 1f;

    [Header("動作確認用（読み取り専用）")]
    [Tooltip("現在フレームに適用中の位置オフセット。")]
    [SerializeField] private Vector3 m_debugCurrentPositionOffset;

    [Tooltip("現在フレームに適用中の回転オフセット。")]
    [SerializeField] private Vector3 m_debugCurrentRotationOffset;

    /// <summary>
    /// Cinemachine のパイプライン最終ステージ後に呼ばれ、他のカメラ制御の後に振動を適用します。
    /// </summary>
    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || m_cameraMultiplier <= 0f)
        {
            return;
        }

        // マネージャ出力と Timeline 出力を取得して合算
        CameraShakeSample managerSample = (Application.isPlaying && CameraShakeManager.Instance != null)
            ? CameraShakeManager.Instance.CurrentOutput
            : CameraShakeSample.Zero;

        CameraShakeSample timelineSample = CameraShakeTimelineDriver.CurrentSample;

        CameraShakeSample sample = (managerSample + timelineSample) * m_cameraMultiplier;
        m_debugCurrentPositionOffset = sample.Position;
        m_debugCurrentRotationOffset = sample.Rotation;

        if (sample.IsZero)
        {
            return;
        }

        // カメラのローカル向き基準で位置・回転補正を加算
        Quaternion currentOrientation = state.RawOrientation * state.OrientationCorrection;
        state.PositionCorrection += currentOrientation * sample.Position;
        state.OrientationCorrection *= Quaternion.Euler(sample.Rotation);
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