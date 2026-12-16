using Unity.VisualScripting;
using UnityEngine;

enum BabySpiderType
{
    [InspectorName("なし")]
    NONE = 0,

    [InspectorName("電気爆発")]
    ELECTRIC_BLAST,         
    [InspectorName("電液爆発")]
    CHARGED_WATER_BLAST,    
    [InspectorName("放電")]
    DISCHARGE               
}

public class BabySpider : MonoBehaviour
{
    [Header("パラメータ")]
    [SerializeField]
    // パラメータ
    public BabySpiderParameter Parameter;

    [Header("攻撃判定")]
    [SerializeField]
    // 爆発攻撃判定
    private AttackHitbox m_attackHitboxPrefab;
    [SerializeField]
    // 電液攻撃判定
    private AttackHitbox m_chargedWaterHitboxPrefab;
    [SerializeField]
    // 放電攻撃判定
    private AttackHitbox m_dichargeHitboxPrefab;

    [Header("子グモタイプ")]
    [SerializeField]
    // 子グモタイプ
    BabySpiderType m_type;

    // 生成した攻撃判定
    public AttackHitbox AttackHitbox { get; private set; }
    public AttackHitbox ChargedAttackHitbox { get; private set; }
    public AttackHitbox DischargeAttackHitbox { get; private set; }


    // ステートマシーン
    private StateMachine<BabySpider> m_stateMachine;

    private void Start()
    {
        // ステートマシーンの初期化
        m_stateMachine = new StateMachine<BabySpider>(this);

        // 攻撃判定の生成
        AttackHitbox = Instantiate(m_attackHitboxPrefab, transform);
        // 攻撃判定の無効化
        AttackHitbox.DisableHitbox();
        // 攻撃判定の範囲を設定
        Transform attackTransform = AttackHitbox.GetComponent<Transform>();

        // 初期ステート・パラメータの決定
        switch (m_type)
        {
            case BabySpiderType.ELECTRIC_BLAST:
                m_stateMachine.ChangeState<BabySpiderElectricBlastIdling>();
                attackTransform.localScale =
                    Vector3.one * Parameter.ElectricExplodeAttackRange;
                break;

            case BabySpiderType.CHARGED_WATER_BLAST:
                // 電液攻撃判定の生成
                ChargedAttackHitbox = Instantiate(
                    m_chargedWaterHitboxPrefab,
                    transform
                );
                // 電液攻撃判定の無効化
                ChargedAttackHitbox.DisableHitbox();
                // 電液攻撃判定の座標を調整
                Vector3 chargeAttackHitboxPosition = transform.position;
                chargeAttackHitboxPosition.y -= 0.75f;
                ChargedAttackHitbox.transform.position =
                    chargeAttackHitboxPosition;

                m_stateMachine.ChangeState<BabySpiderChargedWaterBlastIdling>();
                attackTransform.localScale =
                    Vector3.one * Parameter.LiquidExplodeAttackRange;
                break;

            case BabySpiderType.DISCHARGE:
                // 放電攻撃判定の生成
                DischargeAttackHitbox = Instantiate(
                    m_dichargeHitboxPrefab,
                    transform
                );
                // 放電攻撃判定の無効化
                DischargeAttackHitbox.DisableHitbox();
                // 放電攻撃判定の攻撃範囲を指定
                DischargeAttackHitbox.transform.localScale =
                    Vector3.one * Parameter.DischargeAttackRange;

                m_stateMachine.ChangeState<BabySpiderDischargeIdling>();
                attackTransform.localScale =
                    Vector3.one * Parameter.DischargeExplodeAttackRange;
                break;

            default:
                break;
        }
    }

    private void Update()
    {
        // ステートマシーンの更新
        m_stateMachine.Update(Time.deltaTime);
    }

    public Transform GetPlayerTransform()
    {
        return PlayerLocator.GetPlayer();
    }
}
