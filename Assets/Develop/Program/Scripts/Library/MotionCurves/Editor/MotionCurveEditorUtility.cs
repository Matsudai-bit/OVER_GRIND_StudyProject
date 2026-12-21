using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>表示単位変換・Y範囲の保全・曲線編集を扱います。</summary>
    public static class MotionCurveEditorUtility
    {
        // 評価値範囲の計算に使用するサンプル数。
        private const int RANGE_SAMPLES = 256;
        // 時刻の変換倍率に使用する下限。
        private const float MIN_SCALE = 0.000000000001f;

        /// <summary>キー時間と接線を同時に変換し、形状を保持します。</summary>
        /// <param name="curve">元のカーブ。</param>
        /// <param name="timeScale">時間に掛ける倍率。</param>
        /// <returns>独立した変換結果。</returns>
        public static AnimationCurve ScaleTime(AnimationCurve curve, float timeScale)
        {
            // 必要な参照と処理条件を確認します。
            if (curve == null || !MotionCurveAxis.IsFinite(timeScale) || timeScale < MIN_SCALE)
                return null;
            var keys = curve.keys;
            for (int index = 0; index < keys.Length; ++index)
            {
                var key = keys[index];
                key.time *= timeScale;
                key.inTangent /= timeScale;
                key.outTangent /= timeScale;
                keys[index] = key;
            }

            // 処理結果を呼び出し元へ返します。
            return CreateCurve(keys, curve);
        }

        /// <summary>キー値と区間サンプルからYの表示範囲を見積もります。</summary>
        /// <param name="curve">正規化時刻のカーブ。</param>
        /// <param name="minimum">最小値。</param>
        /// <param name="maximum">最大値。</param>
        public static void GetEstimatedRange(AnimationCurve curve, out float minimum, out float maximum)
        {
            minimum = 0f;
            maximum = 0f;

            // 必要な参照と処理条件を確認します。
            if (curve == null) return;
            var keys = curve.keys;
            foreach (var key in keys)
            {
                if (!MotionCurveAxis.IsFinite(key.value)) continue;
                minimum = Mathf.Min(minimum, key.value);
                maximum = Mathf.Max(maximum, key.value);
            }

            // 接線のBezier制御値も含めて、短い区間のオーバーシュートを見落としにくくします。
            // 保守的な上限/下限のため、実際の極値より広くなる場合があります。
            for (int index = 0; index < keys.Length - 1; ++index)
            {
                var left = keys[index];
                var right = keys[index + 1];
                float span = right.time - left.time;
                float outWeight = (left.weightedMode & WeightedMode.Out) != WeightedMode.None
                    ? Mathf.Clamp01(left.outWeight) : 1f / 3f;
                float inWeight = (right.weightedMode & WeightedMode.In) != WeightedMode.None
                    ? Mathf.Clamp01(right.inWeight) : 1f / 3f;
                float a = left.value + left.outTangent * span * outWeight;
                float b = right.value - right.inTangent * span * inWeight;
                if (MotionCurveAxis.IsFinite(a)) { minimum = Mathf.Min(minimum, a); maximum = Mathf.Max(maximum, a); }
                if (MotionCurveAxis.IsFinite(b)) { minimum = Mathf.Min(minimum, b); maximum = Mathf.Max(maximum, b); }
            }
            for (int index = 0; index <= RANGE_SAMPLES; ++index)
            {
                float value = curve.Evaluate((float)index / RANGE_SAMPLES);
                if (!MotionCurveAxis.IsFinite(value)) continue;
                minimum = Mathf.Min(minimum, value);
                maximum = Mathf.Max(maximum, value);
            }
        }

        /// <summary>Y範囲を均一縮尺で調整します。評価される変位形状を維持します。</summary>
        /// <param name="axis">編集対象軸。</param>
        /// <param name="divisor">使用した除数。</param>
        /// <returns>縮尺調整済みの新しい軸。</returns>
        public static MotionCurveAxis FitRecommendedRange(MotionCurveAxis axis, out float divisor)
        {
            divisor = 1f;

            // 必要な参照と処理条件を確認します。
            if (axis?.Curve == null) return axis;
            GetEstimatedRange(axis.Curve, out float minimum, out float maximum);
            divisor = Mathf.Max(1f, Mathf.Max(minimum / MotionCurveAxis.RECOMMENDED_MIN,
                maximum / MotionCurveAxis.RECOMMENDED_MAX));
            if (divisor <= 1f) return axis.Clone();

            var keys = axis.Curve.keys;
            for (int index = 0; index < keys.Length; ++index)
            {
                var key = keys[index];
                key.value /= divisor;
                key.inTangent /= divisor;
                key.outTangent /= divisor;
                keys[index] = key;
            }
            float reference = axis.ReferenceAmount *
                (axis.Mode == MotionCurveAxisMode.EXCURSION ? divisor : 1f);

            // 処理結果を呼び出し元へ返します。
            return new MotionCurveAxis(CreateCurve(keys, axis.Curve), axis.Mode, reference);
        }

        /// <summary>端点時間0/1を補い、編集結果を利用可能にします。</summary>
        /// <param name="curve">処理対象のAnimationCurve。</param>
        /// <returns>0と1の端点を保証したカーブ。</returns>
        public static AnimationCurve EnsureEndpoints(AnimationCurve curve)
        {
            // 必要な参照と処理条件を確認します。
            if (curve == null || curve.length == 0) return AnimationCurve.Linear(0, 0, 1, 1);
            var input = curve.keys;
            var keys = new System.Collections.Generic.List<Keyframe>();
            foreach (var key in input)
                if (key.time > 0.000001f && key.time < 0.999999f) keys.Add(key);

            // 以降の処理に必要な値を計算します。
            var first = new Keyframe(0f, curve.Evaluate(0f));
            var last = new Keyframe(1f, curve.Evaluate(1f));

            // 既存端点の接線はそのまま維持します。
            foreach (var key in input)
            {
                if (Mathf.Abs(key.time) <= 0.000001f) { first = key; first.time = 0f; }
                if (Mathf.Abs(key.time - 1f) <= 0.000001f) { last = key; last.time = 1f; }
            }
            keys.Insert(0, first);
            keys.Add(last);

            // 処理結果を呼び出し元へ返します。
            return CreateCurve(keys.ToArray(), curve);
        }

        /// <summary>編集用の独立アセットを複製します。</summary>
        /// <param name="source">複製元のMotionCurveアセット。</param>
        /// <returns>編集用に複製した独立アセット。</returns>
        public static MotionCurveAsset CloneDraft(MotionCurveAsset source)
        {
            var draft = source == null ? ScriptableObject.CreateInstance<MotionCurveAsset>() :
                UnityEngine.Object.Instantiate(source);
            draft.hideFlags = HideFlags.HideAndDontSave;
            return draft;
        }

        /// <summary>アセットのデータをUndo可能な形で反映します。</summary>
        /// <param name="draft">編集用の作業コピー。</param>
        /// <param name="destination">編集結果を反映する保存先のアセット。</param>
        public static void ApplyDraft(MotionCurveAsset draft, MotionCurveAsset destination)
        {
            // Editorの変更履歴・保存対象を更新します。
            Undo.RecordObject(destination, "Apply Motion Curve");

            // hideFlagsやGUIDは変更せず、必要なデータだけを適用します。
            destination.SetTiming(draft.DurationSeconds, draft.FrameRate);
            destination.SetSourceLabel(draft.SourceLabel);
            for (int index = 0; index < MotionCurveAsset.AXIS_COUNT; ++index)
                destination.SetAxis(index, draft.GetAxis(index));
            EditorUtility.SetDirty(destination);
            AssetDatabase.SaveAssetIfDirty(destination);
        }

        /// <summary>指定キーからラップモードを保持した新しいカーブを作成します。</summary>
        /// <param name="keys">新しく設定するキーフレームの一覧。</param>
        /// <param name="original">ラップモードの参照元カーブ。</param>
        /// <returns>新しいキーと元のラップモードを持つカーブ。</returns>
        private static AnimationCurve CreateCurve(Keyframe[] keys, AnimationCurve original)
        {
            return new AnimationCurve(keys)
            {
                preWrapMode = original.preWrapMode,
                postWrapMode = original.postWrapMode
            };
        }
    }
}
