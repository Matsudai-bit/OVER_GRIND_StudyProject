using MotionCurves;
using UnityEngine;

/// <summary>P2地上行動で評価した予測姿勢を可視化します。移動可否は変更しません。</summary>
internal static class S2P2GroundPredictionDebug
{
    // Rootの開始・失敗位置を示すマーカーの半径（m）。
    private const float MARKER_RADIUS = 0.4f;
    // 向きを示す線の長さ（m）。
    private const float FORWARD_LENGTH = 1f;

    /// <summary>予測Root経路と任意のFootprint経路を試行ごとに描画します。</summary>
    /// <param name="samples">現在姿勢を先頭に含む予測姿勢。</param>
    /// <param name="firstRejectedIndex">最初に拒否された姿勢番号。-1は全区間通過。</param>
    /// <param name="seconds">表示を継続する秒数。</param>
    /// <param name="footprint">占有範囲。nullの場合はRoot経路のみ表示。</param>
    /// <param name="poseOrigin">予測姿勢の移動基準Transform。</param>
    public static void Draw(Pose[] samples, int firstRejectedIndex, float seconds,
        BossNavMeshFootprint footprint, Transform poseOrigin)
    {
        if (samples == null || samples.Length == 0) return;

        // 各予測姿勢をつなぎ、Footprint底面の頂点も同じ区間色で表示します。
        Vector3[] previousCorners = null;
        for (int i = 0; i < samples.Length; ++i)
        {
            Pose pose = samples[i];
            Color color = GetColor(i, firstRejectedIndex);
            if (i > 0)
            {
                DrawLine(samples[i - 1].position, pose.position, color, seconds);
            }

            // 曲線の開始、終端、最初の失敗位置には向きとマーカーを表示します。
            bool isMarker = i == 0 || i == samples.Length - 1 || i == firstRejectedIndex;
            if (isMarker)
            {
                DrawMarker(pose, i == 0 && firstRejectedIndex != 0 ? Color.cyan : color, seconds);
            }

            // Footprint未設定時もRoot予測線は表示されます。
            if (footprint == null || poseOrigin == null ||
                !MotionCurveEvaluator.IsFinite(pose.position) || !IsFiniteRotation(pose.rotation))
            {
                previousCorners = null;
                continue;
            }

            Vector3[] corners = footprint.GetWorldCorners(poseOrigin, pose.position, pose.rotation);
            if (previousCorners != null && previousCorners.Length == corners.Length)
            {
                for (int j = 0; j < corners.Length; ++j)
                {
                    DrawLine(previousCorners[j], corners[j], color, seconds);
                }
            }

            // すべての姿勢に枠を描くと見づらいため、主要姿勢だけ底面の輪郭を表示します。
            if (isMarker)
            {
                Color outlineColor = i == 0 && firstRejectedIndex != 0 ? Color.cyan : color;
                for (int j = 0; j < corners.Length; ++j)
                {
                    DrawLine(corners[j], corners[(j + 1) % corners.Length], outlineColor, seconds);
                }
            }

            previousCorners = corners;
        }
    }

    // 拒否地点の円を近似する分割数。
    private const int REJECTED_CIRCLE_SEGMENTS = 32;

    /// <summary>拒否された頂点または経路衝突点を赤い円と立ち上がり線で表示します。</summary>
    /// <param name="point">拒否地点。</param>
    /// <param name="radius">現在のFootprint水平許容誤差。</param>
    /// <param name="seconds">表示秒数。</param>
    public static void DrawRejectedPoint(Vector3 point, float radius, float seconds)
    {
        // Rootの失敗マーカーとは別に実際の拒否地点を表示します。
        DrawMarker(new Pose(point, Quaternion.identity), Color.red, seconds);
        DrawLine(point, point + Vector3.up * FORWARD_LENGTH, Color.red, seconds);

        // 水平許容誤差の円を描画します。
        if (radius <= 0f) return;
        Vector3 previous = point + Vector3.right * radius;
        for (int i = 1; i <= REJECTED_CIRCLE_SEGMENTS; ++i)
        {
            float angle = 2f * Mathf.PI * i / REJECTED_CIRCLE_SEGMENTS;
            Vector3 next = point + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            DrawLine(previous, next, Color.red, seconds);
            previous = next;
        }
    }

    /// <summary>予測番号の検証結果に対応する色を取得します。</summary>
    /// <param name="index">表示対象の予測姿勢番号。</param>
    /// <param name="firstRejectedIndex">最初の安全性NGの番号。-1はすべて通過。</param>
    /// <returns>緑：通過、赤：失敗、黄：まだ検証していない経路。</returns>
    private static Color GetColor(int index, int firstRejectedIndex)
    {
        if (firstRejectedIndex < 0 || index < firstRejectedIndex) return Color.green;

        return index == firstRejectedIndex ? Color.red : Color.yellow;
    }

    /// <summary>姿勢の位置と前方向を目印として表示します。</summary>
    /// <param name="pose">表示する予測姿勢。</param>
    /// <param name="color">表示色。</param>
    /// <param name="seconds">表示秒数。</param>
    private static void DrawMarker(Pose pose, Color color, float seconds)
    {
        // 地面上に交差線を描き、旋回時にも向きを確認できるようにします。
        Vector3 diagonalA = new Vector3(MARKER_RADIUS, 0f, MARKER_RADIUS);
        Vector3 diagonalB = new Vector3(MARKER_RADIUS, 0f, -MARKER_RADIUS);
        DrawLine(pose.position - diagonalA, pose.position + diagonalA, color, seconds);
        DrawLine(pose.position - diagonalB, pose.position + diagonalB, color, seconds);

        if (IsFiniteRotation(pose.rotation))
        {
            DrawLine(pose.position, pose.position + pose.rotation * Vector3.forward * FORWARD_LENGTH,
                color, seconds);
        }
    }

    /// <summary>有限座標の予測線を描画します。</summary>
    /// <param name="from">開始ワールド座標。</param>
    /// <param name="to">終了ワールド座標。</param>
    /// <param name="color">表示色。</param>
    /// <param name="seconds">表示秒数。</param>
    private static void DrawLine(Vector3 from, Vector3 to, Color color, float seconds)
    {
        // 巨大なボス本体や床に遮られても予測線を確認できるようにします。
        if (MotionCurveEvaluator.IsFinite(from) && MotionCurveEvaluator.IsFinite(to))
        {
            Debug.DrawLine(from, to, color, seconds, false);
        }
    }

    /// <summary>回転のすべての成分が有限値か確認します。</summary>
    /// <param name="value">確認する回転。</param>
    /// <returns>true：全成分が有限値。false：NaNまたはInfinityを含みます。</returns>
    private static bool IsFiniteRotation(Quaternion value) =>
        MotionCurveEvaluator.IsFinite(new Vector3(value.x, value.y, value.z)) && MotionCurveAxis.IsFinite(value.w);
}
