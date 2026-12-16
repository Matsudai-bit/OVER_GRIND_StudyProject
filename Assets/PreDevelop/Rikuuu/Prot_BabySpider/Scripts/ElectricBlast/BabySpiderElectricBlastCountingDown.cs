using UnityEngine;

public class BabySpiderElectricBlastCountingDown : StateBase<BabySpider>
{
    // プレイヤーのTransform
    private Transform m_playerTransform;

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
        // プレイヤーのTransformの取得
        m_playerTransform = Owner.GetPlayerTransform();

        // カウントダウンの初期化
        m_countDown = Owner.Parameter.ElectricExplodeCountTime;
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
        if(m_countDown <= 0.0f)
        {
            // 爆発状態に移行する
            Machine.ChangeState<BabySpiderElectricBlastExploding>();
        }

        // プレイヤーの方向を向く --------------------------------------------------

        // 自身のTransformを取得
        Transform transform = Owner.transform;

        // 目標地点の計算
        Vector3 targetPosition = m_playerTransform.position;
        targetPosition.y = transform.position.y;

        // プレイヤーの方向を向く
        Vector3 direction = targetPosition - transform.position;
        // プレイヤーとの距離が近すぎない場合
        if (direction.sqrMagnitude > 0.0001f)
        {
            // 目標の向きへ少しだけ回転する
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                Owner.Parameter.ElectricTurnSpeed * deltaTime
            );
        }

        // 範囲外にいるか ----------------------------------------------------------

        // 距離の2乗を求める
        float sqrDistance =
            (
                targetPosition -
                transform.position
            ).sqrMagnitude;

        // 範囲の2乗と比較
        float range = Owner.Parameter.ElectricChaseFromCountDownRange;
        if (sqrDistance >= range * range)
        {
            // 追跡状態に遷移する
            Machine.ChangeState<BabySpiderElectricBlastChasing>();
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
