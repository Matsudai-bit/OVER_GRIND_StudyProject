// RopeLengthConstraint.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>
/// ボス側から利用する幾何学的な到達距離制約です。
/// TransformやRigidbodyを直接変更しません。
/// </summary>
public static class RopeLengthConstraint
{
    // 浮動小数点誤差の許容距離（m）
    private const float DISTANCE_TOLERANCE = 0.0001f;

    /// <summary>自然長と許容伸長率から最大接続点間距離を求めます。</summary>
    /// <param name="restLength">自然長。</param>
    /// <param name="maxStretchRatio">許容伸長率（0.05 = 5%）。</param>
    /// <returns>最大接続点間距離。</returns>
    public static float GetMaxDistance(float restLength, float maxStretchRatio)
    {
        return Mathf.Max(0f, restLength) * (1f + Mathf.Max(0f, maxStretchRatio));
    }

    /// <summary>指定した接続点に到達できるか判定します。</summary>
    /// <param name="anchor">アンカーのワールド座標。</param>
    /// <param name="attachment">目標接続点のワールド座標。</param>
    /// <param name="maxDistance">最大接続点間距離。</param>
    /// <returns>true：距離制約内。false：距離制約外。</returns>
    public static bool IsReachable(Vector3 anchor, Vector3 attachment, float maxDistance)
    {
        float limit = Mathf.Max(0f, maxDistance) + DISTANCE_TOLERANCE;
        return (attachment - anchor).sqrMagnitude <= limit * limit;
    }

    /// <summary>目標接続点を最大距離の球内に制限します。</summary>
    /// <param name="anchor">アンカーのワールド座標。</param>
    /// <param name="attachment">目標接続点のワールド座標。</param>
    /// <param name="maxDistance">最大接続点間距離。</param>
    /// <returns>補正後の接続点。</returns>
    public static Vector3 ConstrainAttachmentPosition(Vector3 anchor, Vector3 attachment, float maxDistance)
    {
        return anchor + Vector3.ClampMagnitude(attachment - anchor, Mathf.Max(0f, maxDistance));
    }

    /// <summary>予測した接続点の補正量を目標ルート座標へ反映します。</summary>
    /// <param name="anchor">アンカーのワールド座標。</param>
    /// <param name="targetRootPosition">補正前の目標ルート座標。</param>
    /// <param name="targetAttachmentPosition">目標回転・アニメ姿勢を含む接続点の予測座標。</param>
    /// <param name="maxDistance">最大接続点間距離。</param>
    /// <returns>補正後のルート座標。</returns>
    public static Vector3 ConstrainRootPosition(Vector3 anchor, Vector3 targetRootPosition,
        Vector3 targetAttachmentPosition, float maxDistance)
    {
        Vector3 constrained = ConstrainAttachmentPosition(anchor, targetAttachmentPosition, maxDistance);
        return targetRootPosition + constrained - targetAttachmentPosition;
    }
}
