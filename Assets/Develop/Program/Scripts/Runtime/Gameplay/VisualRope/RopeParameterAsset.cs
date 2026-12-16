// RopeParameterAsset.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>
/// 描画用ロープの材質・長さ・ソルバ設定を保持します。
/// </summary>
[CreateAssetMenu(fileName = "RopeParameters", menuName = "Rope/Visual Rope Parameters")]
public sealed class RopeParameterAsset : ScriptableObject
{
    // 長さの下限（m）
    internal const float MIN_LENGTH = 0.001f;

    [Header("基本設定（ワールド単位）")]
    // ロープの自然長（m）
    [SerializeField, Min(MIN_LENGTH)] private float m_restLength = 20f;
    // 描画半径（m）
    [SerializeField, Min(MIN_LENGTH)] private float m_radius = 0.08f;
    // 単位長さあたりの質量（kg/m）
    [SerializeField, Min(MIN_LENGTH)] private float m_linearDensity = 1f;
    // 接続点間距離の許容伸長率（0.05 = 5%）
    [SerializeField, Min(0f)] private float m_maxStretchRatio = 0.05f;

    [Header("物理表現")]
    // ロープ全体の伸長コンプライアンス（各区間には分割して適用）
    [SerializeField, Min(0f)] private float m_stretchCompliance = 0.0001f;
    // 曲げ近似の有効化
    [SerializeField] private bool m_useBendConstraint = true;
    // 3点の二階差分に対する局所コンプライアンス（分割数依存）
    [SerializeField, Min(0f)] private float m_bendCompliance = 0.01f;
    // 速度の指数減衰率（1/s）
    [SerializeField, Min(0f)] private float m_damping = 1.5f;
    // Unityの重力に対する倍率
    [SerializeField, Min(0f)] private float m_gravityScale = 1f;

    [Header("ソルバ品質")]
    // 距離制約の区間数（粒子数は +1）
    [SerializeField, Range(2, 256)] private int m_segmentCount = 32;
    // 1描画フレームの最小サブステップ数
    [SerializeField, Range(1, 16)] private int m_substepCount = 4;
    // 各サブステップの拘束反復数
    [SerializeField, Range(1, 16)] private int m_solverIterations = 2;
    // 両端からの補助距離制約を使用するか
    [SerializeField] private bool m_useTetherConstraints = true;

    [Header("見た目の補正")]
    // 自然長から最大長に近づく際、描画のみ直線へ寄せるか
    [SerializeField] private bool m_straightenWhenTaut = true;
    // 1フレームで接続点がこの距離以上移動した場合は再初期化（0で無効）
    [SerializeField, Min(0f)] private float m_teleportDistance = 10f;

    /// <summary>自然長を取得します。</summary>
    public float RestLength => Mathf.Max(MIN_LENGTH, m_restLength);
    /// <summary>描画半径を取得します。</summary>
    public float Radius => Mathf.Max(MIN_LENGTH, m_radius);
    /// <summary>線密度を取得します。</summary>
    public float LinearDensity => Mathf.Max(MIN_LENGTH, m_linearDensity);
    /// <summary>最大伸長率を取得します。</summary>
    public float MaxStretchRatio => Mathf.Max(0f, m_maxStretchRatio);
    /// <summary>全体の伸長コンプライアンスを取得します。</summary>
    public float StretchCompliance => Mathf.Max(0f, m_stretchCompliance);
    /// <summary>曲げ近似の有効状態を取得します。</summary>
    public bool UseBendConstraint => m_useBendConstraint;
    /// <summary>局所曲げコンプライアンスを取得します。</summary>
    public float BendCompliance => Mathf.Max(0f, m_bendCompliance);
    /// <summary>減衰率を取得します。</summary>
    public float Damping => Mathf.Max(0f, m_damping);
    /// <summary>重力倍率を取得します。</summary>
    public float GravityScale => Mathf.Max(0f, m_gravityScale);
    /// <summary>区間数を取得します。</summary>
    public int SegmentCount => Mathf.Clamp(m_segmentCount, 2, 256);
    /// <summary>最小サブステップ数を取得します。</summary>
    public int SubstepCount => Mathf.Clamp(m_substepCount, 1, 16);
    /// <summary>反復数を取得します。</summary>
    public int SolverIterations => Mathf.Clamp(m_solverIterations, 1, 16);
    /// <summary>補助距離制約の有効状態を取得します。</summary>
    public bool UseTetherConstraints => m_useTetherConstraints;
    /// <summary>張りの描画補正の有効状態を取得します。</summary>
    public bool StraightenWhenTaut => m_straightenWhenTaut;
    /// <summary>テレポート判定距離を取得します。</summary>
    public float TeleportDistance => Mathf.Max(0f, m_teleportDistance);
}
