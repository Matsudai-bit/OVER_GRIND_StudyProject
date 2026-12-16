#if UNITY_EDITOR
using UnityEngine;

/// <summary>
/// ハイトマップデータから 2D 編集画面用のプレビューテクスチャを生成するクラス。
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
    /// 指定されたハイトマップデータと表示モードで 2D プレビューテクスチャを更新します。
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

        Vector3 lightDir = new Vector3(-0.6f, 0.7f, 0.5f).normalized;

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float h = data.GetHeight(x, y);
                Color color;

                switch (viewMode)
                {
                    case SandViewMode.VIEW_GRAYSCALE:
                        color = new Color(h, h, h, 1f);
                        break;

                    case SandViewMode.VIEW_HEATMAP_CONTOUR:
                        color = EvaluateHeatmapWithContour(h);
                        break;

                    case SandViewMode.VIEW_SHADED:
                    default:
                        color = EvaluateShadedColor(data, x, y, h, lightDir);
                        break;
                }

                m_pixels[y * res + x] = color;
            }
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
            Object.DestroyImmediate(m_texture);
            m_texture = null;
        }

        m_pixels = null;
    }

    /// <summary>
    /// 擬似ライティングを加味した砂色シェーディングカラーを算出します。
    /// </summary>
    private static Color EvaluateShadedColor(SandHeightmapCanvasData data, int x, int y, float h, Vector3 lightDir)
    {
        if (h <= ZERO_HEIGHT_THRESHOLD)
        {
            return new Color(0.14f, 0.15f, 0.17f, 1f);
        }

        float dhdx = (data.GetHeight(x + 1, y) - data.GetHeight(x - 1, y)) * 12f;
        float dhdy = (data.GetHeight(x, y + 1) - data.GetHeight(x, y - 1)) * 12f;
        Vector3 normal = new Vector3(-dhdx, 1f, -dhdy).normalized;

        float ndotl = Mathf.Clamp01(Vector3.Dot(normal, lightDir));
        float lit = 0.35f + ndotl * 0.65f;

        Color lowSand = new Color(0.55f, 0.45f, 0.30f, 1f);
        Color highSand = new Color(0.95f, 0.85f, 0.62f, 1f);
        Color baseColor = Color.Lerp(lowSand, highSand, h);

        return new Color(baseColor.r * lit, baseColor.g * lit, baseColor.b * lit, 1f);
    }

    /// <summary>
    /// 高さをヒートマップ色と等高線へ変換します。
    /// </summary>
    private static Color EvaluateHeatmapWithContour(float h)
    {
        if (h <= ZERO_HEIGHT_THRESHOLD)
        {
            return new Color(0.08f, 0.09f, 0.12f, 1f);
        }

        Color color;
        if (h < 0.25f)
        {
            color = Color.Lerp(new Color(0.12f, 0.25f, 0.65f), new Color(0.15f, 0.68f, 0.55f), h / 0.25f);
        }
        else if (h < 0.5f)
        {
            color = Color.Lerp(new Color(0.15f, 0.68f, 0.55f), new Color(0.75f, 0.85f, 0.22f), (h - 0.25f) / 0.25f);
        }
        else if (h < 0.75f)
        {
            color = Color.Lerp(new Color(0.75f, 0.85f, 0.22f), new Color(0.95f, 0.42f, 0.15f), (h - 0.5f) / 0.25f);
        }
        else
        {
            color = Color.Lerp(new Color(0.95f, 0.42f, 0.15f), Color.white, (h - 0.75f) / 0.25f);
        }

        float mod = h % CONTOUR_INTERVAL;
        if (mod < CONTOUR_THICKNESS || mod > CONTOUR_INTERVAL - CONTOUR_THICKNESS)
        {
            color *= 0.6f;
        }

        color.a = 1f;
        return color;
    }
}
#endif