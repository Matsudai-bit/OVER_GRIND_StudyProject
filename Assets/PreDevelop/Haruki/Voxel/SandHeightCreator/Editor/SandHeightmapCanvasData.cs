#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// エディタツール用のハイトマップデータ管理、ブラシ編集、形状加工、および Undo/Redo を担当するクラス。
/// </summary>
public class SandHeightmapCanvasData
{
    /// <summary>
    /// 使用するブラシツールの種類。
    /// </summary>
    public enum SandBrushTool
    {
        /// <summary>砂を盛る。</summary>
        TOOL_RAISE,
        /// <summary>砂を削る。</summary>
        TOOL_LOWER,
        /// <summary>斜面を滑らかにする。</summary>
        TOOL_SMOOTH,
        /// <summary>指定した高さへ平坦化する。</summary>
        TOOL_FLATTEN,
        /// <summary>ブラシ範囲内を安息角で自然に崩す。</summary>
        TOOL_SETTLE,
        /// <summary>クリック位置の高さを取得する。</summary>
        TOOL_EYEDROPPER
    }

    /// <summary>
    /// ブラシの対称描画モード。
    /// </summary>
    public enum SandSymmetryMode
    {
        /// <summary>対称なし。</summary>
        SYMMETRY_NONE,
        /// <summary>左右対称（X軸反転）。</summary>
        SYMMETRY_X,
        /// <summary>上下対称（Z軸反転）。</summary>
        SYMMETRY_Z,
        /// <summary>4方向対称（X・Z軸反転）。</summary>
        SYMMETRY_QUAD
    }

    // ---- 定数 ----
    private const int MIN_RESOLUTION = 32;                    // 最小解像度
    private const int MAX_RESOLUTION = 512;                   // 最大解像度
    private const int MAX_UNDO_STEPS = 30;                    // Undo履歴の最大保持数
    private const float SETTLE_TRANSFER_RATE = 0.12f;         // 安息角崩し1ステップの移動割合
    private const float DIAGONAL_FACTOR = 1.41421356f;        // 斜め方向の距離倍率（√2）
    private const float MIN_EXCESS_HEIGHT = 1e-4f;            // 崩し判定の最小超過高さ
    private const float CONE_SMOOTH_OFFSET = 0.0025f;         // 円錐先端を丸めるオフセット
    private const float CONE_PROFILE_SCALE = 0.95f;           // 円錐正規化係数

    // 8近傍オフセット
    private static readonly int[] NEIGHBOR_X = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] NEIGHBOR_Y = { 0, 0, 1, -1, 1, -1, 1, -1 };

    // ---- メンバー変数 ----
    private int m_resolution;                                 // 1辺のピクセル解像度
    private float[] m_heights;                                // 正規化高さデータ（0.0〜1.0）
    private float[] m_workBuffer;                             // フィルタ・崩し計算用の作業バッファ
    private readonly List<float[]> m_undoStack = new List<float[]>(); // Undo履歴スタック
    private readonly List<float[]> m_redoStack = new List<float[]>(); // Redo履歴スタック

    /// <summary>現在の解像度（1辺のピクセル数）。</summary>
    public int Resolution => m_resolution;

    /// <summary>Undo が実行可能かどうか。</summary>
    public bool CanUndo => m_undoStack.Count > 0;

    /// <summary>Redo が実行可能かどうか。</summary>
    public bool CanRedo => m_redoStack.Count > 0;

    /// <summary>
    /// 指定された解像度でハイトマップデータを初期化します。
    /// </summary>
    /// <param name="resolution">1辺のピクセル数。</param>
    public SandHeightmapCanvasData(int resolution)
    {
        m_resolution = Mathf.Clamp(resolution, MIN_RESOLUTION, MAX_RESOLUTION);
        m_heights = new float[m_resolution * m_resolution];
        m_workBuffer = new float[m_resolution * m_resolution];
    }

    /// <summary>
    /// 指定ピクセル座標の高さを取得します。
    /// </summary>
    public float GetHeight(int x, int y)
    {
        int cx = Mathf.Clamp(x, 0, m_resolution - 1);
        int cy = Mathf.Clamp(y, 0, m_resolution - 1);
        return m_heights[cy * m_resolution + cx];
    }

    /// <summary>
    /// UV 座標（0〜1）からバイリニア補間した高さを取得します。
    /// </summary>
    public float SampleBilinear(float u, float v)
    {
        float gx = Mathf.Clamp01(u) * (m_resolution - 1);
        float gy = Mathf.Clamp01(v) * (m_resolution - 1);

        int x0 = Mathf.Min((int)gx, m_resolution - 2);
        int y0 = Mathf.Min((int)gy, m_resolution - 2);
        float fx = gx - x0;
        float fy = gy - y0;

        float h00 = m_heights[y0 * m_resolution + x0];
        float h10 = m_heights[y0 * m_resolution + (x0 + 1)];
        float h01 = m_heights[(y0 + 1) * m_resolution + x0];
        float h11 = m_heights[(y0 + 1) * m_resolution + (x0 + 1)];

        return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
    }

    /// <summary>
    /// 現在の形状を保持したまま解像度を変更します。
    /// </summary>
    /// <param name="newResolution">変更後の解像度。</param>
    public void ResizeResolution(int newResolution)
    {
        int clamped = Mathf.Clamp(newResolution, MIN_RESOLUTION, MAX_RESOLUTION);
        if (clamped == m_resolution)
        {
            return;
        }

        float[] resized = new float[clamped * clamped];
        for (int y = 0; y < clamped; y++)
        {
            float v = (float)y / (clamped - 1);
            for (int x = 0; x < clamped; x++)
            {
                float u = (float)x / (clamped - 1);
                resized[y * clamped + x] = SampleBilinear(u, v);
            }
        }

        m_resolution = clamped;
        m_heights = resized;
        m_workBuffer = new float[m_resolution * m_resolution];
        m_undoStack.Clear();
        m_redoStack.Clear();
    }

    /// <summary>
    /// 現在の状態を Undo 履歴へ保存します。
    /// </summary>
    public void RecordUndoSnapshot()
    {
        float[] copy = new float[m_heights.Length];
        Array.Copy(m_heights, copy, m_heights.Length);
        m_undoStack.Add(copy);

        if (m_undoStack.Count > MAX_UNDO_STEPS)
        {
            m_undoStack.RemoveAt(0);
        }

        m_redoStack.Clear();
    }

    /// <summary>
    /// 直前の操作を取り消します。
    /// </summary>
    /// <returns>
    /// true：Undo を実行しました。
    /// false：履歴がありません。
    /// </returns>
    public bool TryUndo()
    {
        if (m_undoStack.Count == 0)
        {
            return false;
        }

        float[] currentCopy = new float[m_heights.Length];
        Array.Copy(m_heights, currentCopy, m_heights.Length);
        m_redoStack.Add(currentCopy);

        int lastIndex = m_undoStack.Count - 1;
        m_heights = m_undoStack[lastIndex];
        m_undoStack.RemoveAt(lastIndex);
        return true;
    }

    /// <summary>
    /// 取り消した操作をやり直します。
    /// </summary>
    /// <returns>
    /// true：Redo を実行しました。
    /// false：やり直し履歴がありません。
    /// </returns>
    public bool TryRedo()
    {
        if (m_redoStack.Count == 0)
        {
            return false;
        }

        float[] currentCopy = new float[m_heights.Length];
        Array.Copy(m_heights, currentCopy, m_heights.Length);
        m_undoStack.Add(currentCopy);

        int lastIndex = m_redoStack.Count - 1;
        m_heights = m_redoStack[lastIndex];
        m_redoStack.RemoveAt(lastIndex);
        return true;
    }

    /// <summary>
    /// 指定 UV 座標に対して、対称設定を含めたブラシ処理を適用します。
    /// </summary>
    public void ApplyBrush(
        Vector2 uv,
        SandBrushTool tool,
        SandSymmetryMode symmetry,
        float radiusUv,
        float strength,
        float hardness,
        float flattenTargetHeight,
        float reposeAngle,
        Vector2 referenceAreaSize,
        float referenceMaxHeight)
    {
        ApplyBrushSingle(uv, tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);

        switch (symmetry)
        {
            case SandSymmetryMode.SYMMETRY_X:
                ApplyBrushSingle(new Vector2(1f - uv.x, uv.y), tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);
                break;
            case SandSymmetryMode.SYMMETRY_Z:
                ApplyBrushSingle(new Vector2(uv.x, 1f - uv.y), tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);
                break;
            case SandSymmetryMode.SYMMETRY_QUAD:
                ApplyBrushSingle(new Vector2(1f - uv.x, uv.y), tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);
                ApplyBrushSingle(new Vector2(uv.x, 1f - uv.y), tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);
                ApplyBrushSingle(new Vector2(1f - uv.x, 1f - uv.y), tool, radiusUv, strength, hardness, flattenTargetHeight, reposeAngle, referenceAreaSize, referenceMaxHeight);
                break;
            case SandSymmetryMode.SYMMETRY_NONE:
            default:
                break;
        }
    }

    /// <summary>
    /// すべての高さを指定値で塗りつぶします。
    /// </summary>
    public void FillAll(float heightValue)
    {
        float clamped = Mathf.Clamp01(heightValue);
        Array.Fill(m_heights, clamped);
    }

    /// <summary>
    /// 円錐形の砂山プリセットを生成します。
    /// </summary>
    public void GenerateConePreset(float peakHeight, float radiusRatio)
    {
        float clampedPeak = Mathf.Clamp01(peakHeight);
        float clampedRadius = Mathf.Clamp(radiusRatio, 0.1f, 0.5f);

        for (int y = 0; y < m_resolution; y++)
        {
            float v = (float)y / (m_resolution - 1) - 0.5f;
            for (int x = 0; x < m_resolution; x++)
            {
                float u = (float)x / (m_resolution - 1) - 0.5f;
                float t = Mathf.Sqrt(u * u + v * v) / clampedRadius;
                float tSmooth = Mathf.Sqrt(t * t + CONE_SMOOTH_OFFSET);
                float profile = Mathf.Max(0f, (1f - tSmooth) / CONE_PROFILE_SCALE);
                m_heights[y * m_resolution + x] = clampedPeak * profile;
            }
        }
    }

    /// <summary>
    /// パーリンノイズを用いて自然な砂丘プリセットを生成します。
    /// </summary>
    public void GenerateDunesPreset(float frequency, float maxHeight, float seed, bool applyEdgeFade)
    {
        float freq = Mathf.Max(0.5f, frequency);
        float heightScale = Mathf.Clamp01(maxHeight);

        for (int y = 0; y < m_resolution; y++)
        {
            float v = (float)y / (m_resolution - 1);
            for (int x = 0; x < m_resolution; x++)
            {
                float u = (float)x / (m_resolution - 1);

                // 3オクターブのノイズにうねりを加えて砂丘らしさを出す
                float n = 0f;
                float amp = 0.55f;
                float f = freq;
                for (int o = 0; o < 3; o++)
                {
                    n += amp * Mathf.PerlinNoise(seed + u * f, seed * 1.37f + v * f);
                    amp *= 0.45f;
                    f *= 2.0f;
                }

                float h = Mathf.Clamp01(n) * heightScale;
                m_heights[y * m_resolution + x] = h;
            }
        }

        if (applyEdgeFade)
        {
            ApplyEdgeFade(0.18f);
        }
    }

    /// <summary>
    /// 全体をガウシアン風のボックス平滑化で滑らかにします。
    /// </summary>
    public void ApplyGlobalSmooth(int iterations)
    {
        int count = Mathf.Max(1, iterations);
        for (int iter = 0; iter < count; iter++)
        {
            Array.Copy(m_heights, m_workBuffer, m_heights.Length);

            for (int y = 1; y < m_resolution - 1; y++)
            {
                for (int x = 1; x < m_resolution - 1; x++)
                {
                    float sum = m_workBuffer[y * m_resolution + x] * 4f
                              + m_workBuffer[y * m_resolution + (x - 1)]
                              + m_workBuffer[y * m_resolution + (x + 1)]
                              + m_workBuffer[(y - 1) * m_resolution + x]
                              + m_workBuffer[(y + 1) * m_resolution + x];
                    m_heights[y * m_resolution + x] = sum * 0.125f;
                }
            }
        }
    }

    /// <summary>
    /// 全体を指定の安息角まで自然に崩します。
    /// </summary>
    public void ApplyGlobalSettle(float reposeAngle, Vector2 referenceAreaSize, float referenceMaxHeight, int iterations)
    {
        float tanAngle = Mathf.Tan(reposeAngle * Mathf.Deg2Rad);
        float safeMaxHeight = Mathf.Max(0.01f, referenceMaxHeight);
        float dx = Mathf.Max(0.01f, referenceAreaSize.x) / (m_resolution - 1);
        float dz = Mathf.Max(0.01f, referenceAreaSize.y) / (m_resolution - 1);

        float maxDiffX = (tanAngle * dx) / safeMaxHeight;
        float maxDiffZ = (tanAngle * dz) / safeMaxHeight;
        float maxDiffDiag = (tanAngle * Mathf.Sqrt(dx * dx + dz * dz)) / safeMaxHeight;

        int steps = Mathf.Max(1, iterations);
        for (int step = 0; step < steps; step++)
        {
            Array.Clear(m_workBuffer, 0, m_workBuffer.Length);
            bool moved = false;

            for (int y = 1; y < m_resolution - 1; y++)
            {
                for (int x = 1; x < m_resolution - 1; x++)
                {
                    int idx = y * m_resolution + x;
                    float h = m_heights[idx];
                    if (h <= 0f)
                    {
                        continue;
                    }

                    for (int i = 0; i < 8; i++)
                    {
                        int nx = x + NEIGHBOR_X[i];
                        int ny = y + NEIGHBOR_Y[i];
                        int nIdx = ny * m_resolution + nx;
                        float maxDiff = (i < 2) ? maxDiffX : (i < 4) ? maxDiffZ : maxDiffDiag;
                        float excess = (h - m_heights[nIdx]) - maxDiff;

                        if (excess > MIN_EXCESS_HEIGHT)
                        {
                            float transfer = excess * SETTLE_TRANSFER_RATE;
                            m_workBuffer[idx] -= transfer;
                            m_workBuffer[nIdx] += transfer;
                            moved = true;
                        }
                    }
                }
            }

            if (!moved)
            {
                break;
            }

            for (int i = 0; i < m_heights.Length; i++)
            {
                m_heights[i] = Mathf.Clamp01(m_heights[i] + m_workBuffer[i]);
            }

            ClearBorderPixels();
        }
    }

    /// <summary>
    /// 外周付近の高さを 0 に向かってなだらかに減衰させます（砂山の縁が切り立つのを防ぐ）。
    /// </summary>
    /// <param name="marginRatio">減衰を掛ける外周幅の割合（0.01〜0.5）。</param>
    public void ApplyEdgeFade(float marginRatio)
    {
        float margin = Mathf.Clamp(marginRatio, 0.01f, 0.5f);

        for (int y = 0; y < m_resolution; y++)
        {
            float v = (float)y / (m_resolution - 1);
            float distY = Mathf.Min(v, 1f - v);
            float maskY = CalculateSmoothStep(0f, margin, distY);

            for (int x = 0; x < m_resolution; x++)
            {
                float u = (float)x / (m_resolution - 1);
                float distX = Mathf.Min(u, 1f - u);
                float maskX = CalculateSmoothStep(0f, margin, distX);

                m_heights[y * m_resolution + x] *= (maskX * maskY);
            }
        }

        ClearBorderPixels();
    }

    /// <summary>
    /// 最大値が 1.0 になるように全体の高さを正規化します。
    /// </summary>
    public void NormalizeHeights()
    {
        float maxVal = 0f;
        for (int i = 0; i < m_heights.Length; i++)
        {
            if (m_heights[i] > maxVal)
            {
                maxVal = m_heights[i];
            }
        }

        if (maxVal <= 1e-5f)
        {
            return;
        }

        float invMax = 1f / maxVal;
        for (int i = 0; i < m_heights.Length; i++)
        {
            m_heights[i] = Mathf.Clamp01(m_heights[i] * invMax);
        }
    }

    /// <summary>
    /// すべてのピクセルの高さを反転します（1.0 - height）。
    /// </summary>
    public void InvertHeights()
    {
        for (int i = 0; i < m_heights.Length; i++)
        {
            m_heights[i] = 1f - m_heights[i];
        }
    }

    /// <summary>
    /// Color32 配列（左下原点）からハイトマップを読み込みます。
    /// </summary>
    public void LoadFromPixels(Color32[] pixels, int width, int height)
    {
        if (pixels == null || width <= 0 || height <= 0)
        {
            return;
        }

        for (int y = 0; y < m_resolution; y++)
        {
            float v = (float)y / (m_resolution - 1);
            int sy = Mathf.Clamp(Mathf.RoundToInt(v * (height - 1)), 0, height - 1);

            for (int x = 0; x < m_resolution; x++)
            {
                float u = (float)x / (m_resolution - 1);
                int sx = Mathf.Clamp(Mathf.RoundToInt(u * (width - 1)), 0, width - 1);

                Color c = pixels[sy * width + sx];
                m_heights[y * m_resolution + x] = Mathf.Clamp01(c.grayscale);
            }
        }
    }

    /// <summary>
    /// 1点に対してブラシ処理を適用します。
    /// </summary>
    private void ApplyBrushSingle(
        Vector2 uv,
        SandBrushTool tool,
        float radiusUv,
        float strength,
        float hardness,
        float flattenTargetHeight,
        float reposeAngle,
        Vector2 referenceAreaSize,
        float referenceMaxHeight)
    {
        float cx = uv.x * (m_resolution - 1);
        float cy = uv.y * (m_resolution - 1);
        float radiusPx = Mathf.Max(1f, radiusUv * (m_resolution - 1));

        int minX = Mathf.Max(0, Mathf.FloorToInt(cx - radiusPx));
        int maxX = Mathf.Min(m_resolution - 1, Mathf.CeilToInt(cx + radiusPx));
        int minY = Mathf.Max(0, Mathf.FloorToInt(cy - radiusPx));
        int maxY = Mathf.Min(m_resolution - 1, Mathf.CeilToInt(cy + radiusPx));

        bool needsSourceCopy = (tool == SandBrushTool.TOOL_SMOOTH || tool == SandBrushTool.TOOL_SETTLE);
        if (needsSourceCopy)
        {
            Array.Copy(m_heights, m_workBuffer, m_heights.Length);
        }

        float tanAngle = Mathf.Tan(reposeAngle * Mathf.Deg2Rad);
        float safeMaxHeight = Mathf.Max(0.01f, referenceMaxHeight);
        float dxStep = Mathf.Max(0.01f, referenceAreaSize.x) / (m_resolution - 1);
        float dzStep = Mathf.Max(0.01f, referenceAreaSize.y) / (m_resolution - 1);
        float maxDiffX = (tanAngle * dxStep) / safeMaxHeight;
        float maxDiffZ = (tanAngle * dzStep) / safeMaxHeight;
        float maxDiffDiag = (tanAngle * Mathf.Sqrt(dxStep * dxStep + dzStep * dzStep)) / safeMaxHeight;

        float hardEdge = Mathf.Clamp(hardness, 0f, 0.99f);

        for (int y = minY; y <= maxY; y++)
        {
            float dy = y - cy;
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - cx;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist > radiusPx)
                {
                    continue;
                }

                float normDist = dist / radiusPx;
                float falloff = 1f - CalculateSmoothStep(hardEdge, 1f, normDist);
                float weight = falloff * strength;
                int idx = y * m_resolution + x;

                switch (tool)
                {
                    case SandBrushTool.TOOL_RAISE:
                        m_heights[idx] = Mathf.Clamp01(m_heights[idx] + weight * 0.08f);
                        break;

                    case SandBrushTool.TOOL_LOWER:
                        m_heights[idx] = Mathf.Clamp01(m_heights[idx] - weight * 0.08f);
                        break;

                    case SandBrushTool.TOOL_FLATTEN:
                        m_heights[idx] = Mathf.Lerp(m_heights[idx], flattenTargetHeight, Mathf.Clamp01(weight * 0.5f));
                        break;

                    case SandBrushTool.TOOL_SMOOTH:
                        if (x > 0 && x < m_resolution - 1 && y > 0 && y < m_resolution - 1)
                        {
                            float avg = (m_workBuffer[idx] * 2f
                                       + m_workBuffer[idx - 1]
                                       + m_workBuffer[idx + 1]
                                       + m_workBuffer[idx - m_resolution]
                                       + m_workBuffer[idx + m_resolution]) / 6f;
                            m_heights[idx] = Mathf.Lerp(m_heights[idx], avg, Mathf.Clamp01(weight));
                        }
                        break;

                    case SandBrushTool.TOOL_SETTLE:
                        if (x > 0 && x < m_resolution - 1 && y > 0 && y < m_resolution - 1)
                        {
                            float h = m_workBuffer[idx];
                            float deltaSum = 0f;
                            for (int i = 0; i < 8; i++)
                            {
                                int nIdx = (y + NEIGHBOR_Y[i]) * m_resolution + (x + NEIGHBOR_X[i]);
                                float maxDiff = (i < 2) ? maxDiffX : (i < 4) ? maxDiffZ : maxDiffDiag;
                                float diff = h - m_workBuffer[nIdx];
                                if (diff > maxDiff)
                                {
                                    deltaSum -= (diff - maxDiff) * SETTLE_TRANSFER_RATE;
                                }
                                else if (-diff > maxDiff)
                                {
                                    deltaSum += (-diff - maxDiff) * SETTLE_TRANSFER_RATE;
                                }
                            }
                            m_heights[idx] = Mathf.Clamp01(m_heights[idx] + deltaSum * Mathf.Clamp01(weight * 2f));
                        }
                        break;
                }
            }
        }
    }

    /// <summary>
    /// 外周1ピクセルを高さ 0 にクリアします。
    /// </summary>
    private void ClearBorderPixels()
    {
        for (int i = 0; i < m_resolution; i++)
        {
            m_heights[i] = 0f;
            m_heights[(m_resolution - 1) * m_resolution + i] = 0f;
            m_heights[i * m_resolution] = 0f;
            m_heights[i * m_resolution + (m_resolution - 1)] = 0f;
        }
    }

    /// <summary>
    /// 0〜1 のエルミート補間を計算します。
    /// </summary>
    private static float CalculateSmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
#endif