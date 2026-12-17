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

    // ロープごとに独立したシミュレーションを保持する。
    private readonly RopeSimulation m_simulation = new RopeSimulation();
    // 自然長のインスタンス上書き。0以下はアセット参照
    private float m_restLengthOverride;

    /// <summary>ステージ側の接続点。</summary>
    public Transform Anchor => m_anchor;
    /// <summary>ボス側の接続点。</summary>
    public Transform Attachment => m_attachment;
    /// <summary>物理・描画設定。</summary>
    public RopeParameterAsset Parameters => m_parameters;
    /// <summary>描画コンポーネント。</summary>
    public RopeVisualRenderer VisualRenderer => m_renderer;

    /// <summary>現在の自然長を取得します。</summary>
    public float RestLength => m_restLengthOverride > 0f ? m_restLengthOverride :
        (m_parameters != null ? m_parameters.RestLength : 0f);
    /// <summary>最大接続点間距離を取得します。</summary>
    public float MaxDistance => m_parameters != null ? RopeLengthConstraint.GetMaxDistance(RestLength, m_parameters.MaxStretchRatio) : 0f;
    /// <summary>現在の接続点間距離を取得します。</summary>
    public float AttachmentDistance => m_anchor != null && m_attachment != null ? Vector3.Distance(m_anchor.position, m_attachment.position) : 0f;
    /// <summary>シミュレーション上の折れ線長を取得します。</summary>
    public float SimulatedLength => m_simulation.SimulatedLength;
    /// <summary>描画補正後の中心線長を取得します。</summary>
    public float RenderedLength => m_simulation.RenderedLength;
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
        m_simulation.Reset();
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
        m_simulation.Reset();
    }

    private void OnEnable() => ResetSimulation();

    private void OnDisable()
    {
        if (m_renderer != null) m_renderer.Clear();
        m_simulation.Reset();
    }

    private void LateUpdate()
    {
        // Animatorとボス移動の確定後に端点をサンプリングする。
        if (m_anchor == null || m_attachment == null || m_parameters == null || m_renderer == null)
        {
            if (m_renderer != null) m_renderer.Clear();
            m_simulation.Reset();
            return;
        }

        m_simulation.Update(m_anchor.position, m_attachment.position, RestLength, Time.deltaTime, m_parameters);
        m_renderer.Draw(m_simulation.RenderPositions, m_parameters.Radius);
    }

    private void OnDrawGizmosSelected()
    {
        if (!m_drawGizmos || m_anchor == null || m_attachment == null || m_parameters == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(m_anchor.position, RestLength);
        Gizmos.color = IsOutOfRange ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(m_anchor.position, MaxDistance);
        Gizmos.DrawLine(m_anchor.position, m_attachment.position);
        if (!Application.isPlaying || m_simulation.RenderPositions == null) return;
        Gizmos.color = Color.green;
        foreach (Vector3 point in m_simulation.SimulatedPositions) Gizmos.DrawWireSphere(point, m_parameters.Radius);
        Gizmos.color = Color.white;
        for (int i = 1; i < m_simulation.RenderPositions.Length; i++) Gizmos.DrawLine(m_simulation.RenderPositions[i - 1], m_simulation.RenderPositions[i]);
    }
}
