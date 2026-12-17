// SwingMovementPlan.cs
// Unity 6.3 / 既存RopeSwingTrajectoryを利用するルート姿勢の計算
using UnityEngine;

/// <summary>1回の振り子移動の軌道を保持し、ルート姿勢を計算します。Transformは変更しません。</summary>
public sealed class SwingMovementPlan
{
    // Clip全体の移動設定
    private readonly SwingMovementParameterAsset m_parameters;
    // 振り子軌道
    private readonly RopeSwingTrajectory m_trajectory;
    // 開始・終了姿勢
    private readonly Pose m_start;
    private readonly Pose m_destination;
    // ルート回転基準で表したSwingPivotのオフセット（ワールド長）
    private readonly Vector3 m_pivotOffset;

    private SwingMovementPlan(SwingMovementParameterAsset parameters, RopeSwingTrajectory trajectory,
        Pose start, Pose destination, Vector3 pivotOffset)
    {
        m_parameters = parameters;
        m_trajectory = trajectory;
        m_start = start;
        m_destination = destination;
        m_pivotOffset = pivotOffset;
    }

    /// <summary>固定アンカーと着地ルート姿勢から移動計画を作成します。</summary>
    /// <param name="parameters">同期する設定アセット。</param>
    /// <param name="anchor">アンカーの世界座標。</param>
    /// <param name="start">開始ルート姿勢。</param>
    /// <param name="destination">着地ルート姿勢。</param>
    /// <param name="startPivot">開始時のSwingPivot世界座標。</param>
    /// <param name="maxDistance">最大接続点間距離。</param>
    /// <param name="preferredAxis">退化時の回転軸候補。</param>
    /// <param name="plan">生成した計画。</param>
    /// <returns>true：生成成功。false：設定不備または到達不能。</returns>
    public static bool TryCreate(SwingMovementParameterAsset parameters, Vector3 anchor, Pose start,
        Pose destination, Vector3 startPivot, float maxDistance, Vector3 preferredAxis, out SwingMovementPlan plan)
    {
        plan = null;
        if (parameters == null || !parameters.TryValidate(out _)) return false;
        // ルートの固定オフセットを開始姿勢から求める。回転と移動を別々に計算する。
        Vector3 offset = Quaternion.Inverse(start.rotation) * (startPivot - start.position);
        Vector3 targetPivot = destination.position + destination.rotation * offset;
        if (!RopeSwingTrajectory.TryCreate(anchor, startPivot, targetPivot, maxDistance,
            preferredAxis, out RopeSwingTrajectory trajectory)) return false;
        plan = new SwingMovementPlan(parameters, trajectory, start, destination, offset);
        return true;
    }

    /// <summary>Clip全体の正規化時間に対応する目標ルート姿勢を計算します。</summary>
    /// <param name="normalizedTime">Clip開始0、終了1。</param>
    /// <returns>目標ルートの世界姿勢。</returns>
    public Pose Evaluate(float normalizedTime)
    {
        float t = Mathf.Clamp01(normalizedTime);
        if (t <= 0f) return m_start;
        if (t >= 1f) return m_destination;
        Vector3 pivot = EvaluatePivot(t);
        Quaternion rotation = Quaternion.Slerp(m_start.rotation, m_destination.rotation,
            m_parameters.RotationCurve.Evaluate(t));
        return new Pose(pivot - rotation * m_pivotOffset, rotation);
    }

    /// <summary>計算用SwingPivotの世界座標を取得します。</summary>
    /// <param name="normalizedTime">Clip全体の進行率。</param>
    /// <returns>SwingPivotの目標座標。</returns>
    public Vector3 EvaluatePivot(float normalizedTime)
    {
        return m_trajectory.Evaluate(normalizedTime, m_parameters.SwingCurve, m_parameters.RadiusCurve);
    }
}
