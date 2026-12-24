using UnityEngine;

namespace MotionCurves
{
    /// <summary>移動XYZと回転XYZのカーブを保持する汎用アセットです。</summary>
    [CreateAssetMenu(fileName = "MotionCurve", menuName = "Game/Animation/Motion Curve")]
    public sealed class MotionCurveAsset : ScriptableObject
    {
        // 移動XYZ・回転XYZの合計軸数。
        public const int AXIS_COUNT = 6;

        [Header("時間情報")]
        // 編集・プレビュー用の基準時間。Runtimeは実際のAnimator時間に追従。
        [SerializeField, Min(0.001f)] private float m_durationSeconds = 1f;
        // 編集時のフレームレート
        [SerializeField, Min(0.001f)] private float m_frameRate = 60f;
        // インポート元の名称
        [SerializeField] private string m_sourceLabel = string.Empty;

        // ローカルX軸の移動カーブ。
        [Header("移動 XYZ")]
        [SerializeField] private MotionCurveAxis m_positionX = new MotionCurveAxis();
        // ローカルY軸の移動カーブ。
        [SerializeField] private MotionCurveAxis m_positionY = new MotionCurveAxis();
        // ローカルZ軸の移動カーブ。
        [SerializeField] private MotionCurveAxis m_positionZ = new MotionCurveAxis();
        // ローカルX軸の回転カーブ。
        [Header("回転 XYZ")]
        [SerializeField] private MotionCurveAxis m_rotationX = new MotionCurveAxis();
        // ローカルY軸の回転カーブ。
        [SerializeField] private MotionCurveAxis m_rotationY = new MotionCurveAxis();
        // ローカルZ軸の回転カーブ。
        [SerializeField] private MotionCurveAxis m_rotationZ = new MotionCurveAxis();

        /// <summary>編集時の基準秒数。</summary>
        public float DurationSeconds => m_durationSeconds;
        /// <summary>編集時の基準FPS。</summary>
        public float FrameRate => m_frameRate;
        /// <summary>元データの識別情報。</summary>
        public string SourceLabel => m_sourceLabel;
        /// <summary>元データを再現するための位置差分。</summary>
        public Vector3 ReferenceTranslation => new Vector3(m_positionX.ReferenceDelta,
            m_positionY.ReferenceDelta, m_positionZ.ReferenceDelta);
        /// <summary>元データを再現するための相対Euler差分（度）。</summary>
        public Vector3 ReferenceEuler => new Vector3(m_rotationX.ReferenceDelta,
            m_rotationY.ReferenceDelta, m_rotationZ.ReferenceDelta);

        /// <summary>アセットの基準時間を設定します。</summary>
        /// <param name="durationSeconds">アニメーションの基準時間（秒）。</param>
        /// <param name="frameRate">基準フレームレート（fps）。</param>
        public void SetTiming(float durationSeconds, float frameRate)
        {
            m_durationSeconds = durationSeconds;
            m_frameRate = frameRate;
        }

        /// <summary>元データ名を設定します。</summary>
        /// <param name="sourceLabel">インポート元など識別用の名称。</param>
        public void SetSourceLabel(string sourceLabel) => m_sourceLabel = sourceLabel ?? string.Empty;

        /// <summary>軸を取得します。0～2は移動、3～5は回転です。</summary>
        /// <param name="index">軸番号。</param>
        /// <returns>軸データ。範囲外の場合null。</returns>
        public MotionCurveAxis GetAxis(int index)
        {
            switch (index)
            {
                case 0: return m_positionX;
                case 1: return m_positionY;
                case 2: return m_positionZ;
                case 3: return m_rotationX;
                case 4: return m_rotationY;
                case 5: return m_rotationZ;
                default: return null;
            }
        }

        /// <summary>指定軸へ独立したカーブデータを設定します。</summary>
        /// <param name="index">軸番号。</param>
        /// <param name="axis">設定する軸。</param>
        public void SetAxis(int index, MotionCurveAxis axis)
        {
            MotionCurveAxis copy = axis?.Clone();
            switch (index)
            {
                case 0: m_positionX = copy; break;
                case 1: m_positionY = copy; break;
                case 2: m_positionZ = copy; break;
                case 3: m_rotationX = copy; break;
                case 4: m_rotationY = copy; break;
                case 5: m_rotationZ = copy; break;
            }
        }

        /// <summary>基準時間と全6軸を確認します。</summary>
        /// <param name="error">不正時の説明。</param>
        /// <returns>true：有効。false：不正な設定。</returns>
        public bool TryValidate(out string error)
        {
            error = string.Empty;

            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(m_durationSeconds) || m_durationSeconds <= 0f ||
                !MotionCurveAxis.IsFinite(m_frameRate) || m_frameRate <= 0f ||
                !MotionCurveAxis.IsFinite(m_durationSeconds * m_frameRate))
            {
                error = "基準時間・FPSは有限の正数にしてください。";
                return false;
            }
            for (int index = 0; index < AXIS_COUNT; ++index)
            {
                var axis = GetAxis(index);
                if (axis == null)
                {
                    error = $"軸 {index} がありません。";
                    return false;
                }
                if (!axis.TryValidate(out string axisError))
                {
                    error = $"軸 {index}: {axisError}";
                    return false;
                }
            }

            // 処理結果を呼び出し元へ返します。
            return true;
        }
    }
}
