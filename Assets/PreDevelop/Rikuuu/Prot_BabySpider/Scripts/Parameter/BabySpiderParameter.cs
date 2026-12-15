using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "ChildSpiderParameter",
    menuName = "Game/Parameters/Boss/S2/ChildSpiderParameter")]
public class BabySpiderParameter : ScriptableObject
{
    // -----------------------------------------------------------------
    // 電気爆発
    // -----------------------------------------------------------------

    [BoxGroup("電気爆発パラメータ")]
    [Header("移動")]
    // 移動速度
    [SerializeField]
    [FormerlySerializedAs("m_moveSpeed")]
    [Label("移動速度")]
    private float m_electricMoveSpeed = 3.0f;
    // 1秒あたりの回転角度
    [SerializeField]
    [FormerlySerializedAs("m_turnSpeed")]
    [Label("1秒あたりの回転角度")]
    private float m_electricTurnSpeed = 180.0f;

    [Header("範囲")]
    // 追跡状態遷移範囲
    [SerializeField]
    [FormerlySerializedAs("m_chaseRange")]
    [Label("追跡状態に遷移する距離")]
    private float m_electricChaseRange = 5.0f;
    // 爆発状態遷移範囲
    [SerializeField]
    [FormerlySerializedAs("m_explodeRange")]
    [Label("カウントダウン状態に遷移する距離")]
    private float m_electricExplodeRange = 2.5f;
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [FormerlySerializedAs("m_explodeAttackRange")]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_electricExplodeAttackRange = 5.0f;

    [Header("時間")]
    // 爆発までのカウントダウン時間
    [SerializeField]
    [FormerlySerializedAs("m_explodeCountTime")]
    [Label("爆発までのカウントダウン時間")]
    private float m_electricExplodeCountTime = 1.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [FormerlySerializedAs("m_explodeTime")]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_electricExplodeTime = 0.25f;

    public float ElectricMoveSpeed => m_electricMoveSpeed;
    public float ElectricTurnSpeed => m_electricTurnSpeed;

    public float ElectricChaseRange => m_electricChaseRange;
    public float ElectricExplodeRange => m_electricExplodeRange;
    public float ElectricExplodeAttackRange => m_electricExplodeAttackRange;

    public float ElectricExplodeCountTime => m_electricExplodeCountTime;
    public float ElectricExplodeTime => m_electricExplodeTime;

    // -----------------------------------------------------------------
    // 電液爆発
    // -----------------------------------------------------------------

    [BoxGroup("電液爆発パラメータ")]
    [Header("範囲")]
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_liquidExplodeAttackRange = 5.0f;

    [Header("時間")]
    // 爆発状態に遷移するまでの時間
    [SerializeField]
    [Label("カウントダウン状態に遷移するまでの時間")]
    private float m_liquidExplodeTransitionTime = 1.0f;
    // 爆発までのカウントダウン時間
    [SerializeField]
    [Label("爆発までのカウントダウン時間")]
    private float m_liquidExplodeCountTime = 1.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_liquidExplodeTime = 0.25f;
    // 電液の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_liquidChargedHitboxTime = 3.0f;

    public float LiquidExplodeAttackRange => m_liquidExplodeAttackRange;

    public float LiquidExplodeTransitionTime => m_liquidExplodeTransitionTime;
    public float LiquidExplodeCountTime => m_liquidExplodeCountTime;
    public float LiquidExplodeTime => m_liquidExplodeTime;
    public float LiquidChargedHitboxTime => m_liquidChargedHitboxTime;


    // -----------------------------------------------------------------
    // 放電
    // -----------------------------------------------------------------

    [BoxGroup("放電パラメータ")]
    [Header("範囲")]
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_dischargeExplodeAttackRange = 5.0f;

    [Header("時間")]
    // 爆発までのカウントダウン時間
    [SerializeField]
    [Label("爆発までのカウントダウン時間")]
    private float m_dischargeExplodeCountTime = 5.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_dischargeExplodeTime = 0.25f;

    public float DischargeExplodeAttackRange => m_dischargeExplodeAttackRange;

    public float DischargeExplodeCountTime => m_dischargeExplodeCountTime;
    public float DischargeExplodeTime => m_dischargeExplodeTime;
}