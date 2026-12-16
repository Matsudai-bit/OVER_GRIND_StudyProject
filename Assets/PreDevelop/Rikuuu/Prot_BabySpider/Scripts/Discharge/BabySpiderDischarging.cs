using UnityEngine;

public class BabySpiderDischarging : StateBase<BabySpider>
{
    // カウントダウン
    private float m_countDown = 0.0f;

    // ---------------------------------------------------------------
    // ステート共通処理
    // ---------------------------------------------------------------

    /// <summary>
    /// 状態開始時に呼ばれる
    /// </summary>
    protected override void OnStartState()
    {
        // カウントダウンの初期化
        m_countDown = Owner.Parameter.DischargingTime;

        // 攻撃判定の有効化
        Owner.DischargeAttackHitbox.EnableHitbox();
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
        // カウントダウン ----------------------------------------------------------

        // カウントを減らす
        m_countDown -= deltaTime;
        // 0以下になったら
        if (m_countDown <= 0.0f)
        {
            // 放電攻撃判定を無効にする
            Owner.DischargeAttackHitbox.DisableHitbox();
            // 爆発シーケンス状態に移行する
            Machine.ChangeState<BabySpiderDischargeExploding>();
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
