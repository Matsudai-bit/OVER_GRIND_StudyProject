using UnityEngine;
using UnityEngine.Splines;
using System.Collections.Generic;

[RequireComponent(typeof(SplineContainer))]
public class SplineRailInfo : MonoBehaviour
{
    private static readonly HashSet<SplineRailInfo> s_activeRails = new HashSet<SplineRailInfo>();
    public static IEnumerable<SplineRailInfo> ActiveRails => s_activeRails;
    private void OnEnable() => s_activeRails.Add(this);
    private void OnDisable() => s_activeRails.Remove(this);
    public SplineContainer Container { get; private set; }

    // ソニック風にするための拡張プロパティ例
    [Header("Rail Settings")]
    [SerializeField] private float railSpeedMultiplier = 1.0f; // レール固有の速度倍率
    [SerializeField] private bool forcedEscape = true;         // 加速パネル付きレールか
    [SerializeField] private BossBreakablePart m_weakPoint;

    /// <summary>対応する弱点が破壊されていない場合に搭乗を許可します。</summary>
    public bool IsBoardable =>
        m_weakPoint == null ||
        (!m_weakPoint.IsBroken &&
         (m_weakPointHealth == null || !m_weakPointHealth.IsDead));

    private Health m_weakPointHealth;

    /// <summary>別Prefabにあるレールと、対応する弱点を接続します。</summary>
    /// <param name="weakPoint">このレールから攻撃する弱点。</param>
    public void SetWeakPoint(BossBreakablePart weakPoint)
    {
        m_weakPoint = weakPoint;
        m_weakPointHealth = weakPoint != null ? weakPoint.GetComponent<Health>() : null;
    }


    /// <summary>このレールに対応する弱点を取得します。</summary>
    public BossBreakablePart WeakPoint => m_weakPoint;


    [SerializeField, Header("Direction Settings")]
    private bool m_lockBoardingDirection = false;

    [SerializeField]
    private bool m_useReverseDirection = false;

    /// <summary>
    /// 搭乗時の進行方向を固定するか取得します。
    /// </summary>
    public bool LockBoardingDirection =>
        m_lockBoardingDirection;

    /// <summary>
    /// 固定方向としてSpline逆方向を使用するか取得します。
    /// </summary>
    public bool UseReverseDirection =>
        m_useReverseDirection;

    public float SpeedMultiplier => railSpeedMultiplier;
    public bool ForcesEscape => forcedEscape;


    public float Length { get { return Container.CalculateLength(); } }

    private void Update()
    {
    }

    private void Awake()
    {
        Container = GetComponent<SplineContainer>();
        m_weakPointHealth = m_weakPoint != null ? m_weakPoint.GetComponent<Health>() : null;
    }
}