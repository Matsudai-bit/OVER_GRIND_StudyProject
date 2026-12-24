using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// Timeline 上に配置するカメラシェイク用のクリップアセットです。
/// </summary>
[Serializable]
public class CameraShakeClip : PlayableAsset, ITimelineClipAsset
{
    /// <summary>
    /// カーブの開始時間（正規化）。
    /// </summary>
    private const float CURVE_START_TIME = 0f;

    /// <summary>
    /// カーブの終了時間（正規化）。
    /// </summary>
    private const float CURVE_END_TIME = 1f;

    /// <summary>
    /// カーブの既定値（倍率 1.0）。
    /// </summary>
    private const float DEFAULT_CURVE_VALUE = 1f;

    /// <summary>
    /// Timeline のキーフレームでアニメート可能なシェイク基本設定。
    /// </summary>
    [Tooltip("タイムラインのキーフレームでも制御可能なシェイク基本設定。")]
    [SerializeField]
    private CameraShakeBehaviour m_template = new CameraShakeBehaviour();

    /// <summary>
    /// クリップ内の時間軸（横軸 0〜1）に応じた Intensity の変化カーブ。
    /// </summary>
    [Header("Time Curves (0 = Start, 1 = End)")]
    [Tooltip("クリップの開始(0)から終了(1)までの強度カーブ。基準 Intensity に乗算されます。")]
    [SerializeField]
    private AnimationCurve m_intensityCurve = AnimationCurve.Linear(
        CURVE_START_TIME,
        DEFAULT_CURVE_VALUE,
        CURVE_END_TIME,
        DEFAULT_CURVE_VALUE);

    /// <summary>
    /// クリップ内の時間軸（横軸 0〜1）に応じた Frequency の変化カーブ。
    /// </summary>
    [Tooltip("クリップの開始(0)から終了(1)までの周波数カーブ。基準 Frequency に乗算されます。")]
    [SerializeField]
    private AnimationCurve m_frequencyCurve = AnimationCurve.Linear(
        CURVE_START_TIME,
        DEFAULT_CURVE_VALUE,
        CURVE_END_TIME,
        DEFAULT_CURVE_VALUE);

    /// <summary>
    /// ノイズのシード値。クリップごとに異なる揺れパターンにする場合に使用します。
    /// </summary>
    [Header("Random Seed")]
    [Tooltip("ノイズのシード値。クリップごとに揺れのパターンを変えたい場合に設定します。")]
    [SerializeField]
    private float m_seed = 0f;

    /// <summary>
    /// このクリップがサポートする Timeline 機能フラグを取得します。
    /// </summary>
    public ClipCaps clipCaps => ClipCaps.Blending | ClipCaps.Extrapolation;

    /// <summary>
    /// Inspector での変更時に未初期化カーブを既定値で補完します。
    /// </summary>
    private void OnValidate()
    {
        EnsureValidCurves();
    }

    /// <summary>
    /// PlayableGraph 用の CameraShakeBehaviour を生成します。
    /// </summary>
    /// <param name="graph">再生中の PlayableGraph。</param>
    /// <param name="owner">PlayableDirector を持つ GameObject。</param>
    /// <returns>生成された ScriptPlayable。</returns>
    public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
    {
        EnsureValidCurves();

        ScriptPlayable<CameraShakeBehaviour> playable = ScriptPlayable<CameraShakeBehaviour>.Create(graph, m_template);
        CameraShakeBehaviour behaviour = playable.GetBehaviour();

        if (behaviour != null)
        {
            behaviour.SetSeed(m_seed);
            behaviour.SetCurves(m_intensityCurve, m_frequencyCurve);
        }

        return playable;
    }

    /// <summary>
    /// カーブが null またはキー未設定の場合に既定の水平カーブを作成します。
    /// </summary>
    private void EnsureValidCurves()
    {
        if (m_intensityCurve == null || m_intensityCurve.length == 0)
        {
            m_intensityCurve = AnimationCurve.Linear(
                CURVE_START_TIME,
                DEFAULT_CURVE_VALUE,
                CURVE_END_TIME,
                DEFAULT_CURVE_VALUE);
        }

        if (m_frequencyCurve == null || m_frequencyCurve.length == 0)
        {
            m_frequencyCurve = AnimationCurve.Linear(
                CURVE_START_TIME,
                DEFAULT_CURVE_VALUE,
                CURVE_END_TIME,
                DEFAULT_CURVE_VALUE);
        }
    }
}