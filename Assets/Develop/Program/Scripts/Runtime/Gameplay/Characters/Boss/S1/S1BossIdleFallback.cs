/// <summary>未移行のボス1 Prefabに対する既存の強制待機処理です。</summary>
public static class S1BossIdleFallback
{
    /// <summary>従来と同じ待機Stateを予約します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <returns>true：旧来のボス1用Idleを予約。false：専用Handlerが必要。</returns>
    public static bool TryForceIdle(BossController owner)
    {
        var controller = owner.AttackDamageController != null
            ? owner.AttackDamageController : owner.GetComponent<AttackDamageControllerBase>();

        // 必要な参照と処理条件を確認します。
        if (controller != null && controller is not S1BossAttackDamageController)
            return false;

        owner.StateMachine.ChangeState<BossIdleState>(0.0f);

        // 処理結果を呼び出し元へ返します。
        return true;
    }
}
