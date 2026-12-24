using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// ボスのNavMeshを使用した経路判定を管理します。
/// </summary>
[DisallowMultipleComponent]
public sealed class BossNavigation : MonoBehaviour
{
    // NavMesh上の位置を検索する最小距離
    private const float MIN_SAMPLE_DISTANCE = 0.1f;

    // 使用するNavMeshSurface
    [SerializeField, Header("NavMesh設定")]
    private NavMeshSurface m_navMeshSurface;

    // NavMesh上の位置を取得する基準位置
    [SerializeField]
    private Transform m_navigationOrigin;

    // NavMesh上の位置を検索する最大距離
    [SerializeField, Min(MIN_SAMPLE_DISTANCE)]
    private float m_sampleDistance = 2.0f;

    private void SetNavMeshSurface(NavMeshSurface navMesh)
    {
        m_navMeshSurface = navMesh;
    }

    public void SetNavigationOrigin(Transform origin)
    {
        m_navigationOrigin = origin;
    }

    /// <summary>
    /// 初期化します。
    /// </summary>
    private void Awake()
    {
        if (m_navigationOrigin == null)
        {
            m_navigationOrigin = transform;
        }
    }

    /// <summary>
    /// 指定方向へ直進できるか確認します。
    /// </summary>
    /// <param name="direction">確認する方向。</param>
    /// <param name="distance">確認する距離。</param>
    /// <returns>
    /// true：指定方向へ直進できます。
    /// false：指定方向へ直進できません。
    /// </returns>
    public bool CanMoveStraight(
        Vector3 direction,
        float distance)
    {
        if (m_navMeshSurface == null ||
            m_navigationOrigin == null ||
            distance <= 0.0f)
        {
            return false;
        }

        Vector3 horizontalDirection = new Vector3(
            direction.x,
            0.0f,
            direction.z);

        if (horizontalDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return false;
        }

        horizontalDirection.Normalize();

        NavMeshQueryFilter queryFilter =
            CreateQueryFilter();

        // 現在位置に最も近いNavMesh上の位置を取得します。
        if (!NavMesh.SamplePosition(
                m_navigationOrigin.position,
                out NavMeshHit startHit,
                m_sampleDistance,
                queryFilter))
        {
            Debug.LogWarning(
                $"現在位置付近にNavMeshが見つかりません。" +
                $" AgentTypeID: {m_navMeshSurface.agentTypeID}",
                this);

            return false;
        }

        Vector3 targetPosition =
            startHit.position +
            horizontalDirection * distance;

        // 現在位置から前方へ直進可能か確認します。
        bool isBlocked = NavMesh.Raycast(
            startHit.position,
            targetPosition,
            out _,
            queryFilter);

        return !isBlocked;
    }

    /// <summary>
    /// NavMesh検索条件を生成します。
    /// </summary>
    /// <returns>NavMesh検索条件。</returns>
    private NavMeshQueryFilter CreateQueryFilter()
    {
        return new NavMeshQueryFilter
        {
            // Surfaceと同じAgent Typeを自動的に使用します。
            agentTypeID = m_navMeshSurface.agentTypeID,

            // 現時点ではすべてのAreaを通行可能とします。
            areaMask = NavMesh.AllAreas
        };
    }

    /// <summary>
    /// 指定方向へ直進可能な最大距離を取得します。
    /// </summary>
    /// <param name="direction">確認する方向。</param>
    /// <param name="maxDistance">確認する最大距離。</param>
    /// <param name="stopMargin">境界から確保する停止余白。</param>
    /// <returns>直進可能な最大距離。</returns>
    public float GetMaxStraightMoveDistance(
        Vector3 direction,
        float maxDistance,
        float stopMargin)
    {
        if (m_navMeshSurface == null ||
            m_navigationOrigin == null ||
            maxDistance <= 0.0f)
        {
            return 0.0f;
        }

        Vector3 horizontalDirection = new Vector3(
            direction.x,
            0.0f,
            direction.z);

        if (horizontalDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return 0.0f;
        }

        horizontalDirection.Normalize();

        NavMeshQueryFilter queryFilter =
            CreateQueryFilter();

        // 現在位置に最も近いNavMesh上の位置を取得します。
        if (!NavMesh.SamplePosition(
                m_navigationOrigin.position,
                out NavMeshHit startHit,
                m_sampleDistance,
                queryFilter))
        {
            Debug.LogWarning(
                $"現在位置付近にNavMeshが見つかりません。" +
                $" AgentTypeID: {m_navMeshSurface.agentTypeID}",
                this);

            return 0.0f;
        }

        Vector3 targetPosition =
            startHit.position +
            horizontalDirection * maxDistance;

        // 最大距離までの直線上にNavMesh境界があるか確認します。
        bool isBlocked = NavMesh.Raycast(
            startHit.position,
            targetPosition,
            out NavMeshHit hit,
            queryFilter);

        // 最大距離まで直進できる場合はそのまま返します。
        if (!isBlocked)
        {
            return maxDistance;
        }

        // 開始地点から衝突地点までの水平方向の距離を取得します。
        Vector3 toHit =
            hit.position - startHit.position;

        float movableDistance =
            Vector3.Dot(
                toHit,
                horizontalDirection);

        // NavMesh境界ぎりぎりで停止しないように余白を確保します。
        return Mathf.Clamp(
            movableDistance - Mathf.Max(0.0f, stopMargin),
            0.0f,
            maxDistance);
    }

    public void ReplaceSurface(NavMeshSurface navMeshSurface)
    {
        if (navMeshSurface)
        {
            if (m_navMeshSurface)
                m_navMeshSurface.gameObject.SetActive(false);
            SetNavMeshSurface(navMeshSurface);

            m_navMeshSurface.gameObject.SetActive(true);
        }
    }

    // FootprintがNavMesh内にあるとみなす許容距離
    private const float FOOTPRINT_NAVMESH_TOLERANCE = 0.1f;
    // NavMesh内側方向を探索する最大距離
    [SerializeField, Min(MIN_SAMPLE_DISTANCE)]
    private float m_insideDirectionSampleDistance = 10.0f;

    /// <summary>
    /// FootprintがNavMeshからはみ出している場合の内側方向を取得します。
    /// </summary>
    /// <param name="footprint">確認するボスのNavMesh占有範囲。</param>
    /// <param name="insideDirection">NavMesh内側を向く方向。</param>
    /// <returns>
    /// true：内側方向を取得できました。
    /// false：FootprintがNavMesh内、または方向を取得できませんでした。
    /// </returns>
    public bool TryGetNavMeshInsideDirection(
        BossNavMeshFootprint footprint,
        out Vector3 insideDirection)
    {
        insideDirection = Vector3.zero;

        if (footprint == null)
        {
            return false;
        }

        Vector3[] corners = footprint.GetWorldCorners();

        if (corners == null ||
            corners.Length == 0)
        {
            return false;
        }

        NavMeshQueryFilter queryFilter =
            CreateQueryFilter();

        Vector3 correctionDirection = Vector3.zero;
        int outsideCornerCount = 0;

        foreach (Vector3 corner in corners)
        {
            // 内側方向を求めるため、通常より広い範囲から
            // 最寄りのNavMesh位置を取得する
            if (!NavMesh.SamplePosition(
                    corner,
                    out NavMeshHit hit,
                    m_insideDirectionSampleDistance,
                    queryFilter))
            {
                continue;
            }

            Vector3 difference =
                hit.position - corner;

            difference.y = 0.0f;

            // NavMesh上にある点は方向計算に使用しない
            if (difference.sqrMagnitude <=
                FOOTPRINT_NAVMESH_TOLERANCE *
                FOOTPRINT_NAVMESH_TOLERANCE)
            {
                continue;
            }

            correctionDirection += difference;
            outsideCornerCount++;
        }

        if (outsideCornerCount == 0)
        {
            return false;
        }

        if (correctionDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return false;
        }

        insideDirection =
            correctionDirection.normalized;

        return true;
    }

    /// <summary>
    /// 現在のFootprintがNavMesh内に収まっているか確認します。
    /// </summary>
    /// <param name="footprint">確認する占有範囲。</param>
    /// <returns>
    /// true：Footprint全体がNavMesh内です。
    /// false：NavMesh外へ出ています。
    /// </returns>
    public bool IsFootprintInsideNavMesh(
        BossNavMeshFootprint footprint)
    {
        if (footprint == null)
        {
            return false;
        }

        return AreFootprintCornersInsideNavMesh(
            footprint.GetWorldCorners());
    }

    /// <summary>
    /// 指定PoseでFootprintがNavMesh内に収まるか確認します。
    /// </summary>
    /// <param name="footprint">確認する占有範囲。</param>
    /// <param name="poseOrigin">移動基準Transform。</param>
    /// <param name="position">予測位置。</param>
    /// <param name="rotation">予測回転。</param>
    /// <returns>
    /// true：Footprint全体がNavMesh内です。
    /// false：NavMesh外へ出ています。
    /// </returns>
    public bool IsFootprintInsideNavMesh(
        BossNavMeshFootprint footprint,
        Transform poseOrigin,
        Vector3 position,
        Quaternion rotation)
    {
        return IsFootprintInsideNavMesh(footprint, poseOrigin, position, rotation, out _, false);
    }

    /// <summary>元の占有範囲判定と同時に、任意で最初の失敗頂点を取得します。</summary>
    /// <param name="footprint">確認する占有範囲。</param>
    /// <param name="poseOrigin">移動基準Transform。</param>
    /// <param name="position">予測位置。</param>
    /// <param name="rotation">予測回転。</param>
    /// <param name="reason">詳細な拒否理由。</param>
    /// <param name="includeDetails">詳細文字列を生成するか。</param>
    /// <returns>true：全頂点がNavMesh内です。false：範囲外または参照不足です。</returns>
    public bool IsFootprintInsideNavMesh(BossNavMeshFootprint footprint, Transform poseOrigin,
        Vector3 position, Quaternion rotation, out string reason, bool includeDetails)
    {
        reason = string.Empty;
        if (footprint == null || poseOrigin == null)
        {
            if (includeDetails) reason = $"Footprint={footprint != null}, PoseOrigin={poseOrigin != null}";
            return false;
        }

        return AreFootprintCornersInsideNavMesh(
            footprint.GetWorldCorners(poseOrigin, position, rotation), out reason, includeDetails);
    }

    /// <summary>
    /// Footprintの各頂点がNavMesh内にあるか確認します。
    /// </summary>
    /// <param name="corners">確認する頂点。</param>
    /// <returns>
    /// true：全頂点がNavMesh内です。
    /// false：NavMesh外の頂点があります。
    /// </returns>
    private bool AreFootprintCornersInsideNavMesh(
        Vector3[] corners)
    {
        return AreFootprintCornersInsideNavMesh(corners, out _, false);
    }

    /// <summary>同一の判定処理で診断用の失敗情報を取得します。</summary>
    /// <param name="corners">ワールド座標の底面頂点。</param>
    /// <param name="reason">最初に失敗した理由。</param>
    /// <param name="includeDetails">詳細文字列を生成するか。</param>
    /// <returns>true：全頂点が範囲内。false：範囲外または参照不足。</returns>
    private bool AreFootprintCornersInsideNavMesh(Vector3[] corners, out string reason, bool includeDetails)
    {
        reason = string.Empty;
        if (m_navMeshSurface == null ||
            corners == null ||
            corners.Length == 0)
        {
            if (includeDetails) reason = $"NavMeshSurface={m_navMeshSurface != null}, CornerCount={corners?.Length ?? 0}";
            return false;
        }

        // 既存の呼び出し元には従来の許容誤差と探索距離を使用します。
        return AreFootprintCornersInsideNavMesh(corners, CreateQueryFilter(),
            FOOTPRINT_NAVMESH_TOLERANCE, m_sampleDistance, out reason, includeDetails, out _);
    }

    /// <summary>任意のNavMesh条件と許容誤差で底面頂点を検証します。</summary>
    /// <param name="corners">ワールド座標の底面頂点。</param>
    /// <param name="filter">対象NavMeshのAgent TypeとArea。</param>
    /// <param name="tolerance">水平許容誤差（m）。</param>
    /// <param name="sampleDistance">3D投影探索半径（m）。</param>
    /// <param name="reason">最初の失敗理由。</param>
    /// <param name="includeDetails">詳細を生成するか。</param>
    /// <param name="rejectedCorner">失敗頂点番号。成功または頂点不足時は-1。</param>
    /// <returns>true：全頂点が許容範囲内。false：範囲外または頂点不足。</returns>
    public static bool AreFootprintCornersInsideNavMesh(Vector3[] corners, NavMeshQueryFilter filter,
        float tolerance, float sampleDistance, out string reason, bool includeDetails, out int rejectedCorner)
    {
        // 頂点の存在を確認します。
        reason = string.Empty;
        rejectedCorner = -1;
        if (corners == null || corners.Length == 0)
        {
            if (includeDetails) reason = "Footprint底面頂点がありません";
            return false;
        }

        // 全頂点を同じ条件で検証し、最初の失敗地点を特定します。
        for (int index = 0; index < corners.Length; ++index)
        {
            Vector3 corner = corners[index];
            if (TryProjectFootprintCorner(corner, filter, tolerance, sampleDistance,
                out NavMeshHit hit, out float horizontalDistance))
            {
                continue;
            }

            rejectedCorner = index;
            if (includeDetails)
            {
                string projection = float.IsPositiveInfinity(horizontalDistance)
                    ? "投影失敗"
                    : $"Projected={hit.position}, HorizontalDistance={horizontalDistance:F3}/{tolerance:F3}m";
                reason = $"Corner[{index}] World={corner}, {projection}, SampleDistance={sampleDistance:F3}, AgentType={filter.agentTypeID}, AreaMask={filter.areaMask}";
            }

            return false;
        }

        return true;
    }

    /// <summary>頂点をNavMeshへ投影し水平許容誤差を確認します。</summary>
    /// <param name="corner">検証する頂点。</param>
    /// <param name="filter">対象NavMeshのAgent TypeとArea。</param>
    /// <param name="tolerance">水平許容誤差（m）。</param>
    /// <param name="sampleDistance">3D投影探索半径（m）。</param>
    /// <param name="hit">投影結果。</param>
    /// <param name="horizontalDistance">水平距離。投影不能時は正の無限大。</param>
    /// <returns>true：投影成功かつ許容誤差内。false：投影不能または範囲外。</returns>
    public static bool TryProjectFootprintCorner(Vector3 corner, NavMeshQueryFilter filter,
        float tolerance, float sampleDistance, out NavMeshHit hit, out float horizontalDistance)
    {
        // 投影失敗と水平距離超過を区別します。
        horizontalDistance = float.PositiveInfinity;
        if (!NavMesh.SamplePosition(corner, out hit, sampleDistance, filter)) return false;

        // 従来と同じ水平距離の二乗で検証します。
        Vector3 difference = hit.position - corner;
        difference.y = 0f;
        float squaredDistance = difference.sqrMagnitude;
        horizontalDistance = Mathf.Sqrt(squaredDistance);
        return squaredDistance <= tolerance * tolerance;
    }
}
