/// <summary>
/// Down/立ち上がり統合StateがP2完了時に実装する契約です。
/// 現在の地点・姿勢を維持し、移動・重力・アニメーションの進行を停止します。
/// </summary>
public interface IS2P2BossPhaseCompletionHold
{
    /// <summary>通常の終了処理・立ち上がりを経由せず、現在のダウン姿勢を維持します。</summary>
    void HoldForPhaseCompletion();
}
