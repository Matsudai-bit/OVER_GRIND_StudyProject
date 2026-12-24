using UnityEngine;

/// <summary>
/// 片脚のボーン参照を管理し、解析的 2-Bone IK と坂道に合わせた足首回転を計算します。
/// </summary>
public sealed class TwoBoneLegIkSolver
{
    /// <summary>ゼロ除算および極小値判定用のイプシロン。</summary>
    private const float EPSILON = 0.0001f;

    /// <summary>位置 IK の影響を滑らかにゼロへ収束させるフェード範囲。</summary>
    private const float POSITION_OFFSET_FADE_RANGE = 0.004f;

    /// <summary>脚が完全に伸び切る手前で減速させるソフトエクステンションの脚長比率。</summary>
    private const float SOFT_EXTENSION_RATIO = 0.006f;

    /// <summary>物理的な破綻を防ぐ膝の最大許容曲げ角度（度）。</summary>
    private const float ABSOLUTE_MAX_KNEE_BEND = 165f;

    /// <summary>アニメーション側の膝向きを採用し始める膝曲げ角度（度）。</summary>
    private const float KNEE_POLE_MIN_ANGLE = 10f;

    /// <summary>アニメーション側の膝向きを完全に採用する膝曲げ角度（度）。</summary>
    private const float KNEE_POLE_FULL_ANGLE = 28f;

    /// <summary>つま先方向を膝ヒントとして採用するための最小前方内積。</summary>
    private const float MIN_TOES_FORWARD_DOT = 0.25f;

    /// <summary>平地復帰とみなして法線デッドゾーンを解除する傾斜角度閾値（度）。</summary>
    private const float FLAT_GROUND_ANGLE_THRESHOLD = 0.5f;

    /// <summary>ゼロ復帰とみなしてオフセットデッドゾーンを解除する閾値。</summary>
    private const float ZERO_OFFSET_RETURN_THRESHOLD = 0.001f;

    /// <summary>股関節ボーン。</summary>
    private readonly Transform m_hipTransform;

    /// <summary>膝ボーン。</summary>
    private readonly Transform m_kneeTransform;

    /// <summary>足首ボーン。</summary>
    private readonly Transform m_ankleTransform;

    /// <summary>つま先ボーン（任意）。</summary>
    private readonly Transform m_toesTransform;

    /// <summary>IK 適用前の股関節ローカル回転。</summary>
    private Quaternion m_savedHipLocalRotation;

    /// <summary>IK 適用前の膝ローカル回転。</summary>
    private Quaternion m_savedKneeLocalRotation;

    /// <summary>IK 適用前の足首ローカル回転。</summary>
    private Quaternion m_savedAnkleLocalRotation;

    /// <summary>IK 適用前の足首ワールド回転。</summary>
    private Quaternion m_baseAnkleWorldRotation;

    /// <summary>IK 適用前の膝曲げ角度（度）。</summary>
    private float m_baseKneeBendAngle;

    /// <summary>現在フレームで IK 姿勢を書き込んだかどうか。</summary>
    private bool m_isPoseApplied;

    /// <summary>デッドゾーン通過後の高さ目標値。</summary>
    private float m_targetOffset;

    /// <summary>2段フィルタの1段目高さオフセット。</summary>
    private float m_intermediateOffset;

    /// <summary>最終補間済みの高さオフセット。</summary>
    private float m_filteredOffset;

    /// <summary>デッドゾーン通過後の地面法線目標値。</summary>
    private Vector3 m_targetNormal = Vector3.up;

    /// <summary>2段フィルタの1段目地面法線。</summary>
    private Vector3 m_intermediateNormal = Vector3.up;

    /// <summary>最終補間済みの地面法線。</summary>
    private Vector3 m_smoothedNormal = Vector3.up;

    /// <summary>補間済みの振り抜き（遊脚）係数。</summary>
    private float m_smoothedSwingFactor;

    /// <summary>補間済みの膝曲げ方向（ポールベクトル）。</summary>
    private Vector3 m_smoothedBendDirection;

    /// <summary>膝曲げ方向が初期化済みかどうか。</summary>
    private bool m_hasBendDirection;

    /// <summary>直近の位置 IK の安全重み。</summary>
    private float m_lastPositionSafeWeight = 1f;

    /// <summary>直近に適用された最終位置ウェイト。</summary>
    private float m_lastAppliedPositionWeight;

    /// <summary>直近に適用された最終足首角度ウェイト。</summary>
    private float m_lastAppliedRotationWeight;

    /// <summary>直近の IK 適用後の膝曲げ角度（度）。</summary>
    private float m_lastSolvedKneeBendAngle;

    /// <summary>直近の IK 適用後の股関節変化角度（度）。</summary>
    private float m_lastHipDeltaAngle;

    /// <summary>直近の IK 適用後の足首 Y 到達誤差（実測 Y − 目標 Y）。</summary>
    private float m_lastSolvedAnkleYError;

    /// <summary>股関節ボーンを取得します。</summary>
    public Transform HipTransform => m_hipTransform;

    /// <summary>膝ボーンを取得します。</summary>
    public Transform KneeTransform => m_kneeTransform;

    /// <summary>足首ボーンを取得します。</summary>
    public Transform AnkleTransform => m_ankleTransform;

    /// <summary>つま先ボーンを取得します。</summary>
    public Transform ToesTransform => m_toesTransform;

    /// <summary>必要な脚ボーンがすべて揃っているかどうかを取得します。</summary>
    public bool IsValid => m_hipTransform != null && m_kneeTransform != null && m_ankleTransform != null;

    /// <summary>補間済みの高さオフセットを取得します。</summary>
    public float FilteredOffset => m_filteredOffset;

    /// <summary>補間済みの地面法線を取得します。</summary>
    public Vector3 SmoothedNormal => m_smoothedNormal;

    /// <summary>補間済みの振り抜き（遊脚）係数を取得します。</summary>
    public float SmoothedSwingFactor => m_smoothedSwingFactor;

    /// <summary>直近の位置 IK の安全重みを取得します。</summary>
    public float LastPositionSafeWeight => m_lastPositionSafeWeight;

    /// <summary>直近に適用された最終位置ウェイトを取得します。</summary>
    public float LastAppliedPositionWeight => m_lastAppliedPositionWeight;

    /// <summary>直近に適用された最終足首角度ウェイトを取得します。</summary>
    public float LastAppliedRotationWeight => m_lastAppliedRotationWeight;

    /// <summary>直近の IK 適用後の膝曲げ角度（度）を取得します。</summary>
    public float LastSolvedKneeBendAngle => m_lastSolvedKneeBendAngle;

    /// <summary>直近の IK 適用後の股関節変化角度（度）を取得します。</summary>
    public float LastHipDeltaAngle => m_lastHipDeltaAngle;

    /// <summary>直近の IK 適用後の足首 Y 到達誤差（実測 Y − 目標 Y）を取得します。</summary>
    public float LastSolvedAnkleYError => m_lastSolvedAnkleYError;

    /// <summary>
    /// 足首ボーンから親階層をたどり、脚のボーンチェーンを構築します。
    /// </summary>
    /// <param name="ankleTransform">足首ボーン。</param>
    /// <param name="sideSuffix">左右を示すサフィックス（例："L", "R"）。</param>
    public TwoBoneLegIkSolver(Transform ankleTransform, string sideSuffix)
    {
        m_ankleTransform = ankleTransform;
        if (m_ankleTransform == null)
        {
            return;
        }

        string toesName = $"Toes_{sideSuffix}";
        string kneeName = $"Knee_{sideSuffix}";
        string hipName = $"Hip_{sideSuffix}";

        m_toesTransform = m_ankleTransform.Find(toesName);

        for (Transform parent = m_ankleTransform.parent; parent != null; parent = parent.parent)
        {
            if (parent.name == kneeName)
            {
                m_kneeTransform = parent;
            }
            else if (parent.name == hipName)
            {
                m_hipTransform = parent;
                break;
            }
        }
    }

    /// <summary>
    /// 段差昇降などで本体高さが急変した際、補間済みオフセットをシフトして連続性を保ちます。
    /// </summary>
    /// <param name="deltaY">オフセットへ加算する高さ変化量。</param>
    /// <param name="maxCorrection">クランプ用の最大補正量。</param>
    public void ShiftFilteredOffset(float deltaY, float maxCorrection)
    {
        m_targetOffset = Mathf.Clamp(m_targetOffset + deltaY, -maxCorrection, maxCorrection);
        m_intermediateOffset = Mathf.Clamp(m_intermediateOffset + deltaY, -maxCorrection, maxCorrection);
        m_filteredOffset = Mathf.Clamp(m_filteredOffset + deltaY, -maxCorrection, maxCorrection);
    }

    /// <summary>
    /// デッドゾーンと2段フィルタを用いて高さ・法線・振り抜き係数の目標値を滑らかに更新します。
    /// </summary>
    /// <param name="rawTargetOffset">生の目標高さ補正量。</param>
    /// <param name="rawTargetNormal">生の目標地面法線。</param>
    /// <param name="rawSwingFactor">生の振り抜き係数（0〜1）。</param>
    /// <param name="offsetDeadzone">高さノイズを無視するデッドゾーン幅。</param>
    /// <param name="normalDeadzoneAngle">法線ノイズを無視するデッドゾーン角度（度）。</param>
    /// <param name="maxAnkleAngularSpeed">地面法線追従の最大角速度（度/秒）。</param>
    /// <param name="positionRiseBlend">上方向への高さ補間率（0〜1）。</param>
    /// <param name="positionFallBlend">下方向への高さ補間率（0〜1）。</param>
    /// <param name="rotationBlend">法線の補間率（0〜1）。</param>
    /// <param name="swingBlend">振り抜き係数の補間率（0〜1）。</param>
    /// <param name="deltaTime">フレーム経過時間（秒）。</param>
    public void UpdateFilteredTargets(
        float rawTargetOffset,
        Vector3 rawTargetNormal,
        float rawSwingFactor,
        float offsetDeadzone,
        float normalDeadzoneAngle,
        float maxAnkleAngularSpeed,
        float positionRiseBlend,
        float positionFallBlend,
        float rotationBlend,
        float swingBlend,
        float deltaTime)
    {
        // 高さ目標の微小な揺れをデッドゾーンで抑制し、ゼロ復帰時は確実に 0 へ戻す。
        bool isReturningToZero = Mathf.Abs(rawTargetOffset) <= ZERO_OFFSET_RETURN_THRESHOLD;
        if (isReturningToZero || Mathf.Abs(rawTargetOffset - m_targetOffset) > offsetDeadzone)
        {
            m_targetOffset = rawTargetOffset;
        }

        // 2段指数フィルタで待機中や移動中の高周波な膝の揺れを滑らかに抑える。
        float firstStageBlend = m_targetOffset > m_intermediateOffset ? positionRiseBlend : positionFallBlend;
        m_intermediateOffset = Mathf.Lerp(m_intermediateOffset, m_targetOffset, Mathf.Clamp01(firstStageBlend));

        float secondStageBlend = m_intermediateOffset > m_filteredOffset ? positionRiseBlend : positionFallBlend;
        m_filteredOffset = Mathf.Lerp(m_filteredOffset, m_intermediateOffset, Mathf.Clamp01(secondStageBlend));

        // 法線目標の微小ノイズをデッドゾーンで抑制し、平地復帰時は確実に真上へ戻す。
        Vector3 safeNormal = rawTargetNormal.sqrMagnitude >= EPSILON * EPSILON ? rawTargetNormal.normalized : Vector3.up;
        bool isFlatGround = Vector3.Angle(Vector3.up, safeNormal) <= FLAT_GROUND_ANGLE_THRESHOLD;
        if (isFlatGround || Vector3.Angle(m_targetNormal, safeNormal) > normalDeadzoneAngle)
        {
            m_targetNormal = safeNormal;
        }

        // 2段 Slerp と最大角速度制限を組み合わせ、移動中の足首の震えを抑える。
        float clampedRotBlend = Mathf.Clamp01(rotationBlend);
        m_intermediateNormal = Vector3.Slerp(m_intermediateNormal, m_targetNormal, clampedRotBlend).normalized;
        Vector3 desiredNormal = Vector3.Slerp(m_smoothedNormal, m_intermediateNormal, clampedRotBlend).normalized;

        float maxStepRadians = Mathf.Max(1f, maxAnkleAngularSpeed) * Mathf.Deg2Rad * Mathf.Max(0f, deltaTime);
        m_smoothedNormal = Vector3.RotateTowards(m_smoothedNormal, desiredNormal, maxStepRadians, 0f).normalized;

        // 振り抜き係数を滑らかに補間する。
        m_smoothedSwingFactor = Mathf.Lerp(m_smoothedSwingFactor, Mathf.Clamp01(rawSwingFactor), Mathf.Clamp01(swingBlend));
    }

    /// <summary>
    /// 補間状態を初期値へリセットします。
    /// </summary>
    public void ResetFilterState()
    {
        m_targetOffset = 0f;
        m_intermediateOffset = 0f;
        m_filteredOffset = 0f;
        m_targetNormal = Vector3.up;
        m_intermediateNormal = Vector3.up;
        m_smoothedNormal = Vector3.up;
        m_smoothedSwingFactor = 0f;
        m_hasBendDirection = false;
        m_lastPositionSafeWeight = 1f;
        m_lastAppliedPositionWeight = 0f;
        m_lastAppliedRotationWeight = 0f;
        m_lastSolvedKneeBendAngle = 0f;
        m_lastHipDeltaAngle = 0f;
        m_lastSolvedAnkleYError = 0f;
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

        m_savedHipLocalRotation = m_hipTransform.localRotation;
        m_savedKneeLocalRotation = m_kneeTransform.localRotation;
        m_savedAnkleLocalRotation = m_ankleTransform.localRotation;
        m_baseAnkleWorldRotation = m_ankleTransform.rotation;
        m_baseKneeBendAngle = CalculateCurrentKneeBendAngle();
        m_isPoseApplied = true;
    }

    /// <summary>
    /// 段差・坂道に合わせた 2-Bone 位置 IK を股関節と膝へ適用します。
    /// </summary>
    /// <param name="heightOffset">腰移動後に足首へ必要な高さ補正量。</param>
    /// <param name="fallbackForward">脚が伸びているときに基準として使うキャラクター前方ベクトル。</param>
    /// <param name="kneePoleBlend">膝の曲げ方向を補間する割合（0〜1）。</param>
    /// <param name="maxKneeAddedBend">アニメーション姿勢から許容する膝の追加曲げ角度（度）。</param>
    /// <param name="maxHipCorrection">アニメーション姿勢から許容する股関節の追加回転角度（度）。</param>
    /// <param name="angleFadeRange">上限手前で補正を弱める角度範囲（度）。</param>
    /// <param name="positionWeight">外部指定の位置 IK ウェイト（0〜1）。</param>
    public void SolvePositionIk(
        float heightOffset,
        Vector3 fallbackForward,
        float kneePoleBlend,
        float maxKneeAddedBend,
        float maxHipCorrection,
        float angleFadeRange,
        float positionWeight)
    {
        if (!IsValid || !m_isPoseApplied)
        {
            return;
        }

        // 再計算にも対応できるよう、保存済みのアニメーション姿勢へ戻す。
        m_hipTransform.localRotation = m_savedHipLocalRotation;
        m_kneeTransform.localRotation = m_savedKneeLocalRotation;
        m_ankleTransform.localRotation = m_savedAnkleLocalRotation;

        // オフセットが極小の領域では ON/OFF でカクつかないよう 0〜1 へ滑らかにフェードさせる。
        float normalizedOffset = Mathf.InverseLerp(0f, POSITION_OFFSET_FADE_RANGE, Mathf.Abs(heightOffset));
        float offsetFadeWeight = Mathf.SmoothStep(0f, 1f, normalizedOffset);
        float effectiveInputWeight = Mathf.Clamp01(positionWeight) * offsetFadeWeight;

        if (effectiveInputWeight <= EPSILON)
        {
            m_lastPositionSafeWeight = 1f;
            m_lastAppliedPositionWeight = 0f;
            m_lastSolvedKneeBendAngle = m_baseKneeBendAngle;
            m_lastHipDeltaAngle = 0f;
            m_lastSolvedAnkleYError = -heightOffset;
            return;
        }

        // 余弦定理を用いて股関節から足首ターゲットまでの 2-Bone IK を解く。
        Vector3 hipPosition = m_hipTransform.position;
        Vector3 kneePosition = m_kneeTransform.position;
        Vector3 anklePosition = m_ankleTransform.position;
        Vector3 targetPosition = anklePosition + Vector3.up * heightOffset;

        Vector3 upperVector = kneePosition - hipPosition;
        Vector3 lowerVector = anklePosition - kneePosition;
        float upperLength = upperVector.magnitude;
        float lowerLength = lowerVector.magnitude;

        Vector3 hipToTarget = targetPosition - hipPosition;
        float targetDistance = hipToTarget.magnitude;

        if (targetDistance <= EPSILON || upperLength <= EPSILON || lowerLength <= EPSILON)
        {
            m_lastPositionSafeWeight = 1f;
            m_lastAppliedPositionWeight = 0f;
            m_lastSolvedAnkleYError = -heightOffset;
            return;
        }

        Vector3 targetAxis = hipToTarget / targetDistance;
        float minReach = Mathf.Abs(upperLength - lowerLength) + EPSILON;
        float maxReach = upperLength + lowerLength - EPSILON;

        // ソフトエクステンションにより脚が伸び切る付近での膝のカクつき（Knee Popping）を防止する。
        float clampedReach = CalculateSoftClampedReach(targetDistance, minReach, maxReach);

        float alongDistance = (upperLength * upperLength - lowerLength * lowerLength + clampedReach * clampedReach) / (2f * clampedReach);
        float bendHeight = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - alongDistance * alongDistance));

        // つま先方向とフレーム間補間を使い、待機中の膝が左右にブレない安定した曲げ方向を求める。
        Vector3 bendDirection = UpdateAndGetStableBendDirection(upperVector, targetAxis, fallbackForward, kneePoleBlend);
        Vector3 desiredUpperVector = targetAxis * alongDistance + bendDirection * bendHeight;

        // 股関節と膝へ仮の回転を適用する。
        m_hipTransform.rotation = Quaternion.FromToRotation(upperVector, desiredUpperVector) * m_hipTransform.rotation;

        Vector3 solvedKneePosition = m_kneeTransform.position;
        Vector3 currentLowerVector = m_ankleTransform.position - solvedKneePosition;
        Vector3 desiredLowerVector = hipPosition + targetAxis * clampedReach - solvedKneePosition;
        m_kneeTransform.rotation = Quaternion.FromToRotation(currentLowerVector, desiredLowerVector) * m_kneeTransform.rotation;

        // IK による追加変化量ベースで安全重みを算出して適用する。
        m_lastPositionSafeWeight = CalculatePositionSafeWeight(maxKneeAddedBend, maxHipCorrection, angleFadeRange);
        float finalWeight = effectiveInputWeight * m_lastPositionSafeWeight;
        m_lastAppliedPositionWeight = finalWeight;

        m_hipTransform.localRotation = Quaternion.Slerp(m_savedHipLocalRotation, m_hipTransform.localRotation, finalWeight);
        m_kneeTransform.localRotation = Quaternion.Slerp(m_savedKneeLocalRotation, m_kneeTransform.localRotation, finalWeight);

        // 診断用に目標足首 Y に対する実測誤差を記録する。
        m_lastSolvedAnkleYError = m_ankleTransform.position.y - targetPosition.y;
    }

    /// <summary>
    /// 坂道の法線に合わせた足首の角度補正を適用します。
    /// </summary>
    /// <param name="maxAnkleSlopeAngle">足首へ許容する最大傾斜角（度）。</param>
    /// <param name="angleFadeRange">上限手前で補正を弱める角度範囲（度）。</param>
    /// <param name="rotationWeight">外部指定の角度 IK ウェイト（0〜1）。</param>
    public void SolveAnkleRotationIk(
        float maxAnkleSlopeAngle,
        float angleFadeRange,
        float rotationWeight)
    {
        if (!IsValid || !m_isPoseApplied)
        {
            return;
        }

        // 股関節・膝の最終姿勢に対するアニメーション本来の足首回転を基準にする。
        m_ankleTransform.localRotation = m_savedAnkleLocalRotation;
        Quaternion animatedAnkleWorldRotation = m_ankleTransform.rotation;

        // 補間済みの振り抜き係数から滑らかな接地ウェイトを求める。
        float groundContactWeight = Mathf.SmoothStep(0f, 1f, 1f - m_smoothedSwingFactor);
        float slopeAngle = Vector3.Angle(Vector3.up, m_smoothedNormal);
        float slopeSafeWeight = CalculateAngleWeight(slopeAngle, maxAnkleSlopeAngle, angleFadeRange);
        float finalWeight = Mathf.Clamp01(rotationWeight) * groundContactWeight * slopeSafeWeight;
        m_lastAppliedRotationWeight = finalWeight;

        if (finalWeight <= EPSILON)
        {
            return;
        }

        // 元の足首姿勢に坂道法線分の傾きを乗せた目標回転へ補間する。
        Quaternion slopeRotation = Quaternion.FromToRotation(Vector3.up, m_smoothedNormal);
        Quaternion targetAnkleWorldRotation = slopeRotation * m_baseAnkleWorldRotation;
        m_ankleTransform.rotation = Quaternion.Slerp(animatedAnkleWorldRotation, targetAnkleWorldRotation, finalWeight);
    }

    /// <summary>
    /// 保存しておいたアニメーション姿勢を復元します。
    /// </summary>
    public void RestorePose()
    {
        if (!m_isPoseApplied || !IsValid)
        {
            return;
        }

        m_hipTransform.localRotation = m_savedHipLocalRotation;
        m_kneeTransform.localRotation = m_savedKneeLocalRotation;
        m_ankleTransform.localRotation = m_savedAnkleLocalRotation;
        m_isPoseApplied = false;
    }

    /// <summary>
    /// 脚が完全に伸び切る手前で滑らかに減衰するソフトクランプ距離を算出します。
    /// </summary>
    private static float CalculateSoftClampedReach(float targetDistance, float minReach, float maxReach)
    {
        if (targetDistance <= minReach)
        {
            return minReach;
        }

        float softZone = maxReach * SOFT_EXTENSION_RATIO;
        float softStart = Mathf.Max(minReach, maxReach - softZone);

        if (targetDistance <= softStart || softZone <= EPSILON)
        {
            return Mathf.Min(targetDistance, maxReach);
        }

        float excess = targetDistance - softStart;
        return softStart + softZone * (1f - Mathf.Exp(-excess / softZone));
    }

    /// <summary>
    /// つま先方向とフレーム間補間を用いて、膝がブレない安定した曲げ方向（単位ベクトル）を算出します。
    /// </summary>
    private Vector3 UpdateAndGetStableBendDirection(
        Vector3 upperVector,
        Vector3 targetAxis,
        Vector3 fallbackForward,
        float kneePoleBlend)
    {
        // つま先ボーンがある場合は、ハの字待機姿勢でも膝が内股にねじれないよう足の前方方向を基準にする。
        Vector3 referenceForward = fallbackForward;
        if (m_toesTransform != null)
        {
            Vector3 toesForward = Vector3.ProjectOnPlane(m_toesTransform.position - m_ankleTransform.position, Vector3.up);
            Vector3 bodyForward = Vector3.ProjectOnPlane(fallbackForward, Vector3.up);

            if (toesForward.sqrMagnitude >= EPSILON * EPSILON && bodyForward.sqrMagnitude >= EPSILON * EPSILON)
            {
                toesForward.Normalize();
                bodyForward.Normalize();
                if (Vector3.Dot(toesForward, bodyForward) >= MIN_TOES_FORWARD_DOT)
                {
                    referenceForward = toesForward;
                }
            }
        }

        Vector3 forwardHint = Vector3.ProjectOnPlane(referenceForward, targetAxis);
        if (forwardHint.sqrMagnitude < EPSILON * EPSILON)
        {
            forwardHint = Vector3.ProjectOnPlane(fallbackForward, targetAxis);
        }

        if (forwardHint.sqrMagnitude < EPSILON * EPSILON)
        {
            forwardHint = Vector3.Cross(targetAxis, Vector3.right);
            if (forwardHint.sqrMagnitude < EPSILON * EPSILON)
            {
                forwardHint = Vector3.Cross(targetAxis, Vector3.forward);
            }
        }

        forwardHint.Normalize();

        Vector3 targetBend = forwardHint;
        Vector3 animBend = Vector3.ProjectOnPlane(upperVector, targetAxis);
        float animBendWeight = Mathf.InverseLerp(KNEE_POLE_MIN_ANGLE, KNEE_POLE_FULL_ANGLE, m_baseKneeBendAngle);

        if (animBend.sqrMagnitude >= EPSILON * EPSILON && animBendWeight > 0f)
        {
            Vector3 normalizedAnimBend = animBend.normalized;
            if (Vector3.Dot(normalizedAnimBend, forwardHint) > 0f)
            {
                targetBend = Vector3.Slerp(forwardHint, normalizedAnimBend, animBendWeight).normalized;
            }
        }

        // 前フレームの膝向きを現在の脚軸平面へ投影し、滑らかに補間して 1 フレームの跳ねを防ぐ。
        if (!m_hasBendDirection)
        {
            m_smoothedBendDirection = targetBend;
            m_hasBendDirection = true;
            return m_smoothedBendDirection;
        }

        Vector3 projectedPrevious = Vector3.ProjectOnPlane(m_smoothedBendDirection, targetAxis);
        if (projectedPrevious.sqrMagnitude < EPSILON * EPSILON)
        {
            m_smoothedBendDirection = targetBend;
            return m_smoothedBendDirection;
        }

        m_smoothedBendDirection = Vector3.Slerp(projectedPrevious.normalized, targetBend, Mathf.Clamp01(kneePoleBlend)).normalized;
        return m_smoothedBendDirection;
    }

    /// <summary>
    /// 現在の股関節・膝・足首の位置から膝の曲げ角度を算出します。
    /// </summary>
    private float CalculateCurrentKneeBendAngle()
    {
        Vector3 upperVector = m_kneeTransform.position - m_hipTransform.position;
        Vector3 lowerVector = m_ankleTransform.position - m_kneeTransform.position;
        return Vector3.Angle(upperVector, lowerVector);
    }

    /// <summary>
    /// 膝の追加曲げ量と股関節の追加回転量から位置 IK の安全重みを算出します。
    /// </summary>
    private float CalculatePositionSafeWeight(float maxKneeAddedBend, float maxHipCorrection, float angleFadeRange)
    {
        float solvedKneeBend = CalculateCurrentKneeBendAngle();
        float addedKneeBend = Mathf.Max(0f, solvedKneeBend - m_baseKneeBendAngle);
        float hipDelta = Quaternion.Angle(m_savedHipLocalRotation, m_hipTransform.localRotation);

        m_lastSolvedKneeBendAngle = solvedKneeBend;
        m_lastHipDeltaAngle = hipDelta;

        float addedKneeWeight = CalculateAngleWeight(addedKneeBend, maxKneeAddedBend, angleFadeRange);
        float absoluteKneeWeight = addedKneeBend > 0f
            ? CalculateAngleWeight(solvedKneeBend, ABSOLUTE_MAX_KNEE_BEND, angleFadeRange)
            : 1f;
        float hipWeight = CalculateAngleWeight(hipDelta, maxHipCorrection, angleFadeRange);

        return Mathf.Min(addedKneeWeight, Mathf.Min(absoluteKneeWeight, hipWeight));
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