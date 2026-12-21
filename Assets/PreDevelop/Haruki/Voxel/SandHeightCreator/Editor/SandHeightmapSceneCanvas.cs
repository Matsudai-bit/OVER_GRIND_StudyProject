#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// シーンビュー上に配置した対象オブジェクトへハイトマップメッシュをリアルタイム反映し、
/// SceneView 上でのレイキャスト、3Dブラシカーソル描画、および Holder コンポーネント連携を担当するクラス。
/// </summary>
public class SandHeightmapSceneCanvas
{
    /// <summary>
    /// 3D ブラシカーソルの表示状態。
    /// </summary>
    public enum BrushCursorVisualState
    {
        /// <summary>通常ブラシ。</summary>
        CURSOR_NORMAL,
        /// <summary>Shift反転（盛る⇔削る）。</summary>
        CURSOR_INVERTED,
        /// <summary>Alt一時滑らかブラシ。</summary>
        CURSOR_SMOOTH,
        /// <summary>ドラッグでブラシサイズ・強さ変更中。</summary>
        CURSOR_RESIZING
    }

    // ---- 定数 ----
    private const int MAX_MESH_RESOLUTION = 128;              // シーン表示メッシュの最大解像度
    private const int RAY_MARCH_STEPS = 128;                  // レイマーチングの分割ステップ数
    private const int BINARY_SEARCH_STEPS = 8;                // ヒット位置精密化の二分探索回数
    private const int CURSOR_RING_SEGMENTS = 36;              // 3Dブラシカーソル円の分割数
    private const float CURSOR_SURFACE_OFFSET = 0.03f;        // カーソル線が表面に埋まらないための浮かせ量(m)
    private const float BOUNDS_Y_PADDING = 0.05f;             // レイ交差判定用AABBの上下余裕
    private const string MANAGED_MESH_NAME = "SandHeightmapCreator_SceneMesh";

    // ---- メンバー変数 ----
    private GameObject m_targetObject;                        // 編集対象のシーンオブジェクト
    private Mesh m_managedMesh;                               // ツールが管理する表示用メッシュ
    private Material m_fallbackMaterial;                      // マテリアル未設定時に割り当てる砂色マテリアル
    private int m_currentMeshRes;                             // 現在のメッシュ解像度
    private Vector3[] m_vertices;                             // 頂点キャッシュ
    private Vector2[] m_uvs;                                  // UVキャッシュ
    private int[] m_triangles;                                // 三角形キャッシュ
    private readonly Vector3[] m_cursorPoints = new Vector3[CURSOR_RING_SEGMENTS + 1]; // 3Dカーソル線用バッファ

    /// <summary>現在編集対象になっているシーン上の GameObject。</summary>
    public GameObject TargetObject => m_targetObject;

    /// <summary>有効な編集対象オブジェクトがシーン上に設定されているか。</summary>
    public bool HasValidTarget => m_targetObject != null && m_targetObject.scene.IsValid();

    /// <summary>
    /// 編集対象の GameObject を設定します。
    /// </summary>
    public void SetTargetObject(GameObject target)
    {
        if (target != null && (!target.scene.IsValid() || EditorUtility.IsPersistent(target)))
        {
            Debug.LogWarning("[SandHeightmapCreator] プロジェクト内のプレハブアセットではなく、シーン上に配置したオブジェクトを指定してください。");
            return;
        }

        if (m_targetObject == target)
        {
            return;
        }

        m_targetObject = target;
        m_managedMesh = null;
        m_currentMeshRes = 0;

        if (m_targetObject != null)
        {
            AttachExistingManagedMeshIfPresent();
        }
    }

    /// <summary>
    /// 対象オブジェクトが表示中でありながら、メッシュが欠損・空になっているかを確認します。
    /// </summary>
    /// <returns>
    /// true：メッシュの再構築（復元）が必要です。
    /// false：メッシュは正常に表示されているか、対象が非表示・未設定です。
    /// </returns>
    public bool NeedsMeshRestore()
    {
        if (!HasValidTarget || !m_targetObject.activeInHierarchy)
        {
            return false;
        }

        MeshFilter mf = m_targetObject.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            return true;
        }

        return mf.sharedMesh.vertexCount == 0 || mf.sharedMesh.GetIndexCount(0) == 0;
    }

    /// <summary>
    /// 現在の対象オブジェクトにアタッチされている SandHeightmapCanvasHolder を取得します。
    /// </summary>
    public SandHeightmapCanvasHolder GetHolder()
    {
        if (!HasValidTarget)
        {
            return null;
        }

        return m_targetObject.GetComponent<SandHeightmapCanvasHolder>();
    }

    /// <summary>
    /// 現在の対象オブジェクトから SandHeightmapCanvasHolder を取得し、無ければ自動アタッチします。
    /// </summary>
    public SandHeightmapCanvasHolder GetOrAddHolder()
    {
        if (!HasValidTarget)
        {
            return null;
        }

        SandHeightmapCanvasHolder holder = m_targetObject.GetComponent<SandHeightmapCanvasHolder>();
        if (holder == null)
        {
            holder = Undo.AddComponent<SandHeightmapCanvasHolder>(m_targetObject);
        }

        return holder;
    }

    /// <summary>
    /// シーン上に新しい編集用砂山オブジェクトを作成して対象に設定します。
    /// </summary>
    public GameObject CreateSceneTargetObject(SandHeightmapCanvasData data, Vector2 areaSizeXZ, float maxHeight)
    {
        GameObject go = new GameObject("SandHeightmap_Canvas");
        Undo.RegisterCreatedObjectUndo(go, "Create Sand Heightmap Canvas");
        go.AddComponent<SandHeightmapCanvasHolder>();

        Vector3 spawnPos = Vector3.zero;
        if (SceneView.lastActiveSceneView != null)
        {
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            spawnPos = new Vector3(pivot.x, 0f, pivot.z);
        }
        go.transform.position = spawnPos;

        SetTargetObject(go);
        UpdateMesh(data, areaSizeXZ, maxHeight);
        FocusSceneCameraOnTarget(areaSizeXZ, maxHeight);

        return go;
    }

    /// <summary>
    /// シーンビューのカメラを対象オブジェクトへフォーカスします。
    /// </summary>
    public void FocusSceneCameraOnTarget(Vector2 areaSizeXZ, float maxHeight)
    {
        if (!HasValidTarget || SceneView.lastActiveSceneView == null)
        {
            return;
        }

        Vector3 center = m_targetObject.transform.TransformPoint(new Vector3(0f, maxHeight * 0.35f, 0f));
        float span = Mathf.Max(areaSizeXZ.x, areaSizeXZ.y, maxHeight);
        Bounds focusBounds = new Bounds(center, Vector3.one * span);
        SceneView.lastActiveSceneView.Frame(focusBounds, false);
    }

    /// <summary>
    /// ハイトマップデータから対象オブジェクトのメッシュをリアルタイム更新します。
    /// メッシュが破棄されていた場合も自動的にトポロジーごと再構築して復元します。
    /// </summary>
    public void UpdateMesh(SandHeightmapCanvasData data, Vector2 areaSizeXZ, float maxHeight)
    {
        if (!HasValidTarget || data == null)
        {
            return;
        }

        EnsureTargetComponents();

        int res = Mathf.Min(data.Resolution, MAX_MESH_RESOLUTION);
        int expectedVertexCount = res * res;

        // メッシュが新規作成・破棄後・空の場合も確実にトポロジー（三角形とUV）を再構築する
        bool rebuildTopology = (res != m_currentMeshRes
                             || m_vertices == null
                             || m_managedMesh.vertexCount != expectedVertexCount
                             || m_managedMesh.GetIndexCount(0) == 0);

        if (rebuildTopology)
        {
            m_currentMeshRes = res;
            m_vertices = new Vector3[expectedVertexCount];
            m_uvs = new Vector2[expectedVertexCount];
            m_triangles = new int[(res - 1) * (res - 1) * 6];

            int t = 0;
            for (int z = 0; z < res - 1; z++)
            {
                for (int x = 0; x < res - 1; x++)
                {
                    int i00 = z * res + x;
                    int i10 = i00 + 1;
                    int i01 = i00 + res;
                    int i11 = i01 + 1;

                    m_triangles[t++] = i00;
                    m_triangles[t++] = i01;
                    m_triangles[t++] = i10;

                    m_triangles[t++] = i10;
                    m_triangles[t++] = i01;
                    m_triangles[t++] = i11;
                }
            }
        }

        float sizeX = Mathf.Max(1f, areaSizeXZ.x);
        float sizeZ = Mathf.Max(1f, areaSizeXZ.y);
        float heightScale = Mathf.Max(0.1f, maxHeight);

        for (int z = 0; z < res; z++)
        {
            float v = (float)z / (res - 1);
            float pz = (v - 0.5f) * sizeZ;

            for (int x = 0; x < res; x++)
            {
                float u = (float)x / (res - 1);
                float px = (u - 0.5f) * sizeX;
                float py = data.SampleBilinear(u, v) * heightScale;

                int idx = z * res + x;
                m_vertices[idx] = new Vector3(px, py, pz);
                m_uvs[idx] = new Vector2(u, v);
            }
        }

        if (rebuildTopology)
        {
            m_managedMesh.Clear();
            m_managedMesh.vertices = m_vertices;
            m_managedMesh.uv = m_uvs;
            m_managedMesh.triangles = m_triangles;
        }
        else
        {
            m_managedMesh.vertices = m_vertices;
        }

        m_managedMesh.RecalculateNormals();
        m_managedMesh.RecalculateBounds();
    }

    /// <summary>
    /// シーンビューのワールドレイと砂山表面の交差点を計算し、対応する UV 座標を返します。
    /// </summary>
    /// <returns>
    /// true：砂山または基準床面と交差しました。
    /// false：範囲外のため交差しませんでした。
    /// </returns>
    public bool TryRaycastSurface(
        Ray worldRay,
        SandHeightmapCanvasData data,
        Vector2 areaSizeXZ,
        float maxHeight,
        out Vector2 hitUv,
        out Vector3 hitWorldPos)
    {
        hitUv = Vector2.zero;
        hitWorldPos = Vector3.zero;

        if (!HasValidTarget || data == null)
        {
            return false;
        }

        Transform tr = m_targetObject.transform;
        Matrix4x4 worldToLocal = tr.worldToLocalMatrix;
        Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(worldRay.origin);
        Vector3 localDir = worldToLocal.MultiplyVector(worldRay.direction);
        if (localDir.sqrMagnitude < 1e-10f)
        {
            return false;
        }
        localDir.Normalize();
        Ray localRay = new Ray(localOrigin, localDir);

        float sizeX = Mathf.Max(1f, areaSizeXZ.x);
        float sizeZ = Mathf.Max(1f, areaSizeXZ.y);
        float heightScale = Mathf.Max(0.1f, maxHeight);
        float halfX = sizeX * 0.5f;
        float halfZ = sizeZ * 0.5f;

        Vector3 boundsMin = new Vector3(-halfX, -BOUNDS_Y_PADDING, -halfZ);
        Vector3 boundsMax = new Vector3(halfX, heightScale + BOUNDS_Y_PADDING, halfZ);

        if (!TryIntersectRayBounds(localRay, boundsMin, boundsMax, out float tMin, out float tMax))
        {
            return false;
        }

        float tStart = Mathf.Max(0f, tMin);
        float tEnd = tMax;
        float dt = (tEnd - tStart) / RAY_MARCH_STEPS;

        Vector3 startPoint = localRay.GetPoint(tStart);
        float startH = EvaluateLocalHeight(data, startPoint.x, startPoint.z, sizeX, sizeZ, heightScale);
        if (startPoint.y <= startH)
        {
            return FinalizeHit(tr, startPoint, sizeX, sizeZ, out hitUv, out hitWorldPos);
        }

        float prevT = tStart;
        for (int i = 1; i <= RAY_MARCH_STEPS; i++)
        {
            float currT = tStart + dt * i;
            Vector3 p = localRay.GetPoint(currT);
            float h = EvaluateLocalHeight(data, p.x, p.z, sizeX, sizeZ, heightScale);

            if (p.y <= h)
            {
                float lo = prevT;
                float hi = currT;
                for (int b = 0; b < BINARY_SEARCH_STEPS; b++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 mp = localRay.GetPoint(mid);
                    float mh = EvaluateLocalHeight(data, mp.x, mp.z, sizeX, sizeZ, heightScale);
                    if (mp.y <= mh)
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                    }
                }

                Vector3 hitLocal = localRay.GetPoint(hi);
                return FinalizeHit(tr, hitLocal, sizeX, sizeZ, out hitUv, out hitWorldPos);
            }

            prevT = currT;
        }

        if (Mathf.Abs(localRay.direction.y) > 1e-5f)
        {
            float tGround = -localRay.origin.y / localRay.direction.y;
            if (tGround >= 0f)
            {
                Vector3 g = localRay.GetPoint(tGround);
                if (Mathf.Abs(g.x) <= halfX && Mathf.Abs(g.z) <= halfZ)
                {
                    return FinalizeHit(tr, g, sizeX, sizeZ, out hitUv, out hitWorldPos);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// シーンビュー上に外枠サイズ・対称軸ガイド・表面追従3Dブラシカーソルを描画します。
    /// </summary>
    public void DrawSceneGuides(
        SandHeightmapCanvasData data,
        Vector2 areaSizeXZ,
        float maxHeight,
        SandHeightmapCanvasData.SandSymmetryMode symmetry,
        bool hasHoverHit,
        Vector2 hoverUv,
        float brushRadiusUv,
        float brushStrength,
        BrushCursorVisualState cursorState)
    {
        if (!HasValidTarget || data == null)
        {
            return;
        }

        Transform tr = m_targetObject.transform;
        float sizeX = Mathf.Max(1f, areaSizeXZ.x);
        float sizeZ = Mathf.Max(1f, areaSizeXZ.y);
        float heightScale = Mathf.Max(0.1f, maxHeight);

        Matrix4x4 prevMatrix = Handles.matrix;
        Handles.matrix = tr.localToWorldMatrix;

        Handles.color = new Color(0.95f, 0.78f, 0.35f, 0.45f);
        Handles.DrawWireCube(new Vector3(0f, heightScale * 0.5f, 0f), new Vector3(sizeX, heightScale, sizeZ));
        Handles.color = new Color(0.95f, 0.78f, 0.35f, 0.85f);
        Handles.DrawWireCube(new Vector3(0f, 0f, 0f), new Vector3(sizeX, 0f, sizeZ));

        if (symmetry != SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_NONE)
        {
            Handles.color = new Color(0.2f, 0.9f, 1.0f, 0.7f);
            if (symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_X ||
                symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
            {
                Handles.DrawLine(new Vector3(0f, 0.02f, -sizeZ * 0.5f), new Vector3(0f, 0.02f, sizeZ * 0.5f));
            }
            if (symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_Z ||
                symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
            {
                Handles.DrawLine(new Vector3(-sizeX * 0.5f, 0.02f, 0f), new Vector3(sizeX * 0.5f, 0.02f, 0f));
            }
        }

        Handles.matrix = prevMatrix;

        if (hasHoverHit)
        {
            Color mainColor = GetCursorColor(cursorState);
            DrawSurfaceBrushRing(tr, data, hoverUv, brushRadiusUv, sizeX, sizeZ, heightScale, mainColor, 3f);

            if (cursorState == BrushCursorVisualState.CURSOR_RESIZING)
            {
                Color innerColor = new Color(1f, 0.55f, 0.15f, 0.9f);
                DrawSurfaceBrushRing(tr, data, hoverUv, brushRadiusUv * Mathf.Clamp01(brushStrength), sizeX, sizeZ, heightScale, innerColor, 2f);
            }

            Color symColor = new Color(0.3f, 0.9f, 1f, 0.65f);
            if (symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_X ||
                symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
            {
                DrawSurfaceBrushRing(tr, data, new Vector2(1f - hoverUv.x, hoverUv.y), brushRadiusUv, sizeX, sizeZ, heightScale, symColor, 2f);
            }
            if (symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_Z ||
                symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
            {
                DrawSurfaceBrushRing(tr, data, new Vector2(hoverUv.x, 1f - hoverUv.y), brushRadiusUv, sizeX, sizeZ, heightScale, symColor, 2f);
            }
            if (symmetry == SandHeightmapCanvasData.SandSymmetryMode.SYMMETRY_QUAD)
            {
                DrawSurfaceBrushRing(tr, data, new Vector2(1f - hoverUv.x, 1f - hoverUv.y), brushRadiusUv, sizeX, sizeZ, heightScale, symColor, 2f);
            }
        }
    }

    /// <summary>
    /// ツール管理用の配列キャッシュを解放します。
    /// </summary>
    public void ReleaseEditorHandles()
    {
        m_vertices = null;
        m_uvs = null;
        m_triangles = null;
        m_currentMeshRes = 0;
    }

    // ---- 内部処理 ----
    /// <summary>
    /// ブラシ操作状態に応じたカーソル色を返します。
    /// </summary>
    private static Color GetCursorColor(BrushCursorVisualState state)
    {
        switch (state)
        {
            case BrushCursorVisualState.CURSOR_INVERTED:
                return new Color(1f, 0.35f, 0.25f, 0.95f);
            case BrushCursorVisualState.CURSOR_SMOOTH:
                return new Color(0.25f, 0.78f, 1f, 0.95f);
            case BrushCursorVisualState.CURSOR_RESIZING:
                return new Color(1f, 0.88f, 0.2f, 0.98f);
            case BrushCursorVisualState.CURSOR_NORMAL:
            default:
                return new Color(0.2f, 1f, 0.55f, 0.95f);
        }
    }

    /// <summary>
    /// 対象オブジェクトに既にツール生成メッシュが付いていれば再利用します。
    /// </summary>
    private void AttachExistingManagedMeshIfPresent()
    {
        MeshFilter mf = m_targetObject.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == MANAGED_MESH_NAME)
        {
            m_managedMesh = mf.sharedMesh;
        }
    }

    /// <summary>
    /// 対象オブジェクトの MeshFilter / MeshRenderer および表示メッシュ・マテリアルを準備します。
    /// </summary>
    private void EnsureTargetComponents()
    {
        MeshFilter mf = m_targetObject.GetComponent<MeshFilter>();
        if (mf == null)
        {
            mf = m_targetObject.AddComponent<MeshFilter>();
        }

        MeshRenderer mr = m_targetObject.GetComponent<MeshRenderer>();
        if (mr == null)
        {
            mr = m_targetObject.AddComponent<MeshRenderer>();
        }

        // 既に外部（Holderの自動復元など）で有効な管理メッシュが付いていれば引き継ぐ
        if (m_managedMesh == null && mf.sharedMesh != null && mf.sharedMesh.name == MANAGED_MESH_NAME)
        {
            m_managedMesh = mf.sharedMesh;
        }

        if (m_managedMesh == null)
        {
            m_managedMesh = new Mesh
            {
                name = MANAGED_MESH_NAME,
                hideFlags = HideFlags.DontSave,
                indexFormat = IndexFormat.UInt32
            };
            m_currentMeshRes = 0;
        }

        if (mf.sharedMesh != m_managedMesh)
        {
            mf.sharedMesh = m_managedMesh;
        }

        if (mr.sharedMaterial == null)
        {
            if (m_fallbackMaterial == null)
            {
                m_fallbackMaterial = CreateDefaultSandMaterial();
            }
            mr.sharedMaterial = m_fallbackMaterial;
        }
    }

    /// <summary>
    /// 砂山表面に沿ったブラシ円ポリラインを描画します。
    /// </summary>
    private void DrawSurfaceBrushRing(
        Transform tr,
        SandHeightmapCanvasData data,
        Vector2 centerUv,
        float radiusUv,
        float sizeX,
        float sizeZ,
        float heightScale,
        Color color,
        float lineWidth)
    {
        for (int i = 0; i <= CURSOR_RING_SEGMENTS; i++)
        {
            float angle = (i / (float)CURSOR_RING_SEGMENTS) * Mathf.PI * 2f;
            float u = Mathf.Clamp01(centerUv.x + Mathf.Cos(angle) * radiusUv);
            float v = Mathf.Clamp01(centerUv.y + Mathf.Sin(angle) * radiusUv);

            float lx = (u - 0.5f) * sizeX;
            float lz = (v - 0.5f) * sizeZ;
            float ly = data.SampleBilinear(u, v) * heightScale + CURSOR_SURFACE_OFFSET;

            m_cursorPoints[i] = tr.TransformPoint(new Vector3(lx, ly, lz));
        }

        Handles.color = color;
        Handles.DrawAAPolyLine(lineWidth, m_cursorPoints);
    }

    /// <summary>
    /// ローカルXZ座標における砂山の高さを計算します。
    /// </summary>
    private static float EvaluateLocalHeight(
        SandHeightmapCanvasData data,
        float localX,
        float localZ,
        float sizeX,
        float sizeZ,
        float heightScale)
    {
        float u = (localX / sizeX) + 0.5f;
        float v = (localZ / sizeZ) + 0.5f;
        return data.SampleBilinear(u, v) * heightScale;
    }

    /// <summary>
    /// ローカルヒット座標を UV 座標とワールド座標へ確定させます。
    /// </summary>
    private static bool FinalizeHit(
        Transform tr,
        Vector3 hitLocal,
        float sizeX,
        float sizeZ,
        out Vector2 hitUv,
        out Vector3 hitWorldPos)
    {
        hitUv = new Vector2(
            Mathf.Clamp01((hitLocal.x / sizeX) + 0.5f),
            Mathf.Clamp01((hitLocal.z / sizeZ) + 0.5f)
        );
        hitWorldPos = tr.TransformPoint(hitLocal);
        return true;
    }

    /// <summary>
    /// スラブ法を用いてレイと AABB の交差区間を計算します。
    /// </summary>
    private static bool TryIntersectRayBounds(Ray ray, Vector3 min, Vector3 max, out float tMin, out float tMax)
    {
        tMin = float.NegativeInfinity;
        tMax = float.PositiveInfinity;

        for (int axis = 0; axis < 3; axis++)
        {
            float origin = ray.origin[axis];
            float dir = ray.direction[axis];

            if (Mathf.Abs(dir) < 1e-6f)
            {
                if (origin < min[axis] || origin > max[axis])
                {
                    return false;
                }
            }
            else
            {
                float invD = 1f / dir;
                float t1 = (min[axis] - origin) * invD;
                float t2 = (max[axis] - origin) * invD;
                if (t1 > t2)
                {
                    float tmp = t1;
                    t1 = t2;
                    t2 = tmp;
                }

                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax)
                {
                    return false;
                }
            }
        }

        return tMax >= 0f;
    }

    /// <summary>
    /// 対象オブジェクトにマテリアルが無い場合用の砂色マテリアルを作成します。
    /// </summary>
    private static Material CreateDefaultSandMaterial()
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
}
#endif