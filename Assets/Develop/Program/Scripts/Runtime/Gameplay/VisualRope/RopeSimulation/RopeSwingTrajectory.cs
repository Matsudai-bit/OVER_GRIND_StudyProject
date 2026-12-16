// RopeSwingTrajectory.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>
/// アンカー基準の角度・半径を補間して接続点の移動軌道を生成します。
/// XPBDやボスのTransformには依存せず、位置を書き換えません。
/// </summary>
public sealed class RopeSwingTrajectory
{
    // 回転軸の退化判定
    private const float EPSILON = 0.000001f;
    // 生成時のアンカー・開始・目的座標（ワールド）
    private readonly Vector3 m_anchor;
    private readonly Vector3 m_start;
    private readonly Vector3 m_target;
    // 回転軸・開始方向・必要角度・半径
    private readonly Vector3 m_axis;
    private readonly Vector3 m_startDirection;
    private readonly float m_angle;
    private readonly float m_startRadius;
    private readonly float m_targetRadius;

    private RopeSwingTrajectory(Vector3 anchor, Vector3 start, Vector3 target, Vector3 axis,
        Vector3 startDirection, float angle, float startRadius, float targetRadius)
    {
        m_anchor = anchor;
        m_start = start;
        m_target = target;
        m_axis = axis;
        m_startDirection = startDirection;
        m_angle = angle;
        m_startRadius = startRadius;
        m_targetRadius = targetRadius;
    }

    /// <summary>固定アンカーと到達可能な2点から、最短円弧方向の軌道を生成します。</summary>
    /// <param name="anchor">アンカー位置。</param>
    /// <param name="start">開始時の接続点。</param>
    /// <param name="target">目的地における接続点。</param>
    /// <param name="maxDistance">最大接続点間距離。</param>
    /// <param name="preferredAxis">正反対または同方向の場合に使用する回転軸候補。</param>
    /// <param name="trajectory">生成した軌道。</param>
    /// <returns>true：生成成功。false：到達不能または方向を定義できない。</returns>
    public static bool TryCreate(Vector3 anchor, Vector3 start, Vector3 target, float maxDistance,
        Vector3 preferredAxis, out RopeSwingTrajectory trajectory)
    {
        trajectory = null;
        if (!RopeLengthConstraint.IsReachable(anchor, start, maxDistance) ||
            !RopeLengthConstraint.IsReachable(anchor, target, maxDistance)) return false;
        Vector3 startOffset = start - anchor;
        Vector3 targetOffset = target - anchor;
        float startRadius = startOffset.magnitude;
        float targetRadius = targetOffset.magnitude;
        if (startRadius <= EPSILON || targetRadius <= EPSILON) return false;
        Vector3 startDirection = startOffset / startRadius;
        Vector3 targetDirection = targetOffset / targetRadius;
        Vector3 cross = Vector3.Cross(startDirection, targetDirection);
        float dot = Mathf.Clamp(Vector3.Dot(startDirection, targetDirection), -1f, 1f);
        float angle = Mathf.Atan2(cross.magnitude, dot) * Mathf.Rad2Deg;
        Vector3 axis;
        if (cross.sqrMagnitude > EPSILON * EPSILON)
        {
            axis = cross / cross.magnitude;
        }
        else
        {
            // 180度近傍では回転平面が一意でないため外部の指定を優先する。
            axis = Vector3.ProjectOnPlane(preferredAxis, startDirection);
            if (axis.sqrMagnitude <= EPSILON * EPSILON)
                axis = Vector3.ProjectOnPlane(Vector3.up, startDirection);
            if (axis.sqrMagnitude <= EPSILON * EPSILON)
                axis = Vector3.ProjectOnPlane(Vector3.right, startDirection);
            axis.Normalize();
        }
        trajectory = new RopeSwingTrajectory(anchor, start, target, axis, startDirection,
            angle, startRadius, targetRadius);
        return true;
    }

    /// <summary>正規化時間から接続点の目標座標を求めます。</summary>
    /// <param name="normalizedTime">0～1の移動時間。</param>
    /// <param name="angleCurve">角度の進行率。負の値で振りかぶりを表現できます。</param>
    /// <param name="radiusCurve">半径の進行率。0～1に制限します。</param>
    /// <returns>目標接続点のワールド座標。</returns>
    public Vector3 Evaluate(float normalizedTime, AnimationCurve angleCurve, AnimationCurve radiusCurve)
    {
        float t = Mathf.Clamp01(normalizedTime);
        if (t <= 0f) return m_start;
        if (t >= 1f) return m_target;
        float angleProgress = angleCurve != null ? angleCurve.Evaluate(t) : t;
        float radiusProgress = radiusCurve != null ? radiusCurve.Evaluate(t) : t;
        Vector3 direction = Quaternion.AngleAxis(m_angle * angleProgress, m_axis) * m_startDirection;
        float radius = Mathf.Lerp(m_startRadius, m_targetRadius, radiusProgress);
        return m_anchor + direction * radius;
    }

    /// <summary>カーブで生成した軌道の長さをサンプリングして近似します。</summary>
    /// <param name="angleCurve">角度の進行率。</param>
    /// <param name="radiusCurve">半径の進行率。</param>
    /// <param name="sampleCount">サンプル区間数。</param>
    /// <returns>近似軌道長（m）。</returns>
    public float EstimateLength(AnimationCurve angleCurve, AnimationCurve radiusCurve, int sampleCount = 64)
    {
        int count = Mathf.Clamp(sampleCount, 2, 1024);
        Vector3 previous = m_start;
        float length = 0f;
        for (int i = 1; i <= count; i++)
        {
            Vector3 current = Evaluate((float)i / count, angleCurve, radiusCurve);
            length += Vector3.Distance(previous, current);
            previous = current;
        }
        return length;
    }
}
