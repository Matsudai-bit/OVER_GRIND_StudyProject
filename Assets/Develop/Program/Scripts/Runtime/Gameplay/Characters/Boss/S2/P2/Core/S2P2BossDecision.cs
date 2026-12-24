using UnityEngine;

/// <summary>P2の行動選択のみを担当します。乱数を外部入力にすることで検証可能にします。</summary>
public static class S2P2BossDecision
{
    /// <summary>地上行動を選択します。連続踏みつけは禁止します。</summary>
    /// <param name="parameters">選択設定。</param>
    /// <param name="lastGroundAction">最後に確定した地上行動（踏みつけ又は壁行動）。</param>
    /// <param name="canStomp">踏みつけ可能か。</param>
    /// <param name="canAttach">壁張り付き可能か。</param>
    /// <param name="roll">0以上1未満の乱数。</param>
    /// <returns>踏みつけ、壁張り付き、又は待機。</returns>
    public static S2P2BossActionId SelectGround(
        S2P2BossDecisionParameterAsset parameters, S2P2BossActionId lastGroundAction,
        bool canStomp, bool canAttach, float roll)
    {
        // 必要な参照と処理条件を確認します。
        if (parameters == null)
            return S2P2BossActionId.IDLE;

        if (lastGroundAction == S2P2BossActionId.STOMP)
            canStomp = false;

        if (!canStomp)
            return canAttach ? S2P2BossActionId.WALL_ATTACH : S2P2BossActionId.IDLE;
        if (!canAttach)
            return S2P2BossActionId.STOMP;

        float chance = lastGroundAction == S2P2BossActionId.WALL_ATTACH
            ? parameters.StompAfterWallProbability : parameters.StompProbability;

        // 処理結果を呼び出し元へ返します。
        return IsSelected(roll, chance)
            ? S2P2BossActionId.STOMP : S2P2BossActionId.WALL_ATTACH;
    }

    /// <summary>壁行動を順次抽選し、全て利用不可なら飛び降ります。</summary>
    /// <param name="parameters">選択設定。</param>
    /// <param name="canSpider">子蜘蛛射出可能か。</param>
    /// <param name="canWave">電撃波可能か。</param>
    /// <param name="canCharge">突進可能か。</param>
    /// <param name="spiderRoll">子蜘蛛抽選用乱数。</param>
    /// <param name="waveRoll">電撃波抽選用乱数。</param>
    /// <param name="fallbackRoll">利用可能な残り行動の抽選用乱数。</param>
    /// <returns>壁行動または飛び降り。</returns>
    public static S2P2BossActionId SelectWall(
        S2P2BossDecisionParameterAsset parameters, bool canSpider, bool canWave,
        bool canCharge, float spiderRoll, float waveRoll, float fallbackRoll)
    {
        // 必要な参照と処理条件を確認します。
        if (parameters == null)
            return S2P2BossActionId.DROP;

        if (canSpider && IsSelected(spiderRoll, parameters.SpiderProbability))
            return S2P2BossActionId.CHILD_SPIDER_LAUNCH;
        if (canWave && IsSelected(waveRoll, parameters.WireShockwaveProbability))
            return S2P2BossActionId.WIRE_SHOCKWAVE;
        if (canCharge)
            return S2P2BossActionId.CHARGE;

        // 突進が利用不可の場合、既に抽選から漏れた使用可能行動へフォールバック。
        if (canSpider && canWave)
        {
            float spiderWeight = parameters.SpiderProbability;
            float waveWeight = (1f - spiderWeight) * parameters.WireShockwaveProbability;
            float total = spiderWeight + waveWeight;
            float normalized = total > 0f ? spiderWeight / total : 0.5f;
            return IsSelected(fallbackRoll, normalized)
                ? S2P2BossActionId.CHILD_SPIDER_LAUNCH : S2P2BossActionId.WIRE_SHOCKWAVE;
        }
        if (canSpider) return S2P2BossActionId.CHILD_SPIDER_LAUNCH;
        if (canWave) return S2P2BossActionId.WIRE_SHOCKWAVE;

        // 処理結果を呼び出し元へ返します。
        return S2P2BossActionId.DROP;
    }

    /// <summary>プレイヤーの相対方向から踏みつけクリップの前脚IDを選択します。</summary>
    /// <param name="boss">ボス姿勢。</param>
    /// <param name="playerPosition">プレイヤー位置。</param>
    /// <param name="previousLeg">正面同値の場合に交互選択するための前回ID。</param>
    /// <returns>FLまたはFR。</returns>
    public static S2P2WeakCableId SelectStompLeg(Transform boss, Vector3 playerPosition, S2P2WeakCableId previousLeg)
    {
        // 必要な参照と処理条件を確認します。
        if (boss == null)
            return S2P2WeakCableId.FR;

        return SelectStompLeg(boss.right, playerPosition - boss.position, previousLeg);
    }

    /// <summary>ボスの右方向と対象への相対方向から前脚を選択します。</summary>
    /// <param name="right">ボスの右方向。</param>
    /// <param name="targetDirection">判定原点から対象への方向。</param>
    /// <param name="previousLeg">正面同値時に交互選択する前回の脚。</param>
    /// <returns>FLまたはFR。</returns>
    public static S2P2WeakCableId SelectStompLeg(Vector3 right, Vector3 targetDirection, S2P2WeakCableId previousLeg)
    {
        // 左右の位置関係から使用する脚を判定します。
        float side = Vector3.Dot(right, targetDirection);
        if (Mathf.Approximately(side, 0f))
            return previousLeg == S2P2WeakCableId.FL ? S2P2WeakCableId.FR : S2P2WeakCableId.FL;

        // 処理結果を呼び出し元へ返します。
        return side > 0f ? S2P2WeakCableId.FR : S2P2WeakCableId.FL;
    }

    /// <summary>端点0/1でも確率通りに判定します。</summary>
    /// <param name="roll">選択判定に用いる0以上1未満の乱数。</param>
    /// <param name="probability">選択する確率（0〜1）。</param>
    /// <returns>true：抽選で選択されました。false：選択されませんでした。</returns>
    private static bool IsSelected(float roll, float probability)
    {
        return probability >= 1f || (probability > 0f && Mathf.Clamp01(roll) < probability);
    }
}
