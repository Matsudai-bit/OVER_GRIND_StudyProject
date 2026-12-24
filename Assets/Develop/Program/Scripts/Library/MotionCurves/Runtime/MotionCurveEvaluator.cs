using UnityEngine;

namespace MotionCurves
{
    /// <summary>6軸カーブを始点基準の絶対姿勢へ変換します。</summary>
    public static class MotionCurveEvaluator
    {
        /// <summary>指定時刻のワールド姿勢を取得します。</summary>
        /// <param name="asset">評価するアセット（事前に検証してください）。</param>
        /// <param name="startPose">区間開始時のワールド姿勢。</param>
        /// <param name="targetLocalTranslation">開始回転基準の目標変位。</param>
        /// <param name="targetLocalEuler">開始回転基準の目標Euler角差分（度）。</param>
        /// <param name="positionExcursionScale">位置の往復変位倍率。</param>
        /// <param name="rotationExcursionScale">回転の往復変位倍率。</param>
        /// <param name="normalizedTime">0～1の区間進行度。</param>
        /// <returns>ワールド座標・回転。</returns>
        public static Pose Evaluate(MotionCurveAsset asset, Pose startPose,
            Vector3 targetLocalTranslation, Vector3 targetLocalEuler,
            Vector3 positionExcursionScale, Vector3 rotationExcursionScale, float normalizedTime)
        {
            // 必要な参照と処理条件を確認します。
            if (asset == null) return startPose;
            var localPosition = new Vector3(
                asset.GetAxis(0).Evaluate(normalizedTime, targetLocalTranslation.x, positionExcursionScale.x),
                asset.GetAxis(1).Evaluate(normalizedTime, targetLocalTranslation.y, positionExcursionScale.y),
                asset.GetAxis(2).Evaluate(normalizedTime, targetLocalTranslation.z, positionExcursionScale.z));
            var localEuler = new Vector3(
                asset.GetAxis(3).Evaluate(normalizedTime, targetLocalEuler.x, rotationExcursionScale.x),
                asset.GetAxis(4).Evaluate(normalizedTime, targetLocalEuler.y, rotationExcursionScale.y),
                asset.GetAxis(5).Evaluate(normalizedTime, targetLocalEuler.z, rotationExcursionScale.z));

            // 毎フレーム加算せず、保存した開始座標から絶対姿勢を求めます。
            return new Pose(startPose.position + startPose.rotation * localPosition,
                startPose.rotation * Quaternion.Euler(localEuler));
        }

        /// <summary>ワールド目標位置から開始時ローカル変位を取得します。</summary>
        /// <param name="startPose">評価開始時のワールド姿勢。</param>
        /// <param name="worldTarget">目標のワールド座標。</param>
        /// <returns>開始姿勢基準のローカル移動差分。</returns>
        public static Vector3 GetLocalTranslation(Pose startPose, Vector3 worldTarget)
            => Quaternion.Inverse(startPose.rotation) * (worldTarget - startPose.position);

        /// <summary>ワールド目標回転を開始時ローカルEuler差分へ変換します。</summary>
        /// <param name="startPose">評価開始時のワールド姿勢。</param>
        /// <param name="worldTarget">目標のワールド回転。</param>
        /// <remarks>各軸を-180～180度に整理します。360度等は呼び出し元が明示指定します。</remarks>
        /// <returns>開始姿勢基準の-180〜180度のローカルEuler差分。</returns>
        public static Vector3 GetLocalEuler(Pose startPose, Quaternion worldTarget)
        {
            // 以降の処理に必要な値を計算します。
            Vector3 euler = (Quaternion.Inverse(startPose.rotation) * worldTarget).eulerAngles;
            return new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y),
                Mathf.DeltaAngle(0f, euler.z));
        }

        /// <summary>ベクトルが有限か確認します。</summary>
        /// <param name="value">有限性を確認するXYZ値。</param>
        /// <returns>true：全XYZ成分が有限です。false：非有限成分を含みます。</returns>
        public static bool IsFinite(Vector3 value) => MotionCurveAxis.IsFinite(value.x) &&
            MotionCurveAxis.IsFinite(value.y) && MotionCurveAxis.IsFinite(value.z);
    }
}
