using UnityEngine;

/// <summary>
/// 足裏または刃の接地点から地面の高さ・傾斜法線・めり込み量を厳密にサンプリングします。
/// </summary>
public sealed class FootGroundSampler
{
    /// <summary>
    /// 地面サンプリングの結果を保持します。
    /// </summary>
    public readonly struct SampleResult
    {
        /// <summary>地面を検出できたかどうか。</summary>
        public bool HasHit { get; }

        /// <summary>算出された足の高さ補正量。</summary>
        public float HeightOffset { get; }

        /// <summary>算出された地面の法線ベクトル。</summary>
        public Vector3 GroundNormal { get; }

        /// <summary>アニメーション上の足の持ち上げ度合い（0：接地、1：完全に振り抜き中）。</summary>
        public float SwingFactor { get; }

        /// <summary>代表ヒット地点のワールド座標。</summary>
        public Vector3 HitPoint { get; }

        /// <summary>サンプリングの基準点となった回転後の足裏ワールド座標。</summary>
        public Vector3 SamplePoint { get; }

        /// <summary>サンプリング時点の足裏最下点のワールド座標。</summary>
        public Vector3 LowestSolePoint { get; }

        /// <summary>
        /// サンプリング結果を生成します。
        /// </summary>
        /// <param name="hasHit">地面を検出できたかどうか。</param>
        /// <param name="heightOffset">足の高さ補正量。</param>
        /// <param name="groundNormal">地面の法線ベクトル。</param>
        /// <param name="swingFactor">足の持ち上げ度合い。</param>
        /// <param name="hitPoint">代表ヒット地点のワールド座標。</param>
        /// <param name="samplePoint">基準点となった足裏のワールド座標。</param>
        /// <param name="lowestSolePoint">サンプリング時点の最も低い足裏座標。</param>
        public SampleResult(
            bool hasHit,
            float heightOffset,
            Vector3 groundNormal,
            float swingFactor,
            Vector3 hitPoint,
            Vector3 samplePoint,
            Vector3 lowestSolePoint)
        {
            HasHit = hasHit;
            HeightOffset = heightOffset;
            GroundNormal = groundNormal;
            SwingFactor = swingFactor;
            HitPoint = hitPoint;
            SamplePoint = samplePoint;
            LowestSolePoint = lowestSolePoint;
        }

        /// <summary>
        /// 未検出時のデフォルト結果を生成します。
        /// </summary>
        /// <returns>未検出状態のサンプリング結果。</returns>
        public static SampleResult CreateEmpty()
        {
            return new SampleResult(false, 0f, Vector3.up, 1f, Vector3.zero, Vector3.zero, Vector3.zero);
        }
    }

    /// <summary>足裏のサンプリング点数。</summary>
    private const int SAMPLE_POINT_COUNT = 5;

    /// <summary>刃キャッシュ時の中央サンプル点のインデックス。</summary>
    private const int BLADE_CENTER_INDEX = 2;

    /// <summary>靴底サンプリング時の中央サンプル点のインデックス。</summary>
    private const int SOLE_CENTER_INDEX = 4;

    /// <summary>法線平均時の中央点への重み倍率。</summary>
    private const float CENTER_NORMAL_WEIGHT = 2f;

    /// <summary>法線の平均化に含める最大高さからの許容差。</summary>
    private const float NORMAL_AVERAGE_HEIGHT_TOLERANCE = 0.05f;

    /// <summary>ベクトル正規化の最小二乗長。</summary>
    private const float MIN_SQR_MAGNITUDE = 0.0001f;

    /// <summary>足首ローカル空間における刃の最下点キャッシュ。</summary>
    private Vector3[] m_bladeLocalPoints;

    /// <summary>回転前のサンプリング点バッファ。</summary>
    private readonly Vector3[] m_samplePointsBuffer = new Vector3[SAMPLE_POINT_COUNT];

    /// <summary>足首回転後のサンプリング点バッファ。</summary>
    private readonly Vector3[] m_rotatedSamplePointsBuffer = new Vector3[SAMPLE_POINT_COUNT];

    /// <summary>各点のヒット有無バッファ。</summary>
    private readonly bool[] m_hitFlagsBuffer = new bool[SAMPLE_POINT_COUNT];

    /// <summary>各点の有効ヒット高さバッファ。</summary>
    private readonly float[] m_hitHeightsBuffer = new float[SAMPLE_POINT_COUNT];

    /// <summary>各点のヒット法線バッファ。</summary>
    private readonly Vector3[] m_hitNormalsBuffer = new Vector3[SAMPLE_POINT_COUNT];

    /// <summary>各点のヒット座標バッファ。</summary>
    private readonly Vector3[] m_hitPointsBuffer = new Vector3[SAMPLE_POINT_COUNT];

    /// <summary>刃の接地点がキャッシュ済みかどうかを取得します。</summary>
    public bool HasBladeCache => m_bladeLocalPoints != null;

    /// <summary>
    /// 刃のメッシュを前後方向に分割し、各区間の最下点を足首座標系でキャッシュします。
    /// </summary>
    /// <param name="renderer">刃の SkinnedMeshRenderer。</param>
    /// <param name="ankleTransform">基準となる足首ボーン。</param>
    /// <param name="referenceForward">前後判定に使うキャラクターの前方ベクトル。</param>
    /// <returns>
    /// true：キャッシュに成功しました。
    /// false：メッシュまたは参照が無効なためキャッシュできませんでした。
    /// </returns>
    public bool CacheBladePoints(SkinnedMeshRenderer renderer, Transform ankleTransform, Vector3 referenceForward)
    {
        if (renderer == null || ankleTransform == null || renderer.sharedMesh == null || renderer.sharedMesh.vertexCount == 0)
        {
            return false;
        }

        // 初期姿勢のメッシュをベイクして頂点座標を取得する。
        Mesh bakedMesh = new Mesh();
        renderer.BakeMesh(bakedMesh, false);
        Vector3[] vertices = bakedMesh.vertices;

        if (Application.isPlaying)
        {
            Object.Destroy(bakedMesh);
        }
        else
        {
            Object.DestroyImmediate(bakedMesh);
        }

        if (vertices == null || vertices.Length == 0)
        {
            return false;
        }

        // 全頂点をワールド座標へ変換し、前後範囲と最下点を調べる。
        float minForwardDistance = float.PositiveInfinity;
        float maxForwardDistance = float.NegativeInfinity;
        int lowestVertexIndex = 0;

        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = renderer.transform.TransformPoint(vertices[i]);
            float forwardDistance = Vector3.Dot(vertices[i] - ankleTransform.position, referenceForward);

            if (forwardDistance < minForwardDistance)
            {
                minForwardDistance = forwardDistance;
            }

            if (forwardDistance > maxForwardDistance)
            {
                maxForwardDistance = forwardDistance;
            }

            if (vertices[i].y < vertices[lowestVertexIndex].y)
            {
                lowestVertexIndex = i;
            }
        }

        // 前後を等分割し、各区間で最も低い頂点を選ぶ。
        int[] binLowestIndices = new int[SAMPLE_POINT_COUNT];
        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            binLowestIndices[i] = -1;
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            float forwardDistance = Vector3.Dot(vertices[i] - ankleTransform.position, referenceForward);
            float normalizedPosition = Mathf.InverseLerp(minForwardDistance, maxForwardDistance, forwardDistance);
            int binIndex = Mathf.Min(SAMPLE_POINT_COUNT - 1, (int)(SAMPLE_POINT_COUNT * normalizedPosition));

            if (binLowestIndices[binIndex] < 0 || vertices[i].y < vertices[binLowestIndices[binIndex]].y)
            {
                binLowestIndices[binIndex] = i;
            }
        }

        // 足首ローカル座標として保存する。
        m_bladeLocalPoints = new Vector3[SAMPLE_POINT_COUNT];
        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            int targetIndex = binLowestIndices[i] >= 0 ? binLowestIndices[i] : lowestVertexIndex;
            m_bladeLocalPoints[i] = ankleTransform.InverseTransformPoint(vertices[targetIndex]);
        }

        return true;
    }

    /// <summary>
    /// 現在のボーン姿勢における足裏（または刃）の最下点ワールド座標を取得します。
    /// </summary>
    /// <param name="ankleTransform">足首ボーン。</param>
    /// <param name="toesTransform">つま先ボーン（任意）。</param>
    /// <param name="referenceForward">フォールバック用の前方ベクトル。</param>
    /// <param name="footSoleOffset">足首から靴底までのオフセット距離。</param>
    /// <param name="heelLength">足首からかかとまでの距離。</param>
    /// <param name="soleHalfWidth">足裏の半幅。</param>
    /// <returns>現在の姿勢における足裏最下点のワールド座標。</returns>
    public Vector3 CalculateCurrentLowestSolePoint(
        Transform ankleTransform,
        Transform toesTransform,
        Vector3 referenceForward,
        float footSoleOffset,
        float heelLength,
        float soleHalfWidth)
    {
        if (ankleTransform == null)
        {
            return Vector3.zero;
        }

        return BuildSamplePoints(
            ankleTransform,
            toesTransform,
            referenceForward,
            footSoleOffset,
            heelLength,
            soleHalfWidth,
            out _);
    }

    /// <summary>
    /// 足首を坂道法線へ回転させた後の厳密な接地点座標から、地面との高さ差分と法線を算出します。
    /// </summary>
    /// <param name="ankleTransform">足首ボーン。</param>
    /// <param name="toesTransform">つま先ボーン（任意）。</param>
    /// <param name="characterPosition">キャラクター本体のワールド位置。</param>
    /// <param name="referenceForward">キャラクターの前方ベクトル。</param>
    /// <param name="capsuleBottomY">キャラクターの基準床面（カプセル底面）Y 座標。</param>
    /// <param name="groundLayerMask">地面判定に使うレイヤーマスク。</param>
    /// <param name="rayStartHeight">レイ開始位置の上方向オフセット。</param>
    /// <param name="rayDistance">足裏から下方向へのレイ探索距離。</param>
    /// <param name="footSoleOffset">足首から靴底までのオフセット距離。</param>
    /// <param name="heelLength">足首からかかとまでの距離。</param>
    /// <param name="soleHalfWidth">足裏の半幅。</param>
    /// <param name="groundHeightBias">接地高さの微調整オフセット。</param>
    /// <param name="maxCorrection">許容する最大上下補正量。</param>
    /// <param name="swingStartHeight">振り抜き（遊脚）とみなし始める足裏高さ。</param>
    /// <param name="swingEndHeight">完全に振り抜き（遊脚）とみなす足裏高さ。</param>
    /// <param name="swingGroundAvoidance">後方へ振り抜く足が地面にかすめそうなときの回避強度（0〜1）。</param>
    /// <param name="maxSlopeAngle">地面として許容する最大傾斜角（度）。</param>
    /// <param name="angleFadeRange">傾斜角上限手前のフェード範囲（度）。</param>
    /// <param name="effectiveRotationWeight">足首角度補正の有効ウェイト（0〜1）。</param>
    /// <param name="currentSmoothedNormal">現在ソルバーで適用中の補間済み地面法線。</param>
    /// <returns>サンプリング結果。</returns>
    public SampleResult SampleGround(
        Transform ankleTransform,
        Transform toesTransform,
        Vector3 characterPosition,
        Vector3 referenceForward,
        float capsuleBottomY,
        LayerMask groundLayerMask,
        float rayStartHeight,
        float rayDistance,
        float footSoleOffset,
        float heelLength,
        float soleHalfWidth,
        float groundHeightBias,
        float maxCorrection,
        float swingStartHeight,
        float swingEndHeight,
        float swingGroundAvoidance,
        float maxSlopeAngle,
        float angleFadeRange,
        float effectiveRotationWeight,
        Vector3 currentSmoothedNormal)
    {
        if (ankleTransform == null)
        {
            return SampleResult.CreateEmpty();
        }

        // 1. 現在の足裏（または刃）の5点と最下点を構築する。
        Vector3 lowestSolePoint = BuildSamplePoints(
            ankleTransform,
            toesTransform,
            referenceForward,
            footSoleOffset,
            heelLength,
            soleHalfWidth,
            out Vector3 footCenterPoint);

        // 2. アニメーション上の足の持ち上げ量（振り抜き度合い）を算出する。
        float footLiftHeight = Mathf.Max(0f, lowestSolePoint.y - capsuleBottomY);
        float swingFactor = Mathf.InverseLerp(swingStartHeight, Mathf.Max(swingStartHeight + 0.001f, swingEndHeight), footLiftHeight);
        float groundContactWeight = 1f - swingFactor;

        // 3. 1回目のレイキャストで足元の地面法線を検出する。
        float totalRayLength = rayStartHeight + rayDistance;
        if (!ProbePoints(m_samplePointsBuffer, rayStartHeight, totalRayLength, groundLayerMask, groundHeightBias, maxSlopeAngle, out float highestHitY, out int highestHitIndex))
        {
            return SampleResult.CreateEmpty();
        }

        int centerIndex = m_bladeLocalPoints != null ? BLADE_CENTER_INDEX : SOLE_CENTER_INDEX;
        Vector3 averagedNormal = CalculateWeightedAveragedNormal(highestHitY, m_hitNormalsBuffer[highestHitIndex], centerIndex, maxSlopeAngle);

        // 4. 実際に適用される補間済み法線を使って足首中心で5点を厳密に事前回転する。
        Vector3 rotationNormal = currentSmoothedNormal.sqrMagnitude >= MIN_SQR_MAGNITUDE
            ? currentSmoothedNormal.normalized
            : averagedNormal;

        float slopeAngle = Vector3.Angle(Vector3.up, rotationNormal);
        float slopeSafeWeight = CalculateAngleWeight(slopeAngle, maxSlopeAngle, angleFadeRange);
        float expectedSlopeWeight = Mathf.Clamp01(effectiveRotationWeight) * Mathf.SmoothStep(0f, 1f, groundContactWeight) * slopeSafeWeight;
        Quaternion expectedSlopeRotation = Quaternion.Slerp(
            Quaternion.identity,
            Quaternion.FromToRotation(Vector3.up, rotationNormal),
            expectedSlopeWeight);

        Vector3 anklePosition = ankleTransform.position;
        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            Vector3 relativeFromAnkle = m_samplePointsBuffer[i] - anklePosition;
            m_rotatedSamplePointsBuffer[i] = anklePosition + expectedSlopeRotation * relativeFromAnkle;
        }

        // 5. 回転後の厳密な5点から2回目のレイキャストを行い、回転後の刃が地面へぴったり接するための移動量を算出する。
        bool hasRotatedHit = ProbePoints(
            m_rotatedSamplePointsBuffer,
            rayStartHeight,
            totalRayLength,
            groundLayerMask,
            groundHeightBias,
            maxSlopeAngle,
            out float rotatedHighestHitY,
            out int rotatedHighestHitIndex);

        Vector3[] activeSamplePoints = hasRotatedHit ? m_rotatedSamplePointsBuffer : m_samplePointsBuffer;
        if (hasRotatedHit)
        {
            averagedNormal = CalculateWeightedAveragedNormal(rotatedHighestHitY, m_hitNormalsBuffer[rotatedHighestHitIndex], centerIndex, maxSlopeAngle);
        }

        // 回転後の5点それぞれについて、地面上面に一致させるための必要上下移動量を求める。
        float maxExactDelta = float.NegativeInfinity;
        int representativeIndex = -1;

        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            if (!m_hitFlagsBuffer[i])
            {
                continue;
            }

            float requiredDelta = m_hitHeightsBuffer[i] - activeSamplePoints[i].y;
            if (requiredDelta > maxExactDelta)
            {
                maxExactDelta = requiredDelta;
                representativeIndex = i;
            }
        }

        if (representativeIndex < 0)
        {
            return SampleResult.CreateEmpty();
        }

        // 6. 上方向（めり込み回避）と下方向（低い地面への接地）を分けて最終オフセットを算出する。
        float finalOffset;
        if (maxExactDelta >= 0f)
        {
            // 後方へ振り抜いている足のみソフト回避を適用し、接地足・前足は 100% めり込みを防ぐ。
            bool isBehindCharacter = Vector3.Dot(footCenterPoint - characterPosition, referenceForward) < 0f;
            float penetrationWeight = isBehindCharacter
                ? Mathf.Lerp(1f, Mathf.Clamp01(swingGroundAvoidance), swingFactor)
                : 1f;

            finalOffset = Mathf.Clamp(maxExactDelta * penetrationWeight, 0f, maxCorrection);
        }
        else
        {
            // 接地時はそのまま地面まで下げ、振り抜き時は持ち上げ量を保って引き下げない。
            float liftAllowance = footLiftHeight * Mathf.SmoothStep(0f, 1f, swingFactor);
            float adjustedDownDelta = Mathf.Min(0f, maxExactDelta + liftAllowance);
            finalOffset = Mathf.Clamp(adjustedDownDelta, -maxCorrection, 0f) * groundContactWeight;
        }

        return new SampleResult(
            true,
            finalOffset,
            averagedNormal,
            swingFactor,
            m_hitPointsBuffer[representativeIndex],
            activeSamplePoints[representativeIndex],
            lowestSolePoint);
    }

    /// <summary>
    /// 指定された5点配列から下向きにレイキャストし、有効なヒット結果をバッファへ格納します。
    /// </summary>
    /// <returns>
    /// true：1点以上地面にヒットしました。
    /// false：有効な地面ヒットがありませんでした。
    /// </returns>
    private bool ProbePoints(
        Vector3[] samplePoints,
        float rayStartHeight,
        float totalRayLength,
        LayerMask groundLayerMask,
        float groundHeightBias,
        float maxSlopeAngle,
        out float highestHitY,
        out int highestHitIndex)
    {
        highestHitY = float.NegativeInfinity;
        highestHitIndex = -1;

        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            m_hitFlagsBuffer[i] = false;
            Vector3 samplePoint = samplePoints[i];
            Vector3 rayOrigin = samplePoint + Vector3.up * rayStartHeight;

            if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, totalRayLength, groundLayerMask, QueryTriggerInteraction.Ignore))
            {
                continue;
            }

            float slopeAngle = Vector3.Angle(Vector3.up, hit.normal);
            if (slopeAngle > maxSlopeAngle)
            {
                continue;
            }

            float effectiveHitY = hit.point.y + groundHeightBias;
            m_hitFlagsBuffer[i] = true;
            m_hitHeightsBuffer[i] = effectiveHitY;
            m_hitNormalsBuffer[i] = hit.normal;
            m_hitPointsBuffer[i] = hit.point;

            if (effectiveHitY > highestHitY)
            {
                highestHitY = effectiveHitY;
                highestHitIndex = i;
            }
        }

        return highestHitIndex >= 0;
    }

    /// <summary>
    /// 5点のサンプリング座標を算出し、最も低い足裏座標と水平中心座標を返します。
    /// </summary>
    private Vector3 BuildSamplePoints(
        Transform ankleTransform,
        Transform toesTransform,
        Vector3 referenceForward,
        float footSoleOffset,
        float heelLength,
        float soleHalfWidth,
        out Vector3 footCenterPoint)
    {
        // 刃キャッシュがある場合は刃の最下点を使う。
        if (m_bladeLocalPoints != null)
        {
            Vector3 lowestPoint = Vector3.zero;
            float lowestY = float.PositiveInfinity;
            Vector3 sum = Vector3.zero;

            for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
            {
                Vector3 worldPoint = ankleTransform.TransformPoint(m_bladeLocalPoints[i]);
                m_samplePointsBuffer[i] = worldPoint;
                sum += worldPoint;

                if (worldPoint.y < lowestY)
                {
                    lowestY = worldPoint.y;
                    lowestPoint = worldPoint;
                }
            }

            footCenterPoint = sum / SAMPLE_POINT_COUNT;
            return lowestPoint;
        }

        // 刃がない場合は靴底（かかと左右・つま先左右・中央）を算出する。
        Vector3 anklePosition = ankleTransform.position;
        Vector3 toesPosition = toesTransform != null
            ? toesTransform.position
            : anklePosition + referenceForward * heelLength;

        Vector3 footForward = Vector3.ProjectOnPlane(toesPosition - anklePosition, Vector3.up);
        if (footForward.sqrMagnitude < MIN_SQR_MAGNITUDE)
        {
            footForward = Vector3.ProjectOnPlane(referenceForward, Vector3.up);
        }

        footForward = footForward.sqrMagnitude >= MIN_SQR_MAGNITUDE ? footForward.normalized : Vector3.forward;

        Vector3 heelPosition = anklePosition - footForward * heelLength;
        Vector3 sideOffset = Vector3.Cross(Vector3.up, footForward) * soleHalfWidth;
        float soleY = anklePosition.y - footSoleOffset;

        m_samplePointsBuffer[0] = new Vector3(heelPosition.x + sideOffset.x, soleY, heelPosition.z + sideOffset.z);
        m_samplePointsBuffer[1] = new Vector3(heelPosition.x - sideOffset.x, soleY, heelPosition.z - sideOffset.z);
        m_samplePointsBuffer[2] = new Vector3(toesPosition.x + sideOffset.x, soleY, toesPosition.z + sideOffset.z);
        m_samplePointsBuffer[3] = new Vector3(toesPosition.x - sideOffset.x, soleY, toesPosition.z - sideOffset.z);
        m_samplePointsBuffer[4] = new Vector3((heelPosition.x + toesPosition.x) * 0.5f, soleY, (heelPosition.z + toesPosition.z) * 0.5f);

        footCenterPoint = m_samplePointsBuffer[4];
        return m_samplePointsBuffer[4];
    }

    /// <summary>
    /// 最高点から許容差以内にあるヒット点の法線を中央点優先で加重平均し、角度上限内へクランプします。
    /// </summary>
    private Vector3 CalculateWeightedAveragedNormal(float highestHitY, Vector3 fallbackNormal, int centerIndex, float maxSlopeAngle)
    {
        Vector3 normalSum = Vector3.zero;
        float totalWeight = 0f;

        for (int i = 0; i < SAMPLE_POINT_COUNT; i++)
        {
            if (!m_hitFlagsBuffer[i])
            {
                continue;
            }

            if (highestHitY - m_hitHeightsBuffer[i] <= NORMAL_AVERAGE_HEIGHT_TOLERANCE)
            {
                float pointWeight = i == centerIndex ? CENTER_NORMAL_WEIGHT : 1f;
                normalSum += m_hitNormalsBuffer[i] * pointWeight;
                totalWeight += pointWeight;
            }
        }

        Vector3 averagedNormal = totalWeight > 0f && normalSum.sqrMagnitude >= MIN_SQR_MAGNITUDE
            ? normalSum.normalized
            : fallbackNormal.normalized;

        float maxSlopeRadians = maxSlopeAngle * Mathf.Deg2Rad;
        return Vector3.RotateTowards(Vector3.up, averagedNormal, maxSlopeRadians, 0f).normalized;
    }

    /// <summary>
    /// 上限付近で滑らかに 1 から 0 へ減衰する重みを算出します。
    /// </summary>
    private static float CalculateAngleWeight(float angle, float limit, float fadeRange)
    {
        float fadeStart = Mathf.Max(0f, limit - fadeRange);
        return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeStart, limit, angle));
    }
}