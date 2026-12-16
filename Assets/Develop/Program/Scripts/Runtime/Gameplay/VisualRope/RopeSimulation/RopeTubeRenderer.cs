// RopeTubeRenderer.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>
/// ロープ中心線に沿って連続した筒状メッシュを生成します。
/// 描画頂点とシミュレーション粒子の責務を分離します。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class RopeTubeRenderer : RopeVisualRenderer
{
    // 方向の退化を判定する閾値
    private const float EPSILON_SQUARED = 0.0000000001f;
    [Header("筒状メッシュ")]
    // 円周方向の分割数
    [SerializeField, Range(3, 32)] private int m_radialSegments = 8;
    // ワールド1mあたりのUV繰り返し数
    [SerializeField, Min(0.01f)] private float m_uvTilesPerMeter = 1f;

    // 描画リソースと再利用する配列
    private MeshFilter m_meshFilter;
    private Mesh m_mesh;
    private Vector3[] m_vertices;
    private Vector3[] m_normals;
    private Vector2[] m_uvs;
    private int[] m_triangles;
    private int m_ringCount;
    private int m_cachedRadialSegments;
    // フレーム間で最初の断面の回転を安定させる
    private Vector3 m_previousFirstNormal;
    private Vector3 m_previousFirstTangent;
    private bool m_hasPreviousFrame;

    /// <inheritdoc/>
    public override void Draw(Vector3[] positions, float radius)
    {
        if (!enabled || !gameObject.activeInHierarchy || positions == null || positions.Length < 2) { Clear(); return; }
        int sides = Mathf.Clamp(m_radialSegments, 3, 32);
        EnsureMesh(positions.Length, sides);
        int stride = sides + 1;
        Matrix4x4 worldToLocal = transform.worldToLocalMatrix;
        Matrix4x4 normalToLocal = transform.localToWorldMatrix.transpose;
        Vector3 previousTangent = GetTangent(positions, 0, Vector3.up);
        Vector3 normal = m_hasPreviousFrame
            ? Quaternion.FromToRotation(m_previousFirstTangent, previousTangent) * m_previousFirstNormal
            : GetPerpendicular(previousTangent);
        normal = NormalizeProjected(normal, previousTangent);
        m_previousFirstNormal = normal;
        m_previousFirstTangent = previousTangent;
        m_hasPreviousFrame = true;
        float distance = 0f;

        // 平行移動フレームに近い形で断面の不要なねじれを抑える。
        for (int ring = 0; ring < positions.Length; ring++)
        {
            Vector3 tangent = GetTangent(positions, ring, previousTangent);
            if (ring > 0)
            {
                distance += Vector3.Distance(positions[ring - 1], positions[ring]);
                normal = Quaternion.FromToRotation(previousTangent, tangent) * normal;
                normal = NormalizeProjected(normal, tangent);
            }
            Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
            for (int side = 0; side <= sides; side++)
            {
                float u = (float)side / sides;
                float angle = u * Mathf.PI * 2f;
                Vector3 radial = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                int index = ring * stride + side;
                m_vertices[index] = worldToLocal.MultiplyPoint3x4(positions[ring] + radial * radius);
                m_normals[index] = normalToLocal.MultiplyVector(radial).normalized;
                m_uvs[index] = new Vector2(u, distance * m_uvTilesPerMeter);
            }
            previousTangent = tangent;
        }

        // トポロジーは再生成せず、頂点・法線・UVのみを更新する。
        m_mesh.vertices = m_vertices;
        m_mesh.normals = m_normals;
        m_mesh.uv = m_uvs;
        m_mesh.RecalculateBounds();
        if (m_meshFilter.sharedMesh != m_mesh) m_meshFilter.sharedMesh = m_mesh;
    }

    /// <inheritdoc/>
    public override void Clear()
    {
        if (m_meshFilter != null && m_meshFilter.sharedMesh == m_mesh) m_meshFilter.sharedMesh = null;
        m_hasPreviousFrame = false;
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        Clear();
        if (m_mesh != null)
        {
            // EditModeの一時プレビューでもメッシュを確実に破棄する。
            if (Application.isPlaying) Destroy(m_mesh);
            else DestroyImmediate(m_mesh);
        }
    }

    /// <summary>粒子数・円周分割数が変わった時だけメッシュの構造を再生成します。</summary>
    private void EnsureMesh(int ringCount, int sides)
    {
        if (m_meshFilter == null) m_meshFilter = GetComponent<MeshFilter>();
        if (m_mesh == null)
        {
            m_mesh = new Mesh { name = "Visual Rope Runtime Mesh", hideFlags = HideFlags.DontSave };
            m_mesh.MarkDynamic();
        }
        if (m_ringCount == ringCount && m_cachedRadialSegments == sides) return;
        m_ringCount = ringCount;
        m_cachedRadialSegments = sides;
        m_hasPreviousFrame = false;
        int stride = sides + 1;
        int count = ringCount * stride;
        m_vertices = new Vector3[count];
        m_normals = new Vector3[count];
        m_uvs = new Vector2[count];
        m_triangles = new int[(ringCount - 1) * sides * 6];
        int index = 0;
        for (int ring = 0; ring < ringCount - 1; ring++)
        {
            for (int side = 0; side < sides; side++)
            {
                int a = ring * stride + side;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;
                m_triangles[index++] = a;
                m_triangles[index++] = b;
                m_triangles[index++] = c;
                m_triangles[index++] = b;
                m_triangles[index++] = d;
                m_triangles[index++] = c;
            }
        }
        m_mesh.Clear();
        m_mesh.vertices = m_vertices;
        m_mesh.triangles = m_triangles;
    }

    private static Vector3 GetTangent(Vector3[] positions, int index, Vector3 fallback)
    {
        Vector3 tangent = positions[Mathf.Min(index + 1, positions.Length - 1)] - positions[Mathf.Max(index - 1, 0)];
        if (tangent.sqrMagnitude > EPSILON_SQUARED) return tangent.normalized;
        if (index < positions.Length - 1)
        {
            tangent = positions[index + 1] - positions[index];
            if (tangent.sqrMagnitude > EPSILON_SQUARED) return tangent.normalized;
        }
        return fallback;
    }

    private static Vector3 GetPerpendicular(Vector3 tangent)
    {
        Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, tangent);
        if (normal.sqrMagnitude < EPSILON_SQUARED) normal = Vector3.ProjectOnPlane(Vector3.right, tangent);
        return normal.normalized;
    }

    private static Vector3 NormalizeProjected(Vector3 normal, Vector3 tangent)
    {
        Vector3 projected = Vector3.ProjectOnPlane(normal, tangent);
        return projected.sqrMagnitude > EPSILON_SQUARED ? projected.normalized : GetPerpendicular(tangent);
    }
}
