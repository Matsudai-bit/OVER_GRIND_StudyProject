using System;
using UnityEngine;

/// <summary>
/// IK 制御対象となる 1 ボーン分の設定データと基準ポーズを保持します。
/// </summary>
[Serializable]
public class IkBoneSetting
{
    // 最小ウェイト値
    private const float MIN_WEIGHT = 0.0f;

    // 最大ウェイト値
    private const float MAX_WEIGHT = 1.0f;

    // 最小曲げ角度（度）
    private const float MIN_BEND_ANGLE = 0.0f;

    // 最大曲げ角度（度）
    private const float MAX_BEND_ANGLE = 180.0f;

    // 制御対象のボーン Transform
    [SerializeField, Tooltip("IK で回転させるボーンを指定します。")]
    private Transform m_boneTransform = null;

    // このボーンに対する回転適用ウェイト（0.0 ～ 1.0）
    [SerializeField, Range(MIN_WEIGHT, MAX_WEIGHT), Tooltip("このボーンがどれだけターゲット方向へ回るかの強さです。")]
    private float m_weight = MAX_WEIGHT;

    // 元の姿勢からの最大許容曲げ角度（度）
    [SerializeField, Range(MIN_BEND_ANGLE, MAX_BEND_ANGLE), Tooltip("基準姿勢から曲げられる最大角度（度）です。")]
    private float m_maxBendAngle = MAX_BEND_ANGLE;

    // 記録された基準ローカル回転
    [SerializeField, HideInInspector]
    private Quaternion m_initialLocalRotation = Quaternion.identity;

    // 基準ローカル回転が記録済みかどうか
    [SerializeField, HideInInspector]
    private bool m_hasInitialLocalRotation = false;

    /// <summary>
    /// 制御対象のボーン Transform を取得します。
    /// </summary>
    public Transform BoneTransform => m_boneTransform;

    /// <summary>
    /// このボーンに対する回転適用ウェイトを取得します。
    /// </summary>
    public float Weight => m_weight;

    /// <summary>
    /// 元の姿勢からの最大許容曲げ角度（度）を取得します。
    /// </summary>
    public float MaxBendAngle => m_maxBendAngle;

    /// <summary>
    /// 記録された基準ローカル回転を取得します。
    /// </summary>
    public Quaternion InitialLocalRotation => m_initialLocalRotation;

    /// <summary>
    /// 基準ローカル回転が記録済みかどうかを取得します。
    /// </summary>
    public bool HasInitialLocalRotation => m_hasInitialLocalRotation;

    /// <summary>
    /// ボーン設定が有効かどうかを判定します。
    /// </summary>
    /// <returns>
    /// true：ボーンが設定されており有効です。
    /// false：ボーンが未設定のため無効です。
    /// </returns>
    public bool IsValid()
    {
        return m_boneTransform != null;
    }

    /// <summary>
    /// 制御対象のボーン Transform を設定します。
    /// </summary>
    /// <param name="boneTransform">設定するボーン Transform。</param>
    public void SetBoneTransform(Transform boneTransform)
    {
        m_boneTransform = boneTransform;
        m_hasInitialLocalRotation = false;
    }

    /// <summary>
    /// このボーンに対する回転適用ウェイトを設定します。
    /// </summary>
    /// <param name="weight">適用ウェイト（0.0 ～ 1.0）。</param>
    public void SetWeight(float weight)
    {
        m_weight = Mathf.Clamp(weight, MIN_WEIGHT, MAX_WEIGHT);
    }

    /// <summary>
    /// 元の姿勢からの最大許容曲げ角度（度）を設定します。
    /// </summary>
    /// <param name="maxBendAngle">最大許容曲げ角度（0.0 ～ 180.0）。</param>
    public void SetMaxBendAngle(float maxBendAngle)
    {
        m_maxBendAngle = Mathf.Clamp(maxBendAngle, MIN_BEND_ANGLE, MAX_BEND_ANGLE);
    }

    /// <summary>
    /// 現在のボーン姿勢を基準ローカル回転として記録します。
    /// </summary>
    public void CaptureInitialRotation()
    {
        if (m_boneTransform == null)
        {
            return;
        }

        m_initialLocalRotation = m_boneTransform.localRotation;
        m_hasInitialLocalRotation = true;
    }

    /// <summary>
    /// 基準ローカル回転が未記録の場合のみ、現在の姿勢を記録します。
    /// </summary>
    public void EnsureInitialRotationCaptured()
    {
        if (!m_hasInitialLocalRotation)
        {
            CaptureInitialRotation();
        }
    }

    /// <summary>
    /// 記録済みの基準ローカル回転へボーンを復元します。
    /// </summary>
    public void RestoreInitialRotation()
    {
        if (m_boneTransform == null || !m_hasInitialLocalRotation)
        {
            return;
        }

        m_boneTransform.localRotation = m_initialLocalRotation;
    }
}