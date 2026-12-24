using System;
using UnityEngine;

namespace MotionCurves
{
    /// <summary>1軸の移動・回転カーブと基準量を保持します。</summary>
    [Serializable]
    public sealed class MotionCurveAxis
    {
        // カーブ値の推奨下限。
        public const float RECOMMENDED_MIN = -1f;
        // カーブ値の推奨上限。
        public const float RECOMMENDED_MAX = 2f;
        // 浮動小数点の比較許容誤差。
        private const float EPSILON = 0.00001f;

        // 正規化時間を入力とするカーブ
        [SerializeField] private AnimationCurve m_curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        // 進行度型・往復変位型
        [SerializeField] private MotionCurveAxisMode m_mode = MotionCurveAxisMode.PROGRESS;
        // 進行度型：元の移動量。往復型：振幅。Unity単位（mまたはdeg）
        [SerializeField] private float m_referenceAmount;

        /// <summary>軸カーブ。</summary>
        public AnimationCurve Curve => m_curve;
        /// <summary>軸の評価方式。</summary>
        public MotionCurveAxisMode Mode => m_mode;
        /// <summary>元データの基準量（Unity単位）。</summary>
        public float ReferenceAmount => m_referenceAmount;
        /// <summary>元の終点差分。往復型は0。</summary>
        public float ReferenceDelta => m_mode == MotionCurveAxisMode.PROGRESS ? m_referenceAmount : 0f;

        /// <summary>線形の進行度を持つ軸を作成します。</summary>
        public MotionCurveAxis() { }

        /// <summary>指定されたカーブを複製して軸を作成します。</summary>
        /// <param name="curve">正規化時間のカーブ。</param>
        /// <param name="mode">評価方式。</param>
        /// <param name="referenceAmount">Unity単位の基準量。</param>
        public MotionCurveAxis(AnimationCurve curve, MotionCurveAxisMode mode, float referenceAmount)
        {
            m_curve = curve == null ? null : CloneCurve(curve);
            m_mode = mode;
            m_referenceAmount = referenceAmount;
        }

        /// <summary>指定時刻の始点からの変位を取得します。</summary>
        /// <param name="normalizedTime">0～1の時間。</param>
        /// <param name="targetAmount">目標終点差分（mまたはdeg）。</param>
        /// <param name="excursionScale">往復変位の倍率。</param>
        /// <returns>始点基準の変位。</returns>
        public float Evaluate(float normalizedTime, float targetAmount, float excursionScale = 1f)
        {
            // 以降の処理に必要な値を計算します。
            float time = Mathf.Clamp01(normalizedTime);

            // 浮動小数誤差や端点調整にかかわらず、開始・目標姿勢を保証します。
            if (time <= 0f) return 0f;
            if (time >= 1f) return targetAmount;
            if (m_curve == null || m_curve.length < 2) return targetAmount * time;

            // 以降の処理に必要な値を計算します。
            float start = m_curve.Evaluate(0f);
            float end = m_curve.Evaluate(1f);
            float current = m_curve.Evaluate(time);

            if (m_mode == MotionCurveAxisMode.EXCURSION)
            {
                // 始点と終点を結ぶ線からの残差で、往復変位に終点ドリフトを残しません。
                float excursion = current - Mathf.LerpUnclamped(start, end, time);
                return targetAmount * time + excursion * m_referenceAmount * excursionScale;
            }

            float span = end - start;

            // Yの縮尺を変更しても、始端・終端の再正規化により形状を維持します。
            if (Mathf.Abs(span) <= EPSILON) return targetAmount * time;

            // 処理結果を呼び出し元へ返します。
            return targetAmount * ((current - start) / span);
        }

        /// <summary>カーブと数値に不正がないか確認します。</summary>
        /// <param name="error">不正時の説明。</param>
        /// <returns>true：有効。false：設定不備。</returns>
        public bool TryValidate(out string error)
        {
            error = string.Empty;

            // 必要な参照と処理条件を確認します。
            if (m_curve == null || m_curve.length < 2)
            {
                error = "始点・終点の2キー以上が必要です。";
                return false;
            }
            if (!Enum.IsDefined(typeof(MotionCurveAxisMode), m_mode) || !IsFinite(m_referenceAmount))
            {
                error = "軸モードまたは基準量が不正です。";
                return false;
            }

            var keys = m_curve.keys;
            if (Mathf.Abs(keys[0].time) > EPSILON || Mathf.Abs(keys[keys.Length - 1].time - 1f) > EPSILON)
            {
                error = "キー時間の始端を0、終端を1にしてください。";
                return false;
            }

            for (int index = 0; index < keys.Length; ++index)
            {
                var key = keys[index];
                if (!IsFinite(key.time) || !IsFinite(key.value) ||
                    float.IsNaN(key.inTangent) || float.IsNaN(key.outTangent) ||
                    !IsFinite(key.inWeight) || !IsFinite(key.outWeight) ||
                    key.time < -EPSILON || key.time > 1f + EPSILON ||
                    (index > 0 && key.time <= keys[index - 1].time))
                {
                    error = "キーの値または時間順序が不正です。";
                    return false;
                }
            }

            if (m_mode == MotionCurveAxisMode.PROGRESS &&
                Mathf.Abs(m_curve.Evaluate(1f) - m_curve.Evaluate(0f)) <= EPSILON)
            {
                error = "進行度型は始端と終端を異なる値にしてください。往復型へ切替可能です。";
                return false;
            }

            // 処理結果を呼び出し元へ返します。
            return true;
        }

        /// <summary>独立した軸データを複製します。</summary>
        /// <returns>元の軸データから独立した複製。</returns>
        public MotionCurveAxis Clone() => new MotionCurveAxis(m_curve, m_mode, m_referenceAmount);

        /// <summary>AnimationCurveを深く複製します。</summary>
        /// <param name="curve">元カーブ。</param>
        /// <returns>複製されたカーブ。</returns>
        public static AnimationCurve CloneCurve(AnimationCurve curve)
        {
            // 必要な参照と処理条件を確認します。
            if (curve == null) return null;
            return new AnimationCurve(curve.keys)
            {
                preWrapMode = curve.preWrapMode,
                postWrapMode = curve.postWrapMode
            };
        }

        /// <summary>有限の数値か確認します。</summary>
        /// <param name="value">確認する数値。</param>
        /// <returns>true：有限。false：NaNまたはInfinity。</returns>
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
