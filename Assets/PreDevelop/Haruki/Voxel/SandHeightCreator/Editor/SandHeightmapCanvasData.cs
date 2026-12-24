#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// エディタツール用のハイトマップデータ管理、ブラシ編集、形状加工、および Undo/Redo を担当するクラス。
/// アクティブ矩形追跡と双方向スイープにより、安息角崩しを高速に処理します。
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
    private const float FAST_SETTLE_RATE = 0.38f;             // 双方向スイープ時の砂移動割合（<= 0.5 で安定）
    private const float BRUSH_SETTLE_RATE = 0.18f;            // 崩すブラシ時の砂移動割合
    private const float MIN_EXCESS_HEIGHT = 2e-4f;            // 崩し判定の最小超過高さ
    private const float CONE_SMOOTH_OFFSET = 0.0025f;         // 円錐先端を丸めるオフセット
    private const float CONE_PROFILE_SCALE = 0.95f;           // 円錐正規化係数

    // 8近傍オフセット（0〜1: X軸, 2〜3: Y軸, 4〜7: 斜め）
    private static readonly int[] NEIGHBOR_X = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] NEIGHBOR_Y = { 0, 0, 1, -1, 1, -1, 1, -1 };

    // ---- メンバー変数 ----
    private int m_resolution;                                 // 1辺のピクセル解像度
    private float[] m_heights;                                // 正規化高さデータ（0.0〜1.0）
    private float[] m_workBuffer;                             // スムース・崩しブラシ用の作業バッファ
    private readonly List<float[]> m_undoStack = new List<float[]>(); // Undo履歴スタック
    private readonly List<float[]> m_redoStack = new List<float[]>(); // Redo履歴スタック

    // 安息角崩しの計算を局所化するためのアクティブ矩形
    private bool m_hasSettleRect;
    private int m_settleMinX;
    private int m_settleMaxX;
    private int m_settleMinY;
    private int m_settleMaxY;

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
    /// 高さデータ配列への読み取り専用スパンを取得します（高速描画用）。
    /// </summary>
    public ReadOnlySpan<float> GetHeightsSpan()
    {
        return m_heights;
    }

    /// <summary>
    /// 現在の高さデータ配列を指定配列へコピーします（データ永続化用）。
    /// </summary>
    public void CopyHeightsTo(ref float[] destination)
    {
        if (destination == null || destination.Length != m_heights.Length)
        {
            destination = new float[m_heights.Length];
        }

        Array.Copy(m_heights, destination, m_heights.Length);
    }

    /// <summary>
    /// 保存済みの高さ配列と解像度からキャンバスデータを復元します。
    /// </summary>
    /// <param name="sourceHeights">復元元の高さ配列。</param>
    /// <param name="sourceResolution">復元元の解像度。</param>
    /// <returns>
    /// true：正常に復元しました。
    /// false：配列または解像度が不正です。
    /// </returns>
    public bool LoadFromHeightArray(float[] sourceHeights, int sourceResolution)
    {
        if (sourceHeights == null || sourceResolution < MIN_RESOLUTION || sourceResolution > MAX_RESOLUTION)
        {
            return false;
        }

        if (sourceHeights.Length != sourceResolution * sourceResolution)
        {
            return false;
        }

        m_resolution = sourceResolution;
        m_heights = new float[sourceHeights.Length];
        Array.Copy(sourceHeights, m_heights, sourceHeights.Length);
        m_workBuffer = new float[sourceHeights.Length];

        m_undoStack.Clear();
        m_redoStack.Clear();
        MarkAllDirtyForSettle();
        return true;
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

        int row0 = y0 * m_resolution;
        int row1 = row0 + m_resolution;
        float h00 = m_heights[row0 + x0];
        float h10 = m_heights[row0 + x0 + 1];
        float h01 = m_heights[row1 + x0];
        float h11 = m_heights[row1 + x0 + 1];

        return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
    }

    /// <summary>
    /// 全体領域を安息角崩しの再計算対象としてマークします。
    /// </summary>
    public void MarkAllDirtyForSettle()
    {
        m_hasSettleRect = true;
        m_settleMinX = 1;
        m_settleMaxX = m_resolution - 2;
        m_settleMinY = 1;
        m_settleMaxY = m_resolution - 2;
    }

    /// <summary>
    /// 現在の形状を保持したまま解像度を変更します。
    /// </summary>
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
        MarkAllDirtyForSettle();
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
        MarkAllDirtyForSettle();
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
        MarkAllDirtyForSettle();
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
        m_hasSettleRect = false;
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

        MarkAllDirtyForSettle();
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

                float n = 0f;
                float amp = 0.55f;
                float f = freq;
                for (int o = 0; o < 3; o++)
                {
                    n += amp * Mathf.PerlinNoise(seed + u * f, seed * 1.37f + v * f);
                    amp *= 0.45f;
                    f *= 2.0f;
                }

                m_heights[y * m_resolution + x] = Mathf.Clamp01(n) * heightScale;
            }
        }

        if (applyEdgeFade)
        {
            ApplyEdgeFade(0.18f);
        }

        MarkAllDirtyForSettle();
    }

    /// <summary>
    /// 全体を平滑化して滑らかにします。
    /// </summary>
    public void ApplyGlobalSmooth(int iterations)
    {
        int count = Mathf.Max(1, iterations);
        for (int iter = 0; iter < count; iter++)
        {
            Array.Copy(m_heights, m_workBuffer, m_heights.Length);

            for (int y = 1; y < m_resolution - 1; y++)
            {
                int row = y * m_resolution;
                for (int x = 1; x < m_resolution - 1; x++)
                {
                    int idx = row + x;
                    float sum = m_workBuffer[idx] * 4f
                              + m_workBuffer[idx - 1]
                              + m_workBuffer[idx + 1]
                              + m_workBuffer[idx - m_resolution]
                              + m_workBuffer[idx + m_resolution];
                    m_heights[idx] = sum * 0.125f;
                }
            }
        }

        MarkAllDirtyForSettle();
    }

    /// <summary>
    /// 双方向インプレーススイープとアクティブ矩形限定により高速に砂を安息角まで崩します。
    /// </summary>
    /// <returns>
    /// true：1箇所以上の砂が崩れて移動しました。
    /// false：すべての斜面がすでに安息角以内に安定しています。
    /// </returns>
    public bool ApplyFastSettle(
        float reposeAngle,
        Vector2 referenceAreaSize,
        float referenceMaxHeight,
        int sweepPairs,
        bool forceFullScan)
    {
        if (forceFullScan)
        {
            MarkAllDirtyForSettle();
        }

        if (!m_hasSettleRect)
        {
            return false;
        }

        int res = m_resolution;
        float tanAngle = Mathf.Tan(reposeAngle * Mathf.Deg2Rad);
        float safeMaxHeight = Mathf.Max(0.01f, referenceMaxHeight);
        float dx = Mathf.Max(0.01f, referenceAreaSize.x) / (res - 1);
        float dz = Mathf.Max(0.01f, referenceAreaSize.y) / (res - 1);

        float maxDiffX = (tanAngle * dx) / safeMaxHeight;
        float maxDiffZ = (tanAngle * dz) / safeMaxHeight;
        float maxDiffDiag = (tanAngle * Mathf.Sqrt(dx * dx + dz * dz)) / safeMaxHeight;

        bool movedAny = false;
        int pairs = Mathf.Max(1, sweepPairs);

        for (int p = 0; p < pairs; p++)
        {
            if (!m_hasSettleRect)
            {
                break;
            }

            bool movedForward = RunSettlePass(true, maxDiffX, maxDiffZ, maxDiffDiag);
            bool movedBackward = m_hasSettleRect && RunSettlePass(false, maxDiffX, maxDiffZ, maxDiffDiag);

            if (movedForward || movedBackward)
            {
                movedAny = true;
            }
            else
            {
                m_hasSettleRect = false;
                break;
            }
        }

        return movedAny;
    }

    /// <summary>
    /// 外周付近の高さを 0 に向かってなだらかに減衰させます。
    /// </summary>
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
        MarkAllDirtyForSettle();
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

        MarkAllDirtyForSettle();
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

        MarkAllDirtyForSettle();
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

        MarkAllDirtyForSettle();
    }

    // ---- 内部処理 ----
    /// <summary>
    /// 1方向分のインプレース安息角スイープをアクティブ矩形内で実行します。
    /// </summary>
    private bool RunSettlePass(bool forward, float maxDiffX, float maxDiffZ, float maxDiffDiag)
    {
        int res = m_resolution;
        int minX = Mathf.Max(1, m_settleMinX - 1);
        int maxX = Mathf.Min(res - 2, m_settleMaxX + 1);
        int minY = Mathf.Max(1, m_settleMinY - 1);
        int maxY = Mathf.Min(res - 2, m_settleMaxY + 1);

        int yStart = forward ? minY : maxY;
        int yEnd = forward ? maxY + 1 : minY - 1;
        int yStep = forward ? 1 : -1;

        int xStart = forward ? minX : maxX;
        int xEnd = forward ? maxX + 1 : minX - 1;
        int xStep = forward ? 1 : -1;

        bool moved = false;
        int nextMinX = res;
        int nextMaxX = -1;
        int nextMinY = res;
        int nextMaxY = -1;

        for (int y = yStart; y != yEnd; y += yStep)
        {
            int row = y * res;
            for (int x = xStart; x != xEnd; x += xStep)
            {
                int idx = row + x;
                float h = m_heights[idx];
                if (h <= MIN_EXCESS_HEIGHT)
                {
                    continue;
                }

                bool cellMoved = false;

                if (forward)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        cellMoved |= TransferToNeighbor(x, y, i, ref h, maxDiffX, maxDiffZ, maxDiffDiag, ref nextMinX, ref nextMaxX, ref nextMinY, ref nextMaxY);
                    }
                }
                else
                {
                    for (int i = 7; i >= 0; i--)
                    {
                        cellMoved |= TransferToNeighbor(x, y, i, ref h, maxDiffX, maxDiffZ, maxDiffDiag, ref nextMinX, ref nextMaxX, ref nextMinY, ref nextMaxY);
                    }
                }

                if (cellMoved)
                {
                    m_heights[idx] = h;
                    moved = true;
                    if (x < nextMinX) nextMinX = x;
                    if (x > nextMaxX) nextMaxX = x;
                    if (y < nextMinY) nextMinY = y;
                    if (y > nextMaxY) nextMaxY = y;
                }
            }
        }

        if (moved)
        {
            m_settleMinX = Mathf.Clamp(nextMinX, 1, res - 2);
            m_settleMaxX = Mathf.Clamp(nextMaxX, 1, res - 2);
            m_settleMinY = Mathf.Clamp(nextMinY, 1, res - 2);
            m_settleMaxY = Mathf.Clamp(nextMaxY, 1, res - 2);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 指定方向の近傍セルへ安息角超過分の砂を移動します。
    /// </summary>
    private bool TransferToNeighbor(
        int x,
        int y,
        int dirIndex,
        ref float currentHeight,
        float maxDiffX,
        float maxDiffZ,
        float maxDiffDiag,
        ref int nextMinX,
        ref int nextMaxX,
        ref int nextMinY,
        ref int nextMaxY)
    {
        int res = m_resolution;
        int nx = x + NEIGHBOR_X[dirIndex];
        int ny = y + NEIGHBOR_Y[dirIndex];
        int nIdx = ny * res + nx;

        float maxDiff = (dirIndex < 2) ? maxDiffX : (dirIndex < 4) ? maxDiffZ : maxDiffDiag;
        float excess = (currentHeight - m_heights[nIdx]) - maxDiff;

        if (excess <= MIN_EXCESS_HEIGHT)
        {
            return false;
        }

        float transfer = excess * FAST_SETTLE_RATE;
        currentHeight -= transfer;

        if (nx > 0 && nx < res - 1 && ny > 0 && ny < res - 1)
        {
            m_heights[nIdx] += transfer;
            if (nx < nextMinX) nextMinX = nx;
            if (nx > nextMaxX) nextMaxX = nx;
            if (ny < nextMinY) nextMinY = ny;
            if (ny > nextMaxY) nextMaxY = ny;
        }

        return true;
    }

    /// <summary>
    /// 安息角崩しのアクティブ矩形を拡張します。
    /// </summary>
    private void ExpandSettleRect(int minX, int maxX, int minY, int maxY)
    {
        int cMinX = Mathf.Clamp(minX, 1, m_resolution - 2);
        int cMaxX = Mathf.Clamp(maxX, 1, m_resolution - 2);
        int cMinY = Mathf.Clamp(minY, 1, m_resolution - 2);
        int cMaxY = Mathf.Clamp(maxY, 1, m_resolution - 2);

        if (!m_hasSettleRect)
        {
            m_hasSettleRect = true;
            m_settleMinX = cMinX;
            m_settleMaxX = cMaxX;
            m_settleMinY = cMinY;
            m_settleMaxY = cMaxY;
        }
        else
        {
            if (cMinX < m_settleMinX) m_settleMinX = cMinX;
            if (cMaxX > m_settleMaxX) m_settleMaxX = cMaxX;
            if (cMinY < m_settleMinY) m_settleMinY = cMinY;
            if (cMaxY > m_settleMaxY) m_settleMaxY = cMaxY;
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
            int copyMinX = Mathf.Max(0, minX - 1);
            int copyMaxX = Mathf.Min(m_resolution - 1, maxX + 1);
            int copyMinY = Mathf.Max(0, minY - 1);
            int copyMaxY = Mathf.Min(m_resolution - 1, maxY + 1);
            int copyWidth = copyMaxX - copyMinX + 1;

            for (int y = copyMinY; y <= copyMaxY; y++)
            {
                int rowOffset = y * m_resolution + copyMinX;
                Array.Copy(m_heights, rowOffset, m_workBuffer, rowOffset, copyWidth);
            }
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
            int row = y * m_resolution;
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
                int idx = row + x;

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
                                    deltaSum -= (diff - maxDiff) * BRUSH_SETTLE_RATE;
                                }
                                else if (-diff > maxDiff)
                                {
                                    deltaSum += (-diff - maxDiff) * BRUSH_SETTLE_RATE;
                                }
                            }
                            m_heights[idx] = Mathf.Clamp01(m_heights[idx] + deltaSum * Mathf.Clamp01(weight * 2f));
                        }
                        break;
                }
            }
        }

        ExpandSettleRect(minX, maxX, minY, maxY);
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