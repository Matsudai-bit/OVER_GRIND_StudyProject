/// <summary>強制待機時のステージ固有State選択をボス本体から分離します。</summary>
public interface IBossIdleStateHandler
{
    /// <summary>現在のフェーズに応じた強制待機処理を行います。</summary>
    /// <param name="owner">対象ボス。</param>
    void ForceIdle(BossController owner);
}
