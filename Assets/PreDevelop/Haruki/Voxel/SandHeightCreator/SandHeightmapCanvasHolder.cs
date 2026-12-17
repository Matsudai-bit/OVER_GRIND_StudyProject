using System;
using UnityEngine;

/// <summary>
/// 砂山ハイトマップ作成ツールの編集データ（形状・サイズ・各種設定）を
/// シーン上の GameObject に保持するためのデータコンテナコンポーネント。
/// </summary>
[DisallowMultipleComponent]
public class SandHeightmapCanvasHolder : MonoBehaviour
{
    // ---- 定数 ----
    private const int DEFAULT_RESOLUTION = 256;               // デフォルトの解像度
    private const float DEFAULT_SIZE_XZ = 10f;                // デフォルトのXZサイズ(m)
    private const float DEFAULT_MAX_HEIGHT = 3f;              // デフォルトの最大高さ(m)
    private const float DEFAULT_REPOSE_ANGLE = 33f;           // デフォルトの安息角(度)
    private const float DEFAULT_NOISE_FREQUENCY = 3f;         // デフォルトの砂丘ノイズ周波数
    private const float DEFAULT_NOISE_SEED = 12.3f;           // デフォルトの砂丘ノイズシード
    private const float DEFAULT_EDGE_FADE = 0.15f;            // デフォルトの外周フェード幅

    // ---- シリアライズ保存データ ----
    [Header("保存済み設定（ツールから自動更新）")]
    [Tooltip("有効な編集データが保存されているか")]
    [SerializeField] private bool m_hasSavedData;
    [Tooltip("保存されている解像度")]
    [SerializeField] private int m_resolution = DEFAULT_RESOLUTION;
    [Tooltip("シーン上のサイズ X / Z (m)")]
    [SerializeField] private Vector2 m_areaSizeXZ = new Vector2(DEFAULT_SIZE_XZ, DEFAULT_SIZE_XZ);
    [Tooltip("最大高さ (m)")]
    [SerializeField] private float m_maxHeight = DEFAULT_MAX_HEIGHT;
    [Tooltip("安息角 (度)")]
    [SerializeField] private float m_reposeAngle = DEFAULT_REPOSE_ANGLE;
    [Tooltip("常に安息角で自動的に崩すトグル状態")]
    [SerializeField] private bool m_autoSettle;
    [Tooltip("砂丘ノイズ密度")]
    [SerializeField] private float m_noiseFrequency = DEFAULT_NOISE_FREQUENCY;
    [Tooltip("砂丘ノイズシード")]
    [SerializeField] private float m_noiseSeed = DEFAULT_NOISE_SEED;
    [Tooltip("外周フェード幅")]
    [SerializeField] private float m_edgeFadeMargin = DEFAULT_EDGE_FADE;
    [Tooltip("出力ファイル名")]
    [SerializeField] private string m_exportFileName = "SandHeightmap";

    // 大量配列で Inspector 描画が重くならないよう HideInInspector で保持する
    [HideInInspector]
    [SerializeField] private float[] m_heights;               // 正規化高さ配列（0.0〜1.0）

    // ---- 公開プロパティ ----
    /// <summary>有効な編集データが保存されているかどうか。</summary>
    public bool HasSavedData => m_hasSavedData && m_heights != null && m_heights.Length == m_resolution * m_resolution;

    /// <summary>保存されているハイトマップ解像度。</summary>
    public int Resolution => m_resolution;

    /// <summary>保存されている高さデータ配列。</summary>
    public float[] Heights => m_heights;

    /// <summary>保存されているサイズ X / Z (m)。</summary>
    public Vector2 AreaSizeXZ => m_areaSizeXZ;

    /// <summary>保存されている最大高さ (m)。</summary>
    public float MaxHeight => m_maxHeight;

    /// <summary>保存されている安息角 (度)。</summary>
    public float ReposeAngle => m_reposeAngle;

    /// <summary>保存されている自動安息角崩しの有効状態。</summary>
    public bool AutoSettle => m_autoSettle;

    /// <summary>保存されている砂丘ノイズ密度。</summary>
    public float NoiseFrequency => m_noiseFrequency;

    /// <summary>保存されている砂丘ノイズシード。</summary>
    public float NoiseSeed => m_noiseSeed;

    /// <summary>保存されている外周フェード幅。</summary>
    public float EdgeFadeMargin => m_edgeFadeMargin;

    /// <summary>保存されている出力ファイル名。</summary>
    public string ExportFileName => m_exportFileName;

    /// <summary>
    /// ツール上の現在の設定とハイトマップ配列をこのコンポーネントへ保存します。
    /// </summary>
    public void SaveCanvasState(
        int resolution,
        float[] heights,
        Vector2 areaSizeXZ,
        float maxHeight,
        float reposeAngle,
        bool autoSettle,
        float noiseFrequency,
        float noiseSeed,
        float edgeFadeMargin,
        string exportFileName)
    {
        if (heights == null || resolution <= 0 || heights.Length != resolution * resolution)
        {
            return;
        }

        m_resolution = resolution;

        if (m_heights == null || m_heights.Length != heights.Length)
        {
            m_heights = new float[heights.Length];
        }
        Array.Copy(heights, m_heights, heights.Length);

        m_areaSizeXZ = areaSizeXZ;
        m_maxHeight = maxHeight;
        m_reposeAngle = reposeAngle;
        m_autoSettle = autoSettle;
        m_noiseFrequency = noiseFrequency;
        m_noiseSeed = noiseSeed;
        m_edgeFadeMargin = edgeFadeMargin;
        m_exportFileName = string.IsNullOrEmpty(exportFileName) ? "SandHeightmap" : exportFileName;
        m_hasSavedData = true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!m_hasSavedData)
        {
            return;
        }

        // ツールウィンドウを閉じている間も配置サイズを確認できるよう薄い外枠を描画
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.95f, 0.78f, 0.35f, 0.2f);
        Gizmos.DrawWireCube(
            new Vector3(0f, m_maxHeight * 0.5f, 0f),
            new Vector3(Mathf.Max(1f, m_areaSizeXZ.x), Mathf.Max(0.1f, m_maxHeight), Mathf.Max(1f, m_areaSizeXZ.y))
        );
        Gizmos.matrix = Matrix4x4.identity;
    }
#endif
}