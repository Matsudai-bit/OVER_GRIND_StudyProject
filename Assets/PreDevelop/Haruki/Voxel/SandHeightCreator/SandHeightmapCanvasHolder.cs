using System;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 砂山ハイトマップ作成ツールの編集データ（形状・サイズ・各種設定）を
/// シーン上の GameObject に保持し、再表示やシーン再読込時にエディタ上でメッシュを自動復元するコンポーネント。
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
    private const int MAX_RESTORE_MESH_RESOLUTION = 128;      // 自動復元時の最大メッシュ解像度
    private const string MANAGED_MESH_NAME = "SandHeightmapCreator_SceneMesh";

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

#if UNITY_EDITOR
    private bool m_restoreQueued;                             // プレビューメッシュ復元の重複予約防止フラグ
#endif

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
    private void OnEnable()
    {
        if (!Application.isPlaying)
        {
            ScheduleMeshRestoreIfMissing();
        }
    }

    private void OnDrawGizmos()
    {
        if (!m_hasSavedData)
        {
            return;
        }

        if (!Application.isPlaying && IsPreviewMeshMissing())
        {
            ScheduleMeshRestoreIfMissing();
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

    /// <summary>
    /// 表示メッシュが欠損している場合、エディタ上で遅延復元を予約します。
    /// </summary>
    private void ScheduleMeshRestoreIfMissing()
    {
        if (m_restoreQueued || !HasSavedData)
        {
            return;
        }

        m_restoreQueued = true;
        EditorApplication.delayCall += ExecuteQueuedMeshRestore;
    }

    /// <summary>
    /// 予約されたメッシュ復元を実行します。
    /// </summary>
    private void ExecuteQueuedMeshRestore()
    {
        EditorApplication.delayCall -= ExecuteQueuedMeshRestore;
        m_restoreQueued = false;

        if (this == null || Application.isPlaying || !gameObject.scene.IsValid() || EditorUtility.IsPersistent(this))
        {
            return;
        }

        if (!gameObject.activeInHierarchy || !HasSavedData || !IsPreviewMeshMissing())
        {
            return;
        }

        RestorePreviewMesh();
    }

    /// <summary>
    /// MeshFilter のメッシュが未設定または空になっているかを判定します。
    /// </summary>
    private bool IsPreviewMeshMissing()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            return true;
        }

        return mf.sharedMesh.vertexCount == 0 || mf.sharedMesh.GetIndexCount(0) == 0;
    }

    /// <summary>
    /// 保持しているハイトマップ配列からエディタ表示用の立体メッシュを再構築して割り当てます。
    /// </summary>
    private void RestorePreviewMesh()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf == null)
        {
            mf = gameObject.AddComponent<MeshFilter>();
        }

        MeshRenderer mr = GetComponent<MeshRenderer>();
        if (mr == null)
        {
            mr = gameObject.AddComponent<MeshRenderer>();
        }

        Mesh mesh = mf.sharedMesh;
        if (mesh == null || mesh.name != MANAGED_MESH_NAME)
        {
            mesh = new Mesh
            {
                name = MANAGED_MESH_NAME,
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt32
            };
        }

        int meshRes = Mathf.Min(m_resolution, MAX_RESTORE_MESH_RESOLUTION);
        Vector3[] vertices = new Vector3[meshRes * meshRes];
        Vector2[] uvs = new Vector2[meshRes * meshRes];
        int[] triangles = new int[(meshRes - 1) * (meshRes - 1) * 6];

        float sizeX = Mathf.Max(1f, m_areaSizeXZ.x);
        float sizeZ = Mathf.Max(1f, m_areaSizeXZ.y);
        float heightScale = Mathf.Max(0.1f, m_maxHeight);

        for (int z = 0; z < meshRes; z++)
        {
            float v = (float)z / (meshRes - 1);
            float pz = (v - 0.5f) * sizeZ;

            for (int x = 0; x < meshRes; x++)
            {
                float u = (float)x / (meshRes - 1);
                float px = (u - 0.5f) * sizeX;
                float py = SampleSavedHeightBilinear(u, v) * heightScale;

                int idx = z * meshRes + x;
                vertices[idx] = new Vector3(px, py, pz);
                uvs[idx] = new Vector2(u, v);
            }
        }

        int t = 0;
        for (int z = 0; z < meshRes - 1; z++)
        {
            for (int x = 0; x < meshRes - 1; x++)
            {
                int i00 = z * meshRes + x;
                int i10 = i00 + 1;
                int i01 = i00 + meshRes;
                int i11 = i01 + 1;

                triangles[t++] = i00;
                triangles[t++] = i01;
                triangles[t++] = i10;

                triangles[t++] = i10;
                triangles[t++] = i01;
                triangles[t++] = i11;
            }
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        mf.sharedMesh = mesh;

        if (mr.sharedMaterial == null)
        {
            mr.sharedMaterial = CreateFallbackSandMaterial();
        }

        SceneView.RepaintAll();
    }

    /// <summary>
    /// 保存済みの高さ配列からバイリニア補間で高さを取得します。
    /// </summary>
    private float SampleSavedHeightBilinear(float u, float v)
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
    /// マテリアル未設定時に使用する砂色プレビューマテリアルを生成します。
    /// </summary>
    private static Material CreateFallbackSandMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) shader = Shader.Find("Diffuse");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        Material mat = new Material(shader)
        {
            name = "SandHeightmapCreator_PreviewMat",
            hideFlags = HideFlags.DontSave
        };

        Color sandColor = new Color(0.84f, 0.72f, 0.50f, 1f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", sandColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", sandColor);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);

        return mat;
    }
#endif
}