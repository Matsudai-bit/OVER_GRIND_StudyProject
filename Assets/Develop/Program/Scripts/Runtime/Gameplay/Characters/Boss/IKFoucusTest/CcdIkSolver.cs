using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// CCD（Cyclic Coordinate Descent）アルゴリズムを用いてボーンの IK 計算を行います。
/// </summary>
public class CcdIkSolver
{
    // ゼロベクトル判定用の最小二乗長さ
    private const float MIN_VECTOR_SQR_MAGNITUDE = 0.000001f;

    // 最小ウェイト値
    private const float MIN_WEIGHT = 0.0f;

    // 最大ウェイト値
    private const float MAX_WEIGHT = 1.0f;

    // 最大曲げ角度（制限なし扱い）
    private const float UNLIMITED_BEND_ANGLE = 180.0f;

    // IK 適用前のローカル回転を保持するキャッシュ配列
    private Quaternion[] m_baseLocalRotations = null;

    /// <summary>
    /// 指定されたモードで IK を計算し、ボーンの回転を更新します。
    /// </summary>
    /// <param name="boneSettings">親から子へ並んだボーン設定リスト。</param>
    /// <param name="tipTransform">先端位置または向きを表す Transform。</param>
    /// <param name="targetPosition">追従先のワールド座標。</param>
    /// <param name="solveMode">IK の解決モード。</param>
    /// <param name="localAimAxis">先端ボーンの基準となるローカル軸。</param>
    /// <param name="iterations">反復計算回数。</param>
    /// <param name="tolerance">収束とみなす許容誤差。</param>
    /// <param name="globalWeight">全体の IK 適用ウェイト（0.0 ～ 1.0）。</param>
    public void SolveIk(
        IReadOnlyList<IkBoneSetting> boneSettings,
        Transform tipTransform,
        Vector3 targetPosition,
        IkSolveMode solveMode,
        Vector3 localAimAxis,
        int iterations,
        float tolerance,
        float globalWeight)
    {
        // 入力値の安全確認と不要計算のスキップ
        if (boneSettings == null || boneSettings.Count == 0 || tipTransform == null)
        {
            return;
        }

        float clampedWeight = Mathf.Clamp(globalWeight, MIN_WEIGHT, MAX_WEIGHT);
        if (clampedWeight <= MIN_WEIGHT || iterations <= 0)
        {
            return;
        }

        // IK 適用直前の基準ローカル回転を記録
        CacheBaseLocalRotations(boneSettings);

        // モードに応じて IK 計算を実行
        if (solveMode == IkSolveMode.IK_MODE_POSITION)
        {
            SolvePositionIk(boneSettings, tipTransform, targetPosition, iterations, tolerance);
        }
        else
        {
            Vector3 normalizedAimAxis = GetNormalizedAimAxis(localAimAxis);
            SolveAimIk(boneSettings, tipTransform, targetPosition, normalizedAimAxis, iterations, tolerance);
        }

        // 全体のウェイトで元の姿勢とブレンド
        if (clampedWeight < MAX_WEIGHT)
        {
            ApplyGlobalWeight(boneSettings, clampedWeight);
        }
    }

    /// <summary>
    /// 先端位置をターゲット座標へ近づける CCD 位置 IK を計算します。
    /// </summary>
    private void SolvePositionIk(
        IReadOnlyList<IkBoneSetting> boneSettings,
        Transform tipTransform,
        Vector3 targetPosition,
        int iterations,
        float tolerance)
    {
        float toleranceSqr = tolerance * tolerance;
        int boneCount = boneSettings.Count;

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            // 先端が許容誤差内に到達していれば終了
            if ((tipTransform.position - targetPosition).sqrMagnitude <= toleranceSqr)
            {
                break;
            }

            // 末端側のボーンから根元へ向かって回転を調整
            for (int boneIndex = boneCount - 1; boneIndex >= 0; boneIndex--)
            {
                IkBoneSetting boneSetting = boneSettings[boneIndex];
                if (boneSetting == null || !boneSetting.IsValid() || boneSetting.Weight <= MIN_WEIGHT)
                {
                    continue;
                }

                Transform boneTransform = boneSetting.BoneTransform;
                Vector3 bonePosition = boneTransform.position;
                Vector3 toTip = tipTransform.position - bonePosition;
                Vector3 toTarget = targetPosition - bonePosition;

                // ベクトル長が極端に短い場合は計算不可のためスキップ
                if (toTip.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE ||
                    toTarget.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE)
                {
                    continue;
                }

                // 先端方向をターゲット方向へ一致させる差分回転を適用
                Quaternion deltaRotation = Quaternion.FromToRotation(toTip, toTarget);
                ApplyDeltaRotation(boneTransform, deltaRotation, boneSetting.Weight);

                // 基準姿勢からの最大曲げ角度を超えないよう制限
                ClampBoneRotation(boneTransform, m_baseLocalRotations[boneIndex], boneSetting.MaxBendAngle);
            }
        }
    }

    /// <summary>
    /// 先端の指定ローカル軸をターゲット座標へ向ける CCD エイム IK を計算します。
    /// </summary>
    private void SolveAimIk(
        IReadOnlyList<IkBoneSetting> boneSettings,
        Transform tipTransform,
        Vector3 targetPosition,
        Vector3 normalizedAimAxis,
        int iterations,
        float angleTolerance)
    {
        int boneCount = boneSettings.Count;

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            // 現在の先端向きと目標向きの角度差が許容範囲内なら終了
            Vector3 currentTipAim = tipTransform.TransformDirection(normalizedAimAxis);
            Vector3 targetDirection = targetPosition - tipTransform.position;
            if (targetDirection.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE)
            {
                break;
            }

            if (Vector3.Angle(currentTipAim, targetDirection) <= angleTolerance)
            {
                break;
            }

            // 根元から先端へ順にウェイト配分しながら回転させ、自然な弧を描くように向ける
            for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
            {
                IkBoneSetting boneSetting = boneSettings[boneIndex];
                if (boneSetting == null || !boneSetting.IsValid() || boneSetting.Weight <= MIN_WEIGHT)
                {
                    continue;
                }

                Vector3 currentAimDirection = tipTransform.TransformDirection(normalizedAimAxis);
                Vector3 toTargetDirection = targetPosition - tipTransform.position;

                if (currentAimDirection.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE ||
                    toTargetDirection.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE)
                {
                    continue;
                }

                // 先端の向きをターゲット方向へ向ける差分回転を適用
                Transform boneTransform = boneSetting.BoneTransform;
                Quaternion deltaRotation = Quaternion.FromToRotation(currentAimDirection, toTargetDirection);
                ApplyDeltaRotation(boneTransform, deltaRotation, boneSetting.Weight);

                // 基準姿勢からの最大曲げ角度を超えないよう制限
                ClampBoneRotation(boneTransform, m_baseLocalRotations[boneIndex], boneSetting.MaxBendAngle);
            }
        }
    }

    /// <summary>
    /// IK 適用前のローカル回転を配列へキャッシュします。
    /// </summary>
    private void CacheBaseLocalRotations(IReadOnlyList<IkBoneSetting> boneSettings)
    {
        int boneCount = boneSettings.Count;
        if (m_baseLocalRotations == null || m_baseLocalRotations.Length < boneCount)
        {
            m_baseLocalRotations = new Quaternion[boneCount];
        }

        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                m_baseLocalRotations[boneIndex] = boneSetting.BoneTransform.localRotation;
            }
            else
            {
                m_baseLocalRotations[boneIndex] = Quaternion.identity;
            }
        }
    }

    /// <summary>
    /// 差分回転をウェイトに応じてボーンへ適用します。
    /// </summary>
    private void ApplyDeltaRotation(Transform boneTransform, Quaternion deltaRotation, float weight)
    {
        Quaternion weightedDelta = weight < MAX_WEIGHT
            ? Quaternion.Slerp(Quaternion.identity, deltaRotation, weight)
            : deltaRotation;

        boneTransform.rotation = weightedDelta * boneTransform.rotation;
    }

    /// <summary>
    /// 元のローカル回転から指定角度以内にボーンのローカル回転を制限します。
    /// </summary>
    private void ClampBoneRotation(Transform boneTransform, Quaternion baseLocalRotation, float maxBendAngle)
    {
        if (maxBendAngle >= UNLIMITED_BEND_ANGLE)
        {
            return;
        }

        float currentAngle = Quaternion.Angle(baseLocalRotation, boneTransform.localRotation);
        if (currentAngle > maxBendAngle)
        {
            boneTransform.localRotation = Quaternion.RotateTowards(
                baseLocalRotation,
                boneTransform.localRotation,
                maxBendAngle);
        }
    }

    /// <summary>
    /// 全体の IK ウェイトを使用して、元の姿勢と IK 計算後の姿勢を補間します。
    /// </summary>
    private void ApplyGlobalWeight(IReadOnlyList<IkBoneSetting> boneSettings, float globalWeight)
    {
        int boneCount = boneSettings.Count;
        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = boneSettings[boneIndex];
            if (boneSetting == null || !boneSetting.IsValid())
            {
                continue;
            }

            Transform boneTransform = boneSetting.BoneTransform;
            boneTransform.localRotation = Quaternion.Slerp(
                m_baseLocalRotations[boneIndex],
                boneTransform.localRotation,
                globalWeight);
        }
    }

    /// <summary>
    /// 安全に正規化されたエイム軸を取得します。
    /// </summary>
    private Vector3 GetNormalizedAimAxis(Vector3 localAimAxis)
    {
        if (localAimAxis.sqrMagnitude < MIN_VECTOR_SQR_MAGNITUDE)
        {
            return Vector3.forward;
        }

        return localAimAxis.normalized;
    }
}