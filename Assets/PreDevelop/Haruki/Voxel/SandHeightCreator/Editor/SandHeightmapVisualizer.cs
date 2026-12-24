#if UNITY_EDITOR
using System;
using UnityEngine;

/// <summary>
/// ハイトマップデータから 2D 編集画面用のプレビューテクスチャを高速生成するクラス。
/// </summary>
public class SandHeightmapVisualizer
{
    /// <summary>
    /// 2D キャンバスの視覚化モード。
    /// </summary>
    public enum SandViewMode
    {
        /// <summary>擬似ライティング付き砂色表示（凹凸が見やすい）。</summary>
        VIEW_SHADED,
        /// <summary>グレースケール表示（出力PNGそのまま）。</summary>
        VIEW_GRAYSCALE,
        /// <summary>ヒートマップ＋等高線表示（高さの差が確認しやすい）。</summary>
        VIEW_HEATMAP_CONTOUR
    }

    // ---- 定数 ----
    private const float ZERO_HEIGHT_THRESHOLD = 0.002f;       // 砂なし領域とみなす高さ閾値
    private const float CONTOUR_INTERVAL = 0.1f;              // 等高線の間隔（0.1 = 10%刻み）
    private const float CONTOUR_THICKNESS = 0.012f;           // 等高線の線幅

    // ---- メンバー変数 ----
    private Texture2D m_texture;                              // 2D表示用のテクスチャ
    private Color32[] m_pixels;                               // ピクセル書き込み用バッファ

    /// <summary>描画用の Texture2D。</summary>
    public Texture2D PreviewTexture => m_texture;

    /// <summary>
    /// 指定されたハイトマップデータと表示モードで 2D プレビューテクスチャを高速更新します。
    /// </summary>
    public void UpdateTexture(SandHeightmapCanvasData data, SandViewMode viewMode)
    {
        if (data == null)
        {
            return;
        }

        int res = data.Resolution;
        if (m_texture == null || m_texture.width != res || m_texture.height != res)
        {
            Dispose();
            m_texture = new Texture2D(res, res, TextureFormat.RGBA32, false)
            {
                name = "SandHeightmap_2DPreview",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            m_pixels = new Color32[res * res];
        }

        ReadOnlySpan<float> heights = data.GetHeightsSpan();

        if (viewMode == SandViewMode.VIEW_GRAYSCALE)
        {
            FillGrayscale(heights);
        }
        else if (viewMode == SandViewMode.VIEW_HEATMAP_CONTOUR)
        {
            FillHeatmapContour(heights);
        }
        else
        {
            FillShaded(heights, res);
        }

        m_texture.SetPixels32(m_pixels);
        m_texture.Apply(false);
    }

    /// <summary>
    /// 動的生成したテクスチャリソースを破棄します。
    /// </summary>
    public void Dispose()
    {
        if (m_texture != null)
        {
            UnityEngine.Object.DestroyImmediate(m_texture);
            m_texture = null;
        }

        m_pixels = null;
    }

    /// <summary>
    /// グレースケール表示を書き込みます。
    /// </summary>
    private void FillGrayscale(ReadOnlySpan<float> heights)
    {
        for (int i = 0; i < heights.Length; i++)
        {
            byte v = (byte)(heights[i] * 255f + 0.5f);
            m_pixels[i] = new Color32(v, v, v, 255);
        }
    }

    /// <summary>
    /// 擬似ライティング付き砂色シェーディングを高速に書き込みます。
    /// </summary>
    private void FillShaded(ReadOnlySpan<float> heights, int res)
    {
        Vector3 lightDir = new Vector3(-0.6f, 0.7f, 0.5f).normalized;
        float lx = lightDir.x;
        float ly = lightDir.y;
        float lz = lightDir.z;
        Color32 emptyColor = new Color32(36, 38, 43, 255);
        int maxIdx = res - 1;

        for (int y = 0; y < res; y++)
        {
            int row = y * res;
            int rowDown = (y > 0 ? y - 1 : 0) * res;
            int rowUp = (y < maxIdx ? y + 1 : maxIdx) * res;

            for (int x = 0; x < res; x++)
            {
                int idx = row + x;
                float h = heights[idx];
                if (h <= ZERO_HEIGHT_THRESHOLD)
                {
                    m_pixels[idx] = emptyColor;
                    continue;
                }

                int xm = x > 0 ? x - 1 : 0;
                int xp = x < maxIdx ? x + 1 : maxIdx;

                float nx = -(heights[row + xp] - heights[row + xm]) * 12f;
                float nz = -(heights[rowUp + x] - heights[rowDown + x]) * 12f;
                float invLen = 1f / Mathf.Sqrt(nx * nx + 1f + nz * nz);
                float ndotl = (nx * lx + ly + nz * lz) * invLen;
                if (ndotl < 0f) ndotl = 0f;
                float lit = (0.35f + ndotl * 0.65f) * 255f;

                float r = (0.55f + 0.40f * h) * lit;
                float g = (0.45f + 0.40f * h) * lit;
                float b = (0.30f + 0.32f * h) * lit;

                m_pixels[idx] = new Color32(
                    (byte)(r > 255f ? 255f : r),
                    (byte)(g > 255f ? 255f : g),
                    (byte)(b > 255f ? 255f : b),
                    255
                );
            }
        }
    }

    /// <summary>
    /// ヒートマップ＋等高線表示を書き込みます。
    /// </summary>
    private void FillHeatmapContour(ReadOnlySpan<float> heights)
    {
        Color32 emptyColor = new Color32(20, 23, 31, 255);

        for (int i = 0; i < heights.Length; i++)
        {
            float h = heights[i];
            if (h <= ZERO_HEIGHT_THRESHOLD)
            {
                m_pixels[i] = emptyColor;
                continue;
            }

            Color color;
            if (h < 0.25f)
            {
                color = Color.Lerp(new Color(0.12f, 0.25f, 0.65f), new Color(0.15f, 0.68f, 0.55f), h * 4f);
            }
            else if (h < 0.5f)
            {
                color = Color.Lerp(new Color(0.15f, 0.68f, 0.55f), new Color(0.75f, 0.85f, 0.22f), (h - 0.25f) * 4f);
            }
            else if (h < 0.75f)
            {
                color = Color.Lerp(new Color(0.75f, 0.85f, 0.22f), new Color(0.95f, 0.42f, 0.15f), (h - 0.5f) * 4f);
            }
            else
            {
                color = Color.Lerp(new Color(0.95f, 0.42f, 0.15f), Color.white, (h - 0.75f) * 4f);
            }

            float mod = h % CONTOUR_INTERVAL;
            if (mod < CONTOUR_THICKNESS || mod > CONTOUR_INTERVAL - CONTOUR_THICKNESS)
            {
                color.r *= 0.6f;
                color.g *= 0.6f;
                color.b *= 0.6f;
            }

            m_pixels[i] = new Color32(
                (byte)(color.r * 255f),
                (byte)(color.g * 255f),
                (byte)(color.b * 255f),
                255
            );
        }
    }
}
#endif