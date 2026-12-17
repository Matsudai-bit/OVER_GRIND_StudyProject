// RopeSimulation.cs
// Unity 6.3 / 実行時・Editor共通の描画用XPBD更新
using UnityEngine;

/// <summary>両端の位置からロープの物理形状と描画形状を計算します。</summary>
/// <remarks>Transform・Rendererを操作しません。ロープごとに独立したインスタンスを使用します。</remarks>
public sealed class RopeSimulation
{
    // 長時間フレームでの過大な追従速度を防ぐ上限（秒）
    private const float MAX_FRAME_DELTA = 0.1f;
    // サブステップ時間の目安（秒）
    private const float MAX_STEP_DELTA = 1f / 120f;
    // 微小時間・距離の閾値
    private const float EPSILON = 0.00001f;
    // 最大長と自然長が同一の場合の描画補正開始率
    private const float INEXTENSIBLE_BLEND_START = 0.98f;

    // ロープのシミュレーションと描画用座標
    private readonly RopeXpbdSolver m_solver = new RopeXpbdSolver();
    private Vector3[] m_renderPositions;
    // 前フレームの端点（サブステップ補間用）
    private Vector3 m_previousAnchor;
    private Vector3 m_previousAttachment;
    // 初期化状態、前フレームの距離超過状態
    private bool m_isInitialized;
    private bool m_wasOutOfRange;

    /// <summary>物理中心線。呼び出し側は配列を書き換えないでください。</summary>
    public Vector3[] SimulatedPositions => m_isInitialized ? m_solver.Positions : null;
    /// <summary>描画中心線。呼び出し側は配列を書き換えないでください。</summary>
    public Vector3[] RenderPositions => m_isInitialized ? m_renderPositions : null;
    /// <summary>物理中心線の折れ線長。</summary>
    public float SimulatedLength { get; private set; }
    /// <summary>描画中心線の折れ線長。</summary>
    public float RenderedLength { get; private set; }

    /// <summary>次回の更新で初期形状を生成します。</summary>
    public void Reset()
    {
        m_isInitialized = false;
        SimulatedLength = RenderedLength = 0f;
    }

    /// <summary>実時間またはClip時間の差分でロープを更新します。</summary>
    /// <param name="start">始点の世界座標。</param>
    /// <param name="end">終点の世界座標。</param>
    /// <param name="restLength">有効な自然長。</param>
    /// <param name="dt">前回の更新からの経過秒数。</param>
    /// <param name="settings">ロープの設定。</param>
    public void Update(Vector3 start, Vector3 end, float restLength, float dt, RopeParameterAsset settings)
    {
        if (settings == null) { Reset(); return; }
        restLength = Mathf.Max(RopeParameterAsset.MIN_LENGTH, restLength);
        dt = Mathf.Max(0f, dt);
        float maxDistance = RopeLengthConstraint.GetMaxDistance(restLength, settings.MaxStretchRatio);
        bool outOfRange = !RopeLengthConstraint.IsReachable(start, end, maxDistance);
        bool moved = (start - m_previousAnchor).sqrMagnitude > EPSILON * EPSILON ||
            (end - m_previousAttachment).sqrMagnitude > EPSILON * EPSILON;
        bool teleported = settings.TeleportDistance > 0f &&
            (Vector3.Distance(start, m_previousAnchor) >= settings.TeleportDistance ||
             Vector3.Distance(end, m_previousAttachment) >= settings.TeleportDistance);
        bool reset = !m_isInitialized || m_solver.ParticleCount != settings.SegmentCount + 1 ||
            dt > MAX_FRAME_DELTA || teleported || (dt <= EPSILON && moved) ||
            outOfRange != m_wasOutOfRange;

        if (reset)
        {
            m_solver.Reset(start, end, restLength, settings.SegmentCount);
            m_isInitialized = true;
        }
        else if (outOfRange)
        {
            // 到達不能な指定では物理を無理に解かず直線で表示する。
            // ボス側の制御は呼び出し元の責務とする。
            m_solver.Reset(start, end, restLength, settings.SegmentCount);
        }
        else if (dt > EPSILON)
        {
            int substeps = Mathf.Max(settings.SubstepCount, Mathf.CeilToInt(dt / MAX_STEP_DELTA));
            float stepDelta = dt / substeps;
            for (int i = 1; i <= substeps; i++)
            {
                float t = (float)i / substeps;
                Vector3 stepStart = Vector3.Lerp(m_previousAnchor, start, t);
                Vector3 stepEnd = Vector3.Lerp(m_previousAttachment, end, t);
                m_solver.Step(stepStart, stepEnd, restLength, stepDelta, settings);
            }
        }

        m_previousAnchor = start;
        m_previousAttachment = end;
        m_wasOutOfRange = outOfRange;
        UpdateRendering(start, end, restLength, maxDistance, settings, outOfRange);
    }

    /// <summary>物理座標と演出用座標を分け、張りの表現を補正します。</summary>
    private void UpdateRendering(Vector3 start, Vector3 end, float restLength, float maxDistance,
        RopeParameterAsset settings, bool outOfRange)
    {
        Vector3[] positions = m_solver.Positions;
        if (m_renderPositions == null || m_renderPositions.Length != positions.Length)
            m_renderPositions = new Vector3[positions.Length];

        float blend = outOfRange ? 1f : 0f;
        if (!outOfRange && settings.StraightenWhenTaut)
        {
            float blendStart = maxDistance > restLength + EPSILON ? restLength : restLength * INEXTENSIBLE_BLEND_START;
            blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(blendStart, maxDistance, Vector3.Distance(start, end)));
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
    }

}
