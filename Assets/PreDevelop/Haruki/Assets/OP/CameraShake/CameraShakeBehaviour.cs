using System;
using UnityEngine;
using UnityEngine.Playables;

/// <summary>
/// Timeline 上でキーフレームおよびカーブ制御可能なカメラシェイクのパラメータと計算処理を提供します。
/// </summary>
[Serializable]
public class CameraShakeBehaviour : PlayableBehaviour
{
    /// <summary>
    /// 揺れの強度の初期値。
    /// </summary>
    private const float DEFAULT_INTENSITY = 1.0f;

    /// <summary>
    /// 揺れの周波数の初期値。
    /// </summary>
    private const float DEFAULT_FREQUENCY = 15.0f;

    /// <summary>
    /// カーブ未設定時に適用する既定の倍率。
    /// </summary>
    private const float DEFAULT_CURVE_MULTIPLIER = 1.0f;

    /// <summary>
    /// 周波数カーブを数値積分する際の分割数。
    /// </summary>
    private const int FREQUENCY_INTEGRATION_STEPS = 32;

    /// <summary>
    /// 台形積分で2点の平均を取るための係数。
    /// </summary>
    private const float TRAPEZOID_AVERAGE_FACTOR = 0.5f;

    /// <summary>
    /// PerlinNoise の出力（0〜1）を中央揃えするためのオフセット値。
    /// </summary>
    private const float NOISE_CENTER_OFFSET = 0.5f;

    /// <summary>
    /// PerlinNoise を -1〜1 の範囲にスケーリングするための倍率。
    /// </summary>
    private const float NOISE_RANGE_MULTIPLIER = 2.0f;

    /// <summary>
    /// 位置 X 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_POS_X = 11.3f;

    /// <summary>
    /// 位置 Y 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_POS_Y = 27.1f;

    /// <summary>
    /// 位置 Z 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_POS_Z = 43.7f;

    /// <summary>
    /// 回転 X 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_ROT_X = 61.9f;

    /// <summary>
    /// 回転 Y 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_ROT_Y = 83.3f;

    /// <summary>
    /// 回転 Z 軸用のノイズシードオフセット。
    /// </summary>
    private const float AXIS_SEED_STEP_ROT_Z = 107.7f;

    /// <summary>
    /// 揺れの基準強度。クリップ内の強度カーブと乗算して適用されます。
    /// </summary>
    [Tooltip("揺れの基準強度（0で無揺れ）。Intensity Curve の値と乗算されます。")]
    [Min(0f)]
    [SerializeField]
    private float m_intensity = DEFAULT_INTENSITY;

    /// <summary>
    /// 揺れの基準周波数。クリップ内の周波数カーブと乗算して適用されます。
    /// </summary>
    [Tooltip("揺れの基準周波数。Frequency Curve の値と乗算されます。")]
    [Min(0f)]
    [SerializeField]
    private float m_frequency = DEFAULT_FREQUENCY;

    /// <summary>
    /// カメラローカル空間における位置の最大揺れ幅。
    /// </summary>
    [Tooltip("位置の最大揺れ幅（カメラローカル空間）。")]
    [SerializeField]
    private Vector3 m_positionAmplitude = new Vector3(0.15f, 0.15f, 0.05f);

    /// <summary>
    /// カメラローカル空間における回転の最大揺れ角（度）。
    /// </summary>
    [Tooltip("回転の最大揺れ角（度単位・カメラローカル空間）。")]
    [SerializeField]
    private Vector3 m_rotationAmplitude = new Vector3(1.5f, 1.5f, 2.5f);

    /// <summary>
    /// クリップ単位で設定されるランダムシード値。
    /// </summary>
    [NonSerialized]
    private float m_seed;

    /// <summary>
    /// クリップ内の正規化時間（0〜1）に応じた強度の変化カーブ。
    /// </summary>
    [NonSerialized]
    private AnimationCurve m_intensityCurve;

    /// <summary>
    /// クリップ内の正規化時間（0〜1）に応じた周波数の変化カーブ。
    /// </summary>
    [NonSerialized]
    private AnimationCurve m_frequencyCurve;

    /// <summary>
    /// 基準の揺れ強度を取得します。
    /// </summary>
    public float Intensity => m_intensity;

    /// <summary>
    /// 基準の揺れ周波数を取得します。
    /// </summary>
    public float Frequency => m_frequency;

    /// <summary>
    /// 位置の最大揺れ幅を取得します。
    /// </summary>
    public Vector3 PositionAmplitude => m_positionAmplitude;

    /// <summary>
    /// 回転の最大揺れ角を取得します。
    /// </summary>
    public Vector3 RotationAmplitude => m_rotationAmplitude;

    /// <summary>
    /// ノイズ計算用のシード値を設定します。
    /// </summary>
    /// <param name="seed">クリップに設定されたシード値。</param>
    public void SetSeed(float seed)
    {
        m_seed = seed;
    }

    /// <summary>
    /// 強度および周波数の時間変化カーブを設定します。
    /// </summary>
    /// <param name="intensityCurve">強度の時間変化カーブ（横軸 0〜1）。</param>
    /// <param name="frequencyCurve">周波数の時間変化カーブ（横軸 0〜1）。</param>
    public void SetCurves(AnimationCurve intensityCurve, AnimationCurve frequencyCurve)
    {
        m_intensityCurve = intensityCurve;
        m_frequencyCurve = frequencyCurve;
    }

    /// <summary>
    /// 指定された経過時間における位置・回転のシェイクオフセットを算出します。
    /// </summary>
    /// <param name="elapsedTime">クリップ内の経過時間（秒）。</param>
    /// <param name="clipDuration">クリップ全体の長さ（秒）。</param>
    /// <param name="positionOffset">算出されたローカル位置オフセット。</param>
    /// <param name="rotationOffset">算出されたローカル回転オフセット（度）。</param>
    public void EvaluateShake(
        double elapsedTime,
        double clipDuration,
        out Vector3 positionOffset,
        out Vector3 rotationOffset)
    {
        float normalizedTime = CalculateNormalizedTime(elapsedTime, clipDuration);
        float intensityMultiplier = EvaluateNonNegativeCurve(m_intensityCurve, normalizedTime);
        float effectiveIntensity = m_intensity * intensityMultiplier;

        if (effectiveIntensity <= 0f)
        {
            positionOffset = Vector3.zero;
            rotationOffset = Vector3.zero;
            return;
        }

        // 周波数カーブを時間積分して滑らかなノイズ位相を求める
        float noiseTime = CalculateIntegratedNoiseTime(elapsedTime, clipDuration, normalizedTime);

        // 位置のノイズを各軸で算出する
        float posX = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_POS_X) * m_positionAmplitude.x * effectiveIntensity;
        float posY = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_POS_Y) * m_positionAmplitude.y * effectiveIntensity;
        float posZ = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_POS_Z) * m_positionAmplitude.z * effectiveIntensity;
        positionOffset = new Vector3(posX, posY, posZ);

        // 回転のノイズを各軸で算出する
        float rotX = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_ROT_X) * m_rotationAmplitude.x * effectiveIntensity;
        float rotY = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_ROT_Y) * m_rotationAmplitude.y * effectiveIntensity;
        float rotZ = CalculateSignedPerlinNoise(noiseTime, m_seed + AXIS_SEED_STEP_ROT_Z) * m_rotationAmplitude.z * effectiveIntensity;
        rotationOffset = new Vector3(rotX, rotY, rotZ);
    }

    /// <summary>
    /// クリップ内の経過時間を 0.0〜1.0 の正規化時間へ変換します。
    /// </summary>
    /// <param name="elapsedTime">クリップ内の経過時間（秒）。</param>
    /// <param name="clipDuration">クリップ全体の長さ（秒）。</param>
    /// <returns>0.0〜1.0 にクランプされた正規化時間。</returns>
    private float CalculateNormalizedTime(double elapsedTime, double clipDuration)
    {
        if (clipDuration <= 0.0)
        {
            return 0f;
        }

        return Mathf.Clamp01((float)(elapsedTime / clipDuration));
    }

    /// <summary>
    /// 周波数カーブを台形積分して、位相が逆行しないノイズ時間を算出します。
    /// </summary>
    /// <param name="elapsedTime">クリップ内の経過時間（秒）。</param>
    /// <param name="clipDuration">クリップ全体の長さ（秒）。</param>
    /// <param name="normalizedTime">0.0〜1.0 の正規化時間。</param>
    /// <returns>積算されたノイズ時間座標。</returns>
    private float CalculateIntegratedNoiseTime(double elapsedTime, double clipDuration, float normalizedTime)
    {
        if (m_frequency <= 0f || elapsedTime <= 0.0)
        {
            return 0f;
        }

        if (m_frequencyCurve == null || m_frequencyCurve.length == 0)
        {
            return (float)elapsedTime * m_frequency;
        }

        if (clipDuration <= 0.0)
        {
            float instantMultiplier = EvaluateNonNegativeCurve(m_frequencyCurve, normalizedTime);
            return (float)elapsedTime * m_frequency * instantMultiplier;
        }

        // 0 から現在の正規化時間までを台形則で積分する
        float stepNormalized = normalizedTime / FREQUENCY_INTEGRATION_STEPS;
        float integratedArea = 0f;
        float previousValue = EvaluateNonNegativeCurve(m_frequencyCurve, 0f);

        for (int i = 1; i <= FREQUENCY_INTEGRATION_STEPS; i++)
        {
            float sampleNormalizedTime = stepNormalized * i;
            float currentValue = EvaluateNonNegativeCurve(m_frequencyCurve, sampleNormalizedTime);
            integratedArea += (previousValue + currentValue) * TRAPEZOID_AVERAGE_FACTOR * stepNormalized;
            previousValue = currentValue;
        }

        float integratedTime = (float)clipDuration * m_frequency * integratedArea;

        // 外挿などでクリップ長を超えた場合は終端周波数で滑らかに継続させる
        if (elapsedTime > clipDuration)
        {
            float overflowSeconds = (float)(elapsedTime - clipDuration);
            float endFrequencyMultiplier = EvaluateNonNegativeCurve(m_frequencyCurve, 1f);
            integratedTime += overflowSeconds * m_frequency * endFrequencyMultiplier;
        }

        return integratedTime;
    }

    /// <summary>
    /// カーブを評価し、0 以上の安全な倍率値を返します。
    /// </summary>
    /// <param name="curve">評価対象のカーブ。</param>
    /// <param name="normalizedTime">0.0〜1.0 の正規化時間。</param>
    /// <returns>0 以上の評価値。カーブ未設定時は 1.0。</returns>
    private float EvaluateNonNegativeCurve(AnimationCurve curve, float normalizedTime)
    {
        if (curve == null || curve.length == 0)
        {
            return DEFAULT_CURVE_MULTIPLIER;
        }

        return Mathf.Max(0f, curve.Evaluate(normalizedTime));
    }

    /// <summary>
    /// -1.0〜1.0 の範囲に正規化した Perlin ノイズ値を計算します。
    /// </summary>
    /// <param name="noiseTime">ノイズの時間座標。</param>
    /// <param name="seedOffset">軸ごとのシードオフセット。</param>
    /// <returns>-1.0〜1.0 のノイズ値。</returns>
    private float CalculateSignedPerlinNoise(float noiseTime, float seedOffset)
    {
        float rawNoise = Mathf.PerlinNoise(noiseTime, seedOffset);
        return (rawNoise - NOISE_CENTER_OFFSET) * NOISE_RANGE_MULTIPLIER;
    }
}