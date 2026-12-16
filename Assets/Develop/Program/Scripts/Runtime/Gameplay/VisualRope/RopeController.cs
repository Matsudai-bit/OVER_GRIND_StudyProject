// RopeController.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>
/// 外部で決定された両端を読み取り、描画用ロープを更新します。
/// ボスの座標・速度・姿勢には書き込みません。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public sealed class RopeController : MonoBehaviour
{
    // 長時間フレームでの過大な追従速度を防ぐ上限（秒）
    private const float MAX_FRAME_DELTA = 0.1f;
    // サブステップ時間の目安（秒）
    private const float MAX_STEP_DELTA = 1f / 120f;
    // 微小時間・距離の閾値
    private const float EPSILON = 0.00001f;
    // 最大長と自然長が同一の場合の描画補正開始率
    private const float INEXTENSIBLE_BLEND_START = 0.98f;

    [Header("接続点")]
    // ステージ側の接続点
    [SerializeField] private Transform m_anchor;
    // ボスのボーン等に配置した接続点
    [SerializeField] private Transform m_attachment;
    [Header("設定・描画")]
    // 共有設定アセット（実行中に書き換えない）
    [SerializeField] private RopeParameterAsset m_parameters;
    // LineRendererまたは筒状メッシュの描画コンポーネント
    [SerializeField] private RopeVisualRenderer m_renderer;
    [Header("デバッグ")]
    // 選択時に自然長・最大距離・粒子を表示するか
    [SerializeField] private bool m_drawGizmos = true;

    // ロープのシミュレーションと描画用座標
    private readonly RopeXpbdSolver m_solver = new RopeXpbdSolver();
    private Vector3[] m_renderPositions;
    // 前フレームの端点（サブステップ補間用）
    private Vector3 m_previousAnchor;
    private Vector3 m_previousAttachment;
    // 自然長のインスタンス上書き。0以下はアセット参照
    private float m_restLengthOverride;
    // 初期化状態、前フレームの距離超過状態
    private bool m_isInitialized;
    private bool m_wasOutOfRange;

    /// <summary>現在の自然長を取得します。</summary>
    public float RestLength => m_restLengthOverride > 0f ? m_restLengthOverride :
        (m_parameters != null ? m_parameters.RestLength : 0f);
    /// <summary>最大接続点間距離を取得します。</summary>
    public float MaxDistance => m_parameters != null ? RopeLengthConstraint.GetMaxDistance(RestLength, m_parameters.MaxStretchRatio) : 0f;
    /// <summary>現在の接続点間距離を取得します。</summary>
    public float AttachmentDistance => m_anchor != null && m_attachment != null ? Vector3.Distance(m_anchor.position, m_attachment.position) : 0f;
    /// <summary>シミュレーション上の折れ線長を取得します。</summary>
    public float SimulatedLength { get; private set; }
    /// <summary>描画補正後の中心線長を取得します。</summary>
    public float RenderedLength { get; private set; }
    /// <summary>接続点が最大距離を超えているかを取得します。</summary>
    public bool IsOutOfRange => m_anchor != null && m_attachment != null && m_parameters != null &&
        !RopeLengthConstraint.IsReachable(m_anchor.position, m_attachment.position, MaxDistance);

    /// <summary>アンカーと接続先を切り替え、初期形状を再生成します。</summary>
    /// <param name="anchor">ステージ側の接続点。</param>
    /// <param name="attachment">ボス側の接続点。</param>
    public void SetEndpoints(Transform anchor, Transform attachment)
    {
        m_anchor = anchor;
        m_attachment = attachment;
        m_isInitialized = false;
    }

    /// <summary>インスタンスの自然長を変更します。連続変更で巻き取りを表現できます。</summary>
    /// <param name="length">新しい自然長（m）。</param>
    public void SetRestLength(float length)
    {
        m_restLengthOverride = Mathf.Max(RopeParameterAsset.MIN_LENGTH, length);
    }

    /// <summary>自然長を共有アセットの設定に戻します。</summary>
    public void ClearRestLengthOverride()
    {
        m_restLengthOverride = 0f;
    }

    /// <summary>次回更新時に速度と初期形状をリセットします。</summary>
    public void ResetSimulation()
    {
        m_isInitialized = false;
    }

    private void OnEnable() => ResetSimulation();

    private void OnDisable()
    {
        if (m_renderer != null) m_renderer.Clear();
        m_isInitialized = false;
    }

    private void LateUpdate()
    {
        // Animatorとボス移動の確定後に端点をサンプリングする。
        if (m_anchor == null || m_attachment == null || m_parameters == null || m_renderer == null)
        {
            if (m_renderer != null) m_renderer.Clear();
            m_isInitialized = false;
            return;
        }

        Vector3 start = m_anchor.position;
        Vector3 end = m_attachment.position;
        float dt = Time.deltaTime;
        bool outOfRange = IsOutOfRange;
        bool moved = (start - m_previousAnchor).sqrMagnitude > EPSILON * EPSILON ||
            (end - m_previousAttachment).sqrMagnitude > EPSILON * EPSILON;
        bool teleported = m_parameters.TeleportDistance > 0f &&
            (Vector3.Distance(start, m_previousAnchor) >= m_parameters.TeleportDistance ||
             Vector3.Distance(end, m_previousAttachment) >= m_parameters.TeleportDistance);
        bool reset = !m_isInitialized || m_solver.ParticleCount != m_parameters.SegmentCount + 1 ||
            dt > MAX_FRAME_DELTA || teleported || (dt <= EPSILON && moved) ||
            outOfRange != m_wasOutOfRange;

        if (reset)
        {
            m_solver.Reset(start, end, RestLength, m_parameters.SegmentCount);
            m_isInitialized = true;
        }
        else if (outOfRange)
        {
            // 到達不能な指定では物理を無理に解かず直線で表示する。
            // ボス側の制御は呼び出し元の責務とする。
            m_solver.Reset(start, end, RestLength, m_parameters.SegmentCount);
        }
        else if (dt > EPSILON)
        {
            int substeps = Mathf.Max(m_parameters.SubstepCount, Mathf.CeilToInt(dt / MAX_STEP_DELTA));
            float stepDelta = dt / substeps;
            for (int i = 1; i <= substeps; i++)
            {
                float t = (float)i / substeps;
                Vector3 stepStart = Vector3.Lerp(m_previousAnchor, start, t);
                Vector3 stepEnd = Vector3.Lerp(m_previousAttachment, end, t);
                m_solver.Step(stepStart, stepEnd, RestLength, stepDelta, m_parameters);
            }
        }

        m_previousAnchor = start;
        m_previousAttachment = end;
        m_wasOutOfRange = outOfRange;
        UpdateRendering(start, end, outOfRange);
    }

    /// <summary>物理座標と演出用座標を分け、張りの表現を補正します。</summary>
    private void UpdateRendering(Vector3 start, Vector3 end, bool outOfRange)
    {
        Vector3[] positions = m_solver.Positions;
        if (m_renderPositions == null || m_renderPositions.Length != positions.Length)
            m_renderPositions = new Vector3[positions.Length];

        float blend = outOfRange ? 1f : 0f;
        if (!outOfRange && m_parameters.StraightenWhenTaut)
        {
            float blendStart = MaxDistance > RestLength + EPSILON ? RestLength : RestLength * INEXTENSIBLE_BLEND_START;
            blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(blendStart, MaxDistance, Vector3.Distance(start, end)));
        }

        SimulatedLength = 0f;
        RenderedLength = 0f;
        for (int i = 0; i < positions.Length; i++)
        {
            float t = (float)i / (positions.Length - 1);
            m_renderPositions[i] = Vector3.Lerp(positions[i], Vector3.Lerp(start, end, t), blend);
            if (i == 0) continue;
            SimulatedLength += Vector3.Distance(positions[i - 1], positions[i]);
            RenderedLength += Vector3.Distance(m_renderPositions[i - 1], m_renderPositions[i]);
        }
        m_renderer.Draw(m_renderPositions, m_parameters.Radius);
    }

    private void OnDrawGizmosSelected()
    {
        if (!m_drawGizmos || m_anchor == null || m_attachment == null || m_parameters == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(m_anchor.position, RestLength);
        Gizmos.color = IsOutOfRange ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(m_anchor.position, MaxDistance);
        Gizmos.DrawLine(m_anchor.position, m_attachment.position);
        if (!Application.isPlaying || !m_isInitialized || m_renderPositions == null) return;
        Gizmos.color = Color.green;
        foreach (Vector3 point in m_solver.Positions) Gizmos.DrawWireSphere(point, m_parameters.Radius);
        Gizmos.color = Color.white;
        for (int i = 1; i < m_renderPositions.Length; i++) Gizmos.DrawLine(m_renderPositions[i - 1], m_renderPositions[i]);
    }
}
