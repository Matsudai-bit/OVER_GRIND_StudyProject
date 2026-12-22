using UnityEngine;

/// <summary>
/// 任意の関節数を持つ脚チェーンに対し、アニメーション姿勢を基準とした FABRIK による位置・回転 IK を計算します。
/// </summary>
public sealed class MultiJointChainIkSolver
{
    /// <summary>
    /// 接地中の足先回転をどのように地面へ固定するかを示す列挙型です。
    /// </summary>
    public enum FootRotationLockMode
    {
        /// <summary>位置のみ固定し、足先の回転はアニメーションのままにします。</summary>
        ROTATION_NONE,

        /// <summary>本体の Y 軸回転分だけを打ち消し、歩行の足首ピッチ動作を残したまま旋回滑りを防ぎます。</summary>
        ROTATION_YAW_ONLY,

        /// <summary>接地瞬間の足先ワールド回転を完全に固定します。</summary>
        ROTATION_FULL_WORLD
    }

    /// <summary>ゼロ除算および極小値判定用のイプシロン。</summary>
    private const float EPSILON = 0.0001f;

    /// <summary>FABRIK 収束判定の目標距離許容誤差（脚長比率）。</summary>
    private const float CONVERGENCE_RATIO = 0.001f;

    /// <summary>ソフトエクステンションの脚長比率。</summary>
    private const float SOFT_EXTENSION_RATIO = 0.015f;

    /// <summary>付け根から足先（エンドエフェクタ）までのボーン配列。</summary>
    private readonly Transform[] m_chainBones;

    /// <summary>各セグメントのボーン長バッファ。</summary>
    private readonly float[] m_segmentLengths;

    /// <summary>FABRIK 計算用の関節ワールド座標バッファ。</summary>
    private readonly Vector3[] m_jointPositions;

    /// <summary>IK 適用前の各ボーンのローカル回転。</summary>
    private readonly Quaternion[] m_savedLocalRotations;

    /// <summary>IK 適用後の目標ローカル回転バッファ。</summary>
    private readonly Quaternion[] m_solvedLocalRotations;

    /// <summary>現在フレームで IK 姿勢を書き込んだかどうか。</summary>
    private bool m_isPoseApplied;

    /// <summary>脚チェーンの合計長さ。</summary>
    private float m_totalChainLength;

    /// <summary>直近の IK 適用後の足先到達誤差（メートル）。</summary>
    private float m_lastReachError;

    /// <summary>チェーンが有効（2ボーン以上）かどうかを取得します。</summary>
    public bool IsValid => m_chainBones != null && m_chainBones.Length >= 2;

    /// <summary>付け根（ルート側）のボーンを取得します。</summary>
    public Transform RootBone => IsValid ? m_chainBones[0] : null;

    /// <summary>足先（エンドエフェクタ）のボーンを取得します。</summary>
    public Transform EndEffectorBone => IsValid ? m_chainBones[m_chainBones.Length - 1] : null;

    /// <summary>現在の脚チェーンの合計長さを取得します。</summary>
    public float TotalChainLength => m_totalChainLength;

    /// <summary>直近の足先到達誤差（メートル）を取得します。</summary>
    public float LastReachError => m_lastReachError;

    /// <summary>
    /// 付け根から足先までのボーン配列を指定して多関節 IK ソルバーを初期化します。
    /// </summary>
    /// <param name="chainBones">付け根から足先（末端）の順に並べたボーン配列。</param>
    public MultiJointChainIkSolver(Transform[] chainBones)
    {
        if (chainBones == null || chainBones.Length < 2)
        {
            return;
        }

        // null が含まれていないか検証する。
        for (int i = 0; i < chainBones.Length; i++)
        {
            if (chainBones[i] == null)
            {
                return;
            }
        }

        m_chainBones = chainBones;
        int boneCount = m_chainBones.Length;
        m_segmentLengths = new float[boneCount - 1];
        m_jointPositions = new Vector3[boneCount];
        m_savedLocalRotations = new Quaternion[boneCount];
        m_solvedLocalRotations = new Quaternion[boneCount];

        UpdateSegmentLengths();
    }

    /// <summary>
    /// 現在のボーン位置から各セグメント長と合計脚長を更新します。
    /// </summary>
    public void UpdateSegmentLengths()
    {
        if (!IsValid)
        {
            return;
        }

        float total = 0f;
        for (int i = 0; i < m_segmentLengths.Length; i++)
        {
            float length = Vector3.Distance(m_chainBones[i].position, m_chainBones[i + 1].position);
            m_segmentLengths[i] = length;
            total += length;
        }

        m_totalChainLength = total;
    }

    /// <summary>
    /// IK 適用直前のアニメーション姿勢を保存します。
    /// </summary>
    public void CaptureBasePose()
    {
        if (!IsValid)
        {
            return;
        }

        for (int i = 0; i < m_chainBones.Length; i++)
        {
            m_savedLocalRotations[i] = m_chainBones[i].localRotation;
        }

        m_isPoseApplied = true;
    }

    /// <summary>
    /// アニメーション姿勢を基準に FABRIK を解き、シリンダー破綻を防ぐ角度制限付きで脚姿勢を更新します。
    /// </summary>
    /// <param name="targetPosition">足先（エンドエフェクタ）の目標ワールド位置。</param>
    /// <param name="lockedFootWorldRotation">ロック瞬間の足先ワールド回転。</param>
    /// <param name="bodyYawDeltaDegrees">ロック時点からの本体 Y 軸回転差分（度）。</param>
    /// <param name="positionWeight">位置 IK の適用ウェイト（0〜1）。</param>
    /// <param name="rotationWeight">足先回転ロックの適用ウェイト（0〜1）。</param>
    /// <param name="rotationLockMode">足先回転の固定モード。</param>
    /// <param name="iterations">FABRIK の反復回数。</param>
    /// <param name="maxReachRatio">伸び切りカクつきを防ぐ最大リーチ比率（0.8〜0.995）。</param>
    /// <param name="maxJointDeltaAngle">1関節あたりに許容するアニメーション姿勢からの最大追加回転角（度）。</param>
    /// <param name="maxFootRotationDelta">足先ボーンに許容する最大追加回転角（度）。</param>
    /// <param name="poleHintTransform">任意の膝・関節向きヒント Transform（未指定可）。</param>
    /// <param name="polePullWeight">ポールヒントの引き寄せ強度（0〜1）。</param>
    public void SolveChainIk(
        Vector3 targetPosition,
        Quaternion lockedFootWorldRotation,
        float bodyYawDeltaDegrees,
        float positionWeight,
        float rotationWeight,
        FootRotationLockMode rotationLockMode,
        int iterations,
        float maxReachRatio,
        float maxJointDeltaAngle,
        float maxFootRotationDelta,
        Transform poleHintTransform,
        float polePullWeight)
    {
        if (!IsValid || !m_isPoseApplied)
        {
            return;
        }

        float clampedPosWeight = Mathf.Clamp01(positionWeight);
        float clampedRotWeight = Mathf.Clamp01(rotationWeight);

        if (clampedPosWeight <= EPSILON && clampedRotWeight <= EPSILON)
        {
            m_lastReachError = 0f;
            return;
        }

        // 現在のセグメント長と、アニメーション評価直後の関節座標を取得する。
        UpdateSegmentLengths();
        if (m_totalChainLength <= EPSILON)
        {
            m_lastReachError = 0f;
            return;
        }

        int lastIndex = m_chainBones.Length - 1;
        Quaternion baseEndWorldRotation = m_chainBones[lastIndex].rotation;

        for (int i = 0; i < m_chainBones.Length; i++)
        {
            m_jointPositions[i] = m_chainBones[i].position;
        }

        // 付け根からの最大リーチをソフトクランプして伸び切り時の急激なカクつきを防ぐ。
        Vector3 rootPosition = m_jointPositions[0];
        Vector3 rootToTarget = targetPosition - rootPosition;
        float rawDistance = rootToTarget.magnitude;
        float maxReach = m_totalChainLength * Mathf.Clamp(maxReachRatio, 0.5f, 0.999f);
        Vector3 clampedTarget = targetPosition;

        if (rawDistance > EPSILON)
        {
            float softReach = CalculateSoftClampedReach(rawDistance, maxReach);
            clampedTarget = rootPosition + (rootToTarget / rawDistance) * softReach;
        }

        // アニメーション姿勢の関節配置から FABRIK を反復し、元の逆関節やクモ脚の曲がり方を保って解く。
        if (clampedPosWeight > EPSILON)
        {
            RunFabrikIterations(rootPosition, clampedTarget, iterations, poleHintTransform, polePullWeight);

            // 親から子へ最小回転（ねじれ無し）を適用し、シリンダー保護のため各関節の回転変化角を制限する。
            for (int i = 0; i < lastIndex; i++)
            {
                Vector3 currentBoneDir = m_chainBones[i + 1].position - m_chainBones[i].position;
                Vector3 desiredBoneDir = m_jointPositions[i + 1] - m_chainBones[i].position;

                if (currentBoneDir.sqrMagnitude >= EPSILON * EPSILON && desiredBoneDir.sqrMagnitude >= EPSILON * EPSILON)
                {
                    Quaternion deltaWorldRot = Quaternion.FromToRotation(currentBoneDir.normalized, desiredBoneDir.normalized);
                    m_chainBones[i].rotation = deltaWorldRot * m_chainBones[i].rotation;

                    // アニメーション姿勢からの変化角を上限以内へ収める。
                    m_chainBones[i].localRotation = Quaternion.RotateTowards(
                        m_savedLocalRotations[i],
                        m_chainBones[i].localRotation,
                        maxJointDeltaAngle);
                }

                m_solvedLocalRotations[i] = m_chainBones[i].localRotation;
            }

            // 確定した各関節の回転へ位置ウェイトで一括ブレンドする。
            for (int i = 0; i < lastIndex; i++)
            {
                m_chainBones[i].localRotation = Quaternion.Slerp(
                    m_savedLocalRotations[i],
                    m_solvedLocalRotations[i],
                    clampedPosWeight);
            }
        }

        // 足先（エンドエフェクタ）の回転ロックを適用し、本体旋回時の足先滑りを防ぐ。
        ApplyFootRotationLock(
            lastIndex,
            baseEndWorldRotation,
            lockedFootWorldRotation,
            bodyYawDeltaDegrees,
            clampedRotWeight,
            rotationLockMode,
            maxFootRotationDelta);

        m_lastReachError = Vector3.Distance(m_chainBones[lastIndex].position, targetPosition);
    }

    /// <summary>
    /// 保存しておいたアニメーション姿勢をすべてのチェーンボーンへ復元します。
    /// </summary>
    public void RestorePose()
    {
        if (!m_isPoseApplied || !IsValid)
        {
            return;
        }

        for (int i = 0; i < m_chainBones.Length; i++)
        {
            m_chainBones[i].localRotation = m_savedLocalRotations[i];
        }

        m_isPoseApplied = false;
    }

    /// <summary>
    /// FABRIK の前後パスを反復して関節目標位置を算出します。
    /// </summary>
    private void RunFabrikIterations(
        Vector3 rootPosition,
        Vector3 targetPosition,
        int iterations,
        Transform poleHintTransform,
        float polePullWeight)
    {
        int lastIndex = m_jointPositions.Length - 1;
        float toleranceSqr = (m_totalChainLength * CONVERGENCE_RATIO) * (m_totalChainLength * CONVERGENCE_RATIO);
        int safeIterations = Mathf.Max(1, iterations);
        float clampedPoleWeight = Mathf.Clamp01(polePullWeight);

        for (int iter = 0; iter < safeIterations; iter++)
        {
            if ((m_jointPositions[lastIndex] - targetPosition).sqrMagnitude <= toleranceSqr)
            {
                break;
            }

            // 任意のポールヒントが指定されている場合、中間関節を軽くポール側へ寄せて関節反転を防ぐ。
            if (poleHintTransform != null && clampedPoleWeight > EPSILON && lastIndex >= 2)
            {
                Vector3 polePosition = poleHintTransform.position;
                for (int i = 1; i < lastIndex; i++)
                {
                    m_jointPositions[i] = Vector3.Lerp(m_jointPositions[i], polePosition, clampedPoleWeight * 0.25f);
                }
            }

            // Backward パス（足先から付け根方向へ引き寄せる）。
            m_jointPositions[lastIndex] = targetPosition;
            for (int i = lastIndex - 1; i >= 0; i--)
            {
                Vector3 direction = m_jointPositions[i] - m_jointPositions[i + 1];
                float length = direction.magnitude;
                if (length > EPSILON)
                {
                    m_jointPositions[i] = m_jointPositions[i + 1] + (direction / length) * m_segmentLengths[i];
                }
            }

            // Forward パス（付け根を元の位置へ固定して足先方向へ伸ばす）。
            m_jointPositions[0] = rootPosition;
            for (int i = 0; i < lastIndex; i++)
            {
                Vector3 direction = m_jointPositions[i + 1] - m_jointPositions[i];
                float length = direction.magnitude;
                if (length > EPSILON)
                {
                    m_jointPositions[i + 1] = m_jointPositions[i] + (direction / length) * m_segmentLengths[i];
                }
            }
        }
    }

    /// <summary>
    /// 足先（エンドエフェクタ）の回転ロックを適用します。
    /// </summary>
    private void ApplyFootRotationLock(
        int endIndex,
        Quaternion baseEndWorldRotation,
        Quaternion lockedFootWorldRotation,
        float bodyYawDeltaDegrees,
        float rotationWeight,
        FootRotationLockMode lockMode,
        float maxFootRotationDelta)
    {
        if (lockMode == FootRotationLockMode.ROTATION_NONE || rotationWeight <= EPSILON)
        {
            return;
        }

        // 親関節の最終姿勢に対するアニメーション本来の足先ワールド回転を基準にする。
        m_chainBones[endIndex].localRotation = m_savedLocalRotations[endIndex];
        Quaternion animatedWorldRotation = m_chainBones[endIndex].rotation;

        Quaternion targetWorldRotation;
        if (lockMode == FootRotationLockMode.ROTATION_YAW_ONLY)
        {
            // 本体が Y 軸回転した分だけを打ち消し、歩行中の足首のピッチ動作は維持する。
            Quaternion counterYawRotation = Quaternion.AngleAxis(-bodyYawDeltaDegrees, Vector3.up);
            targetWorldRotation = counterYawRotation * baseEndWorldRotation;
        }
        else
        {
            // ロック瞬間のワールド回転をそのまま維持する。
            targetWorldRotation = lockedFootWorldRotation;
        }

        // 足先回転を仮適用し、シリンダー保護のため最大変化角でクランプしてからウェイト補間する。
        m_chainBones[endIndex].rotation = targetWorldRotation;
        Quaternion clampedLocalRotation = Quaternion.RotateTowards(
            m_savedLocalRotations[endIndex],
            m_chainBones[endIndex].localRotation,
            maxFootRotationDelta);

        m_chainBones[endIndex].localRotation = Quaternion.Slerp(
            m_savedLocalRotations[endIndex],
            clampedLocalRotation,
            rotationWeight);
    }

    /// <summary>
    /// 脚が完全に伸び切る手前で滑らかに減衰するソフトクランプ距離を算出します。
    /// </summary>
    private static float CalculateSoftClampedReach(float targetDistance, float maxReach)
    {
        float softZone = maxReach * SOFT_EXTENSION_RATIO;
        float softStart = Mathf.Max(EPSILON, maxReach - softZone);

        if (targetDistance <= softStart || softZone <= EPSILON)
        {
            return Mathf.Min(targetDistance, maxReach);
        }

        float excess = targetDistance - softStart;
        return softStart + softZone * (1f - Mathf.Exp(-excess / softZone));
    }
}