using System;
using MotionCurves;
using UnityEngine;

/// <summary>1クリップ分の再生と開始姿勢基準の物理変位設定。</summary>
[Serializable]
public sealed class S2P2GroundMotionSegment
{
    [SerializeField, Tooltip("Animator Stateのフルパス（例: Base Layer.Turn_L_Start）")]
    private string m_statePath;
    [SerializeField, Min(0.01f), Tooltip("アニメーション速度倍率")]
    private float m_speed = 1f;
    [SerializeField, Tooltip("位置XYZ・回転XYZ曲線。静止クリップのみ省略可")]
    private MotionCurveAsset m_curve;
    [SerializeField, Tooltip("開始時ローカル座標の移動量（m）")]
    private Vector3 m_translation;
    [SerializeField, Tooltip("開始時ローカル回転量（度）")]
    private Vector3 m_euler;
    [SerializeField] private Vector3 m_positionExcursionScale = Vector3.one;
    [SerializeField] private Vector3 m_rotationExcursionScale = Vector3.one;

    public string StatePath => m_statePath;
    public float Speed => m_speed;
    public MotionCurveAsset Curve => m_curve;
    public Vector3 Translation => m_translation;
    public Vector3 Euler => m_euler;
    public Vector3 PositionExcursionScale => m_positionExcursionScale;
    public Vector3 RotationExcursionScale => m_rotationExcursionScale;

    /// <summary>指定した回転量を含む再生設定を検証します。</summary>
    public bool TryValidate(Vector3 euler, bool requireCurve, out string error)
    {
        error = "Stateパス・速度・変位を確認してください。";
        if (string.IsNullOrWhiteSpace(m_statePath) || !MotionCurveAxis.IsFinite(m_speed) || m_speed <= 0f ||
            !MotionCurveEvaluator.IsFinite(m_translation) || !MotionCurveEvaluator.IsFinite(euler) ||
            !MotionCurveEvaluator.IsFinite(m_positionExcursionScale) ||
            !MotionCurveEvaluator.IsFinite(m_rotationExcursionScale)) return false;
        if (m_curve != null) return m_curve.TryValidate(out error);
        if (requireCurve || m_translation != Vector3.zero || euler != Vector3.zero)
        {
            error = "移動・回転にはMotionCurveAssetが必要です。";
            return false;
        }
        error = string.Empty;
        return true;
    }
}
