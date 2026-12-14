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
    // 攻撃判定
    public AttackHitbox AttackHitbox;

    [Header("子グモタイプ")]
    [SerializeField]
    // 子グモタイプ
    BabySpiderType m_type;

    // ステートマシーン
    private StateMachine<BabySpider> m_stateMachine;

    private void Start()
    {
        // ステートマシーンの初期化
        m_stateMachine = new StateMachine<BabySpider>(this);
        switch (m_type)
        {
            case BabySpiderType.ELECTRIC_BLAST:
                // 初期ステートの決定
                m_stateMachine.ChangeState<BabySpiderElectricBlastIdling>();
                break;

            case BabySpiderType.CHARGED_WATER_BLAST:
                break;

            case BabySpiderType.DISCHARGE:
                break;

            default:
                break;
        }

        // 攻撃判定の無効化
        AttackHitbox.DisableHitbox();
        // 攻撃判定の範囲を設定
        Transform attackTransform = AttackHitbox.GetComponent<Transform>();
        attackTransform.localScale = 
            Vector3.one * Parameter.ExplodeAttackRange;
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
