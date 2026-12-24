using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// CinemachineCamera の出力結果にカメラシェイクのオフセットを加算する拡張コンポーネントです。
/// </summary>
[AddComponentMenu("Cinemachine/Extensions/Cinemachine Camera Shake Extension")]
[ExecuteAlways]
[DisallowMultipleComponent]
public class CinemachineCameraShakeExtension : CinemachineExtension
{
    /// <summary>
    /// オフセットを無視する微小値のしきい値（2乗値）。
    /// </summary>
    private const float ZERO_SQR_THRESHOLD = 0.000001f;

    /// <summary>
    /// カメラローカル空間における現在の位置オフセット。
    /// </summary>
    private Vector3 m_localPositionOffset;

    /// <summary>
    /// カメラローカル空間における現在の回転オフセット（オイラー角）。
    /// </summary>
    private Vector3 m_localRotationOffset;

    /// <summary>
    /// 適用するカメラシェイクのオフセットを設定します。
    /// </summary>
    /// <param name="localPositionOffset">ローカル空間の位置オフセット。</param>
    /// <param name="localRotationOffset">ローカル空間の回転オフセット（度）。</param>
    public void SetShakeOffset(Vector3 localPositionOffset, Vector3 localRotationOffset)
    {
        m_localPositionOffset = localPositionOffset;
        m_localRotationOffset = localRotationOffset;
    }

    /// <summary>
    /// カメラシェイクのオフセットをリセットします。
    /// </summary>
    public void ResetShake()
    {
        m_localPositionOffset = Vector3.zero;
        m_localRotationOffset = Vector3.zero;
    }

    /// <summary>
    /// 無効化時にシェイクオフセットを初期化します。
    /// </summary>
    private void OnDisable()
    {
        ResetShake();
    }

    /// <summary>
    /// Cinemachine パイプラインの Noise ステージ後に揺れを加算します。
    /// </summary>
    /// <param name="vcam">処理対象の仮想カメラ。</param>
    /// <param name="stage">現在のパイプラインステージ。</param>
    /// <param name="state">変更対象のカメラ状態。</param>
    /// <param name="deltaTime">経過時間。</param>
    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        // Noise ステージかつ自身を所有するカメラのみ処理する
        if (stage != CinemachineCore.Stage.Noise)
        {
            return;
        }

        if (vcam != ComponentOwner)
        {
            return;
        }

        // 位置オフセットが有効な場合のみカメラの向き基準で加算する
        if (m_localPositionOffset.sqrMagnitude > ZERO_SQR_THRESHOLD)
        {
            Quaternion currentOrientation = state.GetCorrectedOrientation();
            state.PositionCorrection += currentOrientation * m_localPositionOffset;
        }

        // 回転オフセットが有効な場合のみローカル回転として合成する
        if (m_localRotationOffset.sqrMagnitude > ZERO_SQR_THRESHOLD)
        {
            state.OrientationCorrection *= Quaternion.Euler(m_localRotationOffset);
        }
    }
}