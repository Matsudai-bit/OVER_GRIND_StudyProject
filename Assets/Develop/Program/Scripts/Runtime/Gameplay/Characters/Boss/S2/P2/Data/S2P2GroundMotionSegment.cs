using System;
using MotionCurves;
using UnityEngine;

/// <summary>1クリップ分の再生と開始姿勢基準の物理変位設定。</summary>
[Serializable]
public sealed class S2P2GroundMotionSegment
{
    // 再生するAnimator Stateのフルパス。
    [SerializeField, Tooltip("Animator Stateのフルパス（例: Base Layer.Turn_L_Start）")]
    private string m_statePath;
    // 区間の基準再生倍率。
    [SerializeField, Min(0.01f), Tooltip("アニメーション速度倍率")]
    private float m_speed = 1f;
    // 区間で使用する移動・回転カーブ。
    [SerializeField, Tooltip("位置XYZ・回転XYZ曲線。静止クリップのみ省略可")]
    private MotionCurveAsset m_curve;
    // 開始姿勢からの移動差分。
    [SerializeField, Tooltip("開始時ローカル座標の移動量（m）")]
    private Vector3 m_translation;
    // 開始姿勢からの回転差分（度）。
    [SerializeField, Tooltip("開始時ローカル回転量（度）")]
    private Vector3 m_euler;
    // 移動3軸の振幅倍率。
    [SerializeField] private Vector3 m_positionExcursionScale = Vector3.one;
    // 回転3軸の振幅倍率。
    [SerializeField] private Vector3 m_rotationExcursionScale = Vector3.one;

    /// <summary>再生するAnimator Stateのフルパス。</summary>
    public string StatePath => m_statePath;
    /// <summary>区間の基準再生速度倍率。</summary>
    public float Speed => m_speed;
    /// <summary>アニメーションに同期する移動・回転カーブ。</summary>
    public MotionCurveAsset Curve => m_curve;
    /// <summary>開始姿勢を基準とした移動差分。</summary>
    public Vector3 Translation => m_translation;
    /// <summary>開始姿勢を基準とした回転差分（度）。</summary>
    public Vector3 Euler => m_euler;
    /// <summary>各軸の移動カーブの振幅倍率。</summary>
    public Vector3 PositionExcursionScale => m_positionExcursionScale;
    /// <summary>各軸の回転カーブの振幅倍率。</summary>
    public Vector3 RotationExcursionScale => m_rotationExcursionScale;

    /// <summary>指定した回転量を含む再生設定を検証します。</summary>
    /// <param name="euler">開始姿勢基準の回転差分（度）。</param>
    /// <param name="requireCurve">MotionCurveの登録を必須とするか。</param>
    /// <param name="error">設定不備の詳細を返す出力先。</param>
    /// <returns>true：区間の設定が有効です。false：必須設定が不足しているか数値が不正です。</returns>
    public bool TryValidate(Vector3 euler, bool requireCurve, out string error)
    {
        error = "Stateパス・速度・変位を確認してください。";

        // 必要な参照と処理条件を確認します。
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

        // 処理結果を呼び出し元へ返します。
        return true;
    }
}
