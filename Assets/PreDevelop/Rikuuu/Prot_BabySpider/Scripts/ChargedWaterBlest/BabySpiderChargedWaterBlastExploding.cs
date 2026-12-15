using Unity.VisualScripting;
using UnityEngine;
using static UnityEngine.UI.GridLayoutGroup;

public class BabySpiderChargedWaterBlastExploding : StateBase<BabySpider>
{
    // 爆発の攻撃判定のの残り出現時間
    private float m_explodeTime = 0.0f;

    // ---------------------------------------------------------------
    // ステート共通処理
    // ---------------------------------------------------------------

    /// <summary>
    /// 状態開始時に呼ばれる
    /// </summary>
    protected override void OnStartState()
    {
        // 残り時間の初期化
        m_explodeTime = Owner.Parameter.LiquidExplodeTime;

        // 爆発攻撃判定の有効化
        Owner.AttackHitbox.EnableHitbox();

        // 電液攻撃判定の有効化
        Owner.ChargedAttackHitbox.EnableHitbox();
        // 電液攻撃判定を子グモから切り離す
        Owner.ChargedAttackHitbox.transform.SetParent(null, true);
        // 電液攻撃判定の出現時間の後に削除する
        Object.Destroy(
            Owner.ChargedAttackHitbox.gameObject,
            Owner.Parameter.LiquidChargedHitboxTime
        );
    }

    /// <summary>
    /// 一定間隔の更新処理
    /// </summary>
    protected override void OnFixedUpdate()
    {
    }

    /// <summary>
    /// 毎フレームの更新処理
    /// </summary>
    /// <param name="deltaTime">前フレームからの経過時間</param>
    protected override void OnUpdate(float deltaTime)
    {
        // 残り時間の計算
        m_explodeTime -= deltaTime;
        // 残り時間が0になったら
        if(m_explodeTime <= 0.0f)
        {
            // 攻撃判定の無効化
            Owner.AttackHitbox.DisableHitbox();
            // 自身の削除
            Object.Destroy(Owner.gameObject);
        }
    }

    /// <summary>
    /// 描画処理
    /// </summary>
    protected override void OnDraw()
    {
    }

    /// <summary>
    /// 状態終了時に呼ばれる
    /// </summary>
    protected override void OnExitState()
    {
    }
}
