using UnityEngine;
using UnityEngine.Rendering;

/// <summary>分割判定の形状を1つの描画メッシュで表示します。Colliderには変更を加えません。</summary>
internal sealed class GroundShockwaveMeshVisual
{
    // Resourcesで参照し、EditorだけでなくPlayerでも利用できるようにします。
    private const string FALLBACK_SHADER_RESOURCE = "GroundShockwaveFallback";
    // 波が所有する描画リソースと判定Transform。
    private readonly Transform m_root;
    private readonly Transform[] m_segments;
    private GameObject m_object;
    private Mesh m_mesh;
    private Material m_ownedMaterial;
    private MeshRenderer m_renderer;
    private Vector3[] m_sourceVertices;
    private Vector3[] m_vertices;

    /// <summary>判定の描画に必要な参照を保持します。</summary>
    /// <param name="root">波のワールド固定Root。</param>
    /// <param name="segments">分割判定のRoot相対Transform。</param>
    public GroundShockwaveMeshVisual(Transform root, Transform[] segments)
    {
        m_root = root;
        m_segments = segments;
    }

    /// <summary>分割判定と同じ頂点・三角形を描画専用メッシュへ複製します。</summary>
    /// <param name="segmentMesh">判定で共有する凸メッシュ。</param>
    /// <param name="material">任意の表示Material。未設定時は内蔵のUnlitを使用。</param>
    /// <returns>true：描画の初期化成功。false：描画不能。</returns>
    public bool TryInitialize(Mesh segmentMesh, Material material)
    {
        if (segmentMesh == null || m_segments == null || m_segments.Length == 0 || m_root == null) return false;

        // Material Assetは変更せず、内蔵Materialだけを波が所有します。
        if (material == null || material.shader == null || !material.shader.isSupported)
        {
            if (material != null)
                Debug.LogWarning("[GroundShockwave] 指定MaterialのShaderが無効です。内蔵Unlitを使用します。", m_root);
            Shader shader = Resources.Load<Shader>(FALLBACK_SHADER_RESOURCE);
            if (shader == null || !shader.isSupported)
            {
                Debug.LogError("[GroundShockwave] 内蔵の波描画Shaderを利用できません。", m_root);
                return false;
            }

            m_ownedMaterial = new Material(shader) { name = "GroundShockwaveFallback" };
            material = m_ownedMaterial;
        }

        // 頂点・Index配列は生成時に一度確保し、以降は同じMeshを更新します。
        m_sourceVertices = segmentMesh.vertices;
        int[] sourceIndices = segmentMesh.triangles;
        m_vertices = new Vector3[m_sourceVertices.Length * m_segments.Length];
        int[] indices = new int[sourceIndices.Length * m_segments.Length];
        var uv = new Vector2[m_vertices.Length];
        for (int segment = 0; segment < m_segments.Length; ++segment)
        {
            int vertexOffset = segment * m_sourceVertices.Length;
            int indexOffset = segment * sourceIndices.Length;
            for (int vertex = 0; vertex < m_sourceVertices.Length; ++vertex)
            {
                Vector3 source = m_sourceVertices[vertex];
                uv[vertexOffset + vertex] = new Vector2(source.x + 0.5f, source.z + 0.5f);
            }
            for (int index = 0; index < sourceIndices.Length; ++index)
                indices[indexOffset + index] = sourceIndices[index] + vertexOffset;
        }

        m_object = new GameObject("GeneratedWaveVisual");
        m_object.transform.SetParent(m_root, false);
        m_mesh = new Mesh { name = "GroundShockwaveRenderMesh" };
        m_mesh.MarkDynamic();
        m_mesh.vertices = m_vertices;
        m_mesh.triangles = indices;
        m_mesh.uv = uv;
        m_object.AddComponent<MeshFilter>().sharedMesh = m_mesh;
        m_renderer = m_object.AddComponent<MeshRenderer>();
        m_renderer.sharedMaterial = material;
        m_renderer.shadowCastingMode = ShadowCastingMode.Off;
        m_renderer.receiveShadows = false;
        return true;
    }

    /// <summary>Colliderと同じローカル姿勢から描画頂点を更新します。再生成や再cookは行いません。</summary>
    public void Sync()
    {
        if (m_mesh == null) return;

        // 描画用Rootは波Rootと一致するため、判定のローカルTRSを直接使用します。
        for (int segment = 0; segment < m_segments.Length; ++segment)
        {
            Transform pose = m_segments[segment];
            Matrix4x4 matrix = Matrix4x4.TRS(pose.localPosition, pose.localRotation, pose.localScale);
            int offset = segment * m_sourceVertices.Length;
            for (int vertex = 0; vertex < m_sourceVertices.Length; ++vertex)
                m_vertices[offset + vertex] = matrix.MultiplyPoint3x4(m_sourceVertices[vertex]);
        }

        m_mesh.vertices = m_vertices;
        m_mesh.RecalculateNormals();
        m_mesh.RecalculateBounds();
    }

    /// <summary>判定終了時にメッシュ表示を止めます。波の寿命は変更しません。</summary>
    public void Hide()
    {
        if (m_renderer != null) m_renderer.enabled = false;
    }

    /// <summary>波専用の描画オブジェクトと生成リソースを破棄します。</summary>
    public void Dispose()
    {
        if (m_renderer != null) m_renderer.enabled = false;
        if (m_object != null) Object.Destroy(m_object);
        if (m_mesh != null) Object.Destroy(m_mesh);
        if (m_ownedMaterial != null) Object.Destroy(m_ownedMaterial);
        m_object = null;
        m_mesh = null;
        m_ownedMaterial = null;
        m_renderer = null;
    }
}
