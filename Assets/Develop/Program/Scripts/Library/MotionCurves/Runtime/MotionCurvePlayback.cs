using UnityEngine;

namespace MotionCurves
{
    /// <summary>
    /// Animatorの区間時刻から物理移動用の目標姿勢を発行します。
    /// 再生・判定・物理適用は呼び出し元の責務です。Updateを持ちません。
    /// </summary>
    public sealed class MotionCurvePlayback
    {
        private const float TIME_EPSILON = 0.00001f;
        // 再生中に固定するデータと始点
        private MotionCurveAsset m_asset;
        private Pose m_startPose;
        private Vector3 m_targetTranslation;
        private Vector3 m_targetEuler;
        private Vector3 m_positionScale;
        private Vector3 m_rotationScale;
        // Animator normalizedTimeの区間（例：Loop 2～3）
        private float m_beginTime;
        private float m_endTime;
        private float m_lastProgress;
        // 最新サンプルと物理側の提出状態
        private Pose m_pendingPose;
        private bool m_hasPending;
        private bool m_endPoseSubmitted;
        private MotionCurvePlaybackStatus m_status;

        /// <summary>区間の進行状態。</summary>
        public MotionCurvePlaybackStatus Status => m_status;
        /// <summary>現在の区間進行度。</summary>
        public float Progress => m_lastProgress;
        /// <summary>終端姿勢が物理側へ提出されたか。実際の到達判定は別途必要です。</summary>
        public bool IsEndPoseSubmitted => m_endPoseSubmitted;

        /// <summary>新しい1区間の再生を準備します。</summary>
        /// <param name="asset">カーブアセット。</param>
        /// <param name="startPose">開始時のワールド姿勢。</param>
        /// <param name="localTranslation">開始基準の移動量。</param>
        /// <param name="localEuler">開始基準の回転角度。</param>
        /// <param name="beginTime">Animator normalizedTimeの開始値。</param>
        /// <param name="endTime">Animator normalizedTimeの終了値。</param>
        /// <param name="positionScale">位置の往復変位倍率。</param>
        /// <param name="rotationScale">回転の往復変位倍率。</param>
        /// <param name="error">設定不備の説明。</param>
        /// <returns>true：準備成功。false：設定不備。</returns>
        public bool TryStart(MotionCurveAsset asset, Pose startPose, Vector3 localTranslation,
            Vector3 localEuler, float beginTime, float endTime, Vector3 positionScale,
            Vector3 rotationScale, out string error)
        {
            Cancel();
            error = string.Empty;
            if (asset == null)
            {
                error = "MotionCurveAssetがありません。";
                return false;
            }
            if (!asset.TryValidate(out error)) return false;
            if (!MotionCurveAxis.IsFinite(beginTime) || !MotionCurveAxis.IsFinite(endTime) ||
                beginTime < 0f || endTime <= beginTime ||
                !MotionCurveAxis.IsFinite(endTime - beginTime) ||
                !MotionCurveEvaluator.IsFinite(startPose.position) ||
                !MotionCurveEvaluator.IsFinite(localTranslation) || !MotionCurveEvaluator.IsFinite(localEuler) ||
                !MotionCurveEvaluator.IsFinite(positionScale) || !MotionCurveEvaluator.IsFinite(rotationScale) ||
                !MotionCurveAxis.IsFinite(startPose.rotation.x) || !MotionCurveAxis.IsFinite(startPose.rotation.y) ||
                !MotionCurveAxis.IsFinite(startPose.rotation.z) || !MotionCurveAxis.IsFinite(startPose.rotation.w))
            {
                error = "開始姿勢、目標値、時間範囲、倍率を確認してください。";
                return false;
            }
            float rotationMagnitude = Quaternion.Dot(startPose.rotation, startPose.rotation);
            if (!MotionCurveAxis.IsFinite(rotationMagnitude) || rotationMagnitude < TIME_EPSILON)
            {
                error = "開始回転が不正です。";
                return false;
            }

            m_asset = asset;
            m_startPose = new Pose(startPose.position, startPose.rotation.normalized);
            m_targetTranslation = localTranslation;
            m_targetEuler = localEuler;
            m_positionScale = positionScale;
            m_rotationScale = rotationScale;
            m_beginTime = beginTime;
            m_endTime = endTime;
            m_lastProgress = 0f;
            m_hasPending = false;
            m_endPoseSubmitted = false;
            m_status = MotionCurvePlaybackStatus.WAITING;
            return true;
        }

        /// <summary>Animatorの実際のState再生時刻からサンプルを生成します。</summary>
        /// <param name="animator">再生中のAnimator。</param>
        /// <param name="layer">対象Layer。</param>
        /// <param name="expectedFullPathHash">対象Stateのフルパスハッシュ。</param>
        /// <returns>現在の進行状態。</returns>
        public MotionCurvePlaybackStatus SampleAnimator(Animator animator, int layer, int expectedFullPathHash)
        {
            if (m_status != MotionCurvePlaybackStatus.WAITING &&
                m_status != MotionCurvePlaybackStatus.RUNNING) return m_status;
            if (animator == null || layer < 0 || layer >= animator.layerCount)
                return LoseState();

            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(layer);
            if (info.fullPathHash != expectedFullPathHash)
            {
                // 新しいアニメーションの評価待ちと、再生中の途中離脱を区別します。
                return m_status == MotionCurvePlaybackStatus.WAITING ? m_status : LoseState();
            }
            return SampleNormalizedTime(info.normalizedTime);
        }

        /// <summary>外部の再生時刻からサンプルを生成します。</summary>
        /// <param name="stateNormalizedTime">Stateの累積正規化時間。</param>
        /// <returns>現在の進行状態。</returns>
        public MotionCurvePlaybackStatus SampleNormalizedTime(float stateNormalizedTime)
        {
            if (m_status != MotionCurvePlaybackStatus.WAITING &&
                m_status != MotionCurvePlaybackStatus.RUNNING) return m_status;
            if (!MotionCurveAxis.IsFinite(stateNormalizedTime)) return LoseState();
            if (stateNormalizedTime < m_beginTime)
                return m_status == MotionCurvePlaybackStatus.WAITING ? m_status : LoseState();

            float progress = Mathf.Clamp01((stateNormalizedTime - m_beginTime) / (m_endTime - m_beginTime));
            if (m_status == MotionCurvePlaybackStatus.RUNNING && progress < m_lastProgress - TIME_EPSILON)
                return LoseState();

            if (m_status == MotionCurvePlaybackStatus.RUNNING && progress <= m_lastProgress)
                return m_status;

            m_pendingPose = MotionCurveEvaluator.Evaluate(m_asset, m_startPose, m_targetTranslation,
                m_targetEuler, m_positionScale, m_rotationScale, progress);
            if (!MotionCurveEvaluator.IsFinite(m_pendingPose.position) ||
                !MotionCurveAxis.IsFinite(m_pendingPose.rotation.x) ||
                !MotionCurveAxis.IsFinite(m_pendingPose.rotation.y) ||
                !MotionCurveAxis.IsFinite(m_pendingPose.rotation.z) ||
                !MotionCurveAxis.IsFinite(m_pendingPose.rotation.w))
                return LoseState();

            m_lastProgress = progress;
            m_hasPending = true;
            m_status = progress >= 1f ? MotionCurvePlaybackStatus.END_SAMPLED : MotionCurvePlaybackStatus.RUNNING;
            return m_status;
        }

        /// <summary>まだ物理側に提出されていない最新姿勢を取得します。</summary>
        /// <param name="pose">目標姿勢。</param>
        /// <returns>true：未提出姿勢あり。false：なし。</returns>
        public bool TryGetPendingPose(out Pose pose)
        {
            pose = m_pendingPose;
            return m_hasPending;
        }

        /// <summary>MovePosition/MoveRotation等の呼び出し後に提出済みを通知します。</summary>
        public void MarkPoseSubmitted()
        {
            if (!m_hasPending) return;
            m_hasPending = false;
            if (m_status == MotionCurvePlaybackStatus.END_SAMPLED)
                m_endPoseSubmitted = true;
        }

        /// <summary>途中割り込み時に現在値を維持して終了します。終点へ強制移動しません。</summary>
        public void Cancel()
        {
            m_asset = null;
            m_hasPending = false;
            m_endPoseSubmitted = false;
            m_lastProgress = 0f;
            m_status = MotionCurvePlaybackStatus.CANCELLED;
        }

        /// <summary>予期しないState離脱・再生時刻の逆行を通知します。</summary>
        private MotionCurvePlaybackStatus LoseState()
        {
            m_hasPending = false;
            m_status = MotionCurvePlaybackStatus.STATE_LOST;
            return m_status;
        }
    }
}
