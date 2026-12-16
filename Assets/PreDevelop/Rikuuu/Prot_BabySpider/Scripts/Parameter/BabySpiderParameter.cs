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

    [Header("待機状態")]
    // 追跡状態遷移範囲
    [SerializeField]
    [Label("追跡状態に遷移する距離")]
    private float m_electricChaseRange = 5.0f;

    [Header("追跡状態")]
    // 移動速度
    [SerializeField]
    [Label("移動速度")]
    private float m_electricMoveSpeed = 3.0f;
    // 1秒あたりの回転角度
    [SerializeField]
    [Label("1秒あたりの回転角度")]
    private float m_electricTurnSpeed = 180.0f;
    // 爆発シーケンス状態遷移範囲
    [SerializeField]
    [Label("爆発シーケンス状態に遷移する距離")]
    private float m_electricExplodeRange = 2.5f;

    [Header("爆発シーケンス状態")]
    // 爆発シーケンス状態から追跡状態に遷移する範囲
    [SerializeField]
    [Label("爆発シーケンス状態から追跡状態に遷移する範囲")]
    private float m_electricChaseFromCountDownRange = 3.5f;
    // 爆発までのカウントダウン時間
    [SerializeField]
    [Label("爆発までのカウントダウン時間")]
    private float m_electricExplodeCountTime = 1.0f;

    [Header("爆発状態")]
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_electricExplodeAttackRange = 5.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_electricExplodeTime = 0.25f;

    public float ElectricChaseRange => m_electricChaseRange;

    public float ElectricMoveSpeed => m_electricMoveSpeed;
    public float ElectricTurnSpeed => m_electricTurnSpeed;
    public float ElectricExplodeRange => m_electricExplodeRange;

    public float ElectricChaseFromCountDownRange => m_electricChaseFromCountDownRange;
    public float ElectricExplodeCountTime => m_electricExplodeCountTime;

    public float ElectricExplodeAttackRange => m_electricExplodeAttackRange;
    public float ElectricExplodeTime => m_electricExplodeTime;

    // -----------------------------------------------------------------
    // 電液爆発
    // -----------------------------------------------------------------

    [BoxGroup("電液爆発パラメータ")]
    [Header("待機状態")]
    [Header("時間")]
    // 爆発状態に遷移するまでの時間
    [SerializeField]
    [Label("爆発シーケンス状態に遷移するまでの時間")]
    private float m_liquidExplodeTransitionTime = 1.0f;

    [Header("爆発シーケンス状態")]
    // 爆発までのカウントダウン時間
    [SerializeField]
    [Label("爆発までのカウントダウン時間")]
    private float m_liquidExplodeCountTime = 1.0f;

    [Header("爆発状態")]
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_liquidExplodeAttackRange = 5.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_liquidExplodeTime = 0.25f;
    // 爆発の吹っ飛び距離
    [SerializeField]
    [Label("爆発の吹っ飛び距離")]
    private float m_liquidExplodeKnockBack = 3.0f;
    // 爆発で与えるダメージ
    [SerializeField]
    [Label("爆発で与えるダメージ")]
    private float m_liquidExplodeDamage = 5.0f;

    [Header("消滅後")]
    // 電液の攻撃判定の範囲
    [SerializeField]
    [Label("電液の攻撃判定の大きさ（直径）")]
    private float m_liquidChargedAttackRange = 5.0f;
    // 電液の攻撃判定の出現時間
    [SerializeField]
    [Label("電液の攻撃判定が出ている時間")]
    private float m_liquidChargedHitboxTime = 3.0f;

    public float LiquidExplodeTransitionTime => m_liquidExplodeTransitionTime;

    public float LiquidExplodeCountTime => m_liquidExplodeCountTime;

    public float LiquidExplodeAttackRange => m_liquidExplodeAttackRange;
    public float LiquidExplodeTime => m_liquidExplodeTime;
    public float LiquidExplodeKnockBack => m_liquidExplodeKnockBack;
    public float LiquidExplodeDamage => m_liquidExplodeDamage;

    public float LiquidChargedAttackRange => m_liquidChargedAttackRange;
    public float LiquidChargedHitboxTime => m_liquidChargedHitboxTime;

    // -----------------------------------------------------------------
    // 放電
    // -----------------------------------------------------------------

    [BoxGroup("放電パラメータ")]
    [Header("待機状態")]

    [Header("放電状態")]
    // 放電の攻撃判定の範囲
    [SerializeField]
    [Label("放電の攻撃判定の大きさ（直径）")]
    private float m_dischargeAttackRange = 5.0f;
    // 放電の攻撃判定が出ている時間
    [SerializeField]
    [Label("放電の攻撃判定が出ている時間")]
    private float m_dischargingTime = 5.0f;
    // 爆発で与えるダメージ
    [SerializeField]
    [Label("放電で与えるダメージ")]
    private float m_dischargeDamage = 5.0f;

    [Header("爆発状態")]
    // 爆発の攻撃判定の範囲
    [SerializeField]
    [Label("爆発の攻撃判定の大きさ（直径）")]
    private float m_dischargeExplodeAttackRange = 5.0f;
    // 爆発の攻撃判定の出現時間
    [SerializeField]
    [Label("爆発の攻撃判定が出ている時間")]
    private float m_dischargeExplodeTime = 0.25f;

    public float DischargeAttackRange => m_dischargeAttackRange;
    public float DischargingTime => m_dischargingTime;
    public float DischargeDamage => m_dischargeDamage;

    public float DischargeExplodeAttackRange => m_dischargeExplodeAttackRange;
    public float DischargeExplodeTime => m_dischargeExplodeTime;
}