using UnityEngine;

/// <summary>P2で使用するAnimatorのState名やレイヤーを保持します。</summary>
[CreateAssetMenu(fileName = "S2P2BossAnimationParameters", menuName = "Game/Boss/S2/P2/Animation Parameters")]
public sealed class S2P2BossAnimationParameterAsset : ScriptableObject
{
    [Header("Animator")]
    // Animator Layer Index
    [SerializeField, Min(0)] private int m_layerIndex;
    // Animator Stateのフルパス
    [SerializeField] private string m_idleStatePath = "Base Layer.S2P2_Idle";
    [Header("脚別のけ反り（Animator Stateフルパス）")]
    // 各脚の専用モーション
    [SerializeField] private string m_recoilFL = "Base Layer.S2P2_Recoil_FL";
    // 右前脚破壊時ののけ反り設定。
    [SerializeField] private string m_recoilFR = "Base Layer.S2P2_Recoil_FR";
    // 左後脚破壊時ののけ反り設定。
    [SerializeField] private string m_recoilRL = "Base Layer.S2P2_Recoil_RL";
    // 右後脚破壊時ののけ反り設定。
    [SerializeField] private string m_recoilRR = "Base Layer.S2P2_Recoil_RR";

    /// <summary>レイヤー番号。</summary>
    public int LayerIndex => m_layerIndex;
    /// <summary>待機状態のフルパス。</summary>
    public string IdleStatePath => m_idleStatePath;

    /// <summary>指定された脚のAnimator Stateフルパスを取得します。</summary>
    /// <param name="id">破壊された脚。</param>
    /// <returns>対応するパス。無効なIDの場合は空文字列。</returns>
    public string GetRecoilStatePath(S2P2WeakCableId id)
    {
        switch (id)
        {
            case S2P2WeakCableId.FL: return m_recoilFL;
            case S2P2WeakCableId.FR: return m_recoilFR;
            case S2P2WeakCableId.RL: return m_recoilRL;
            case S2P2WeakCableId.RR: return m_recoilRR;
            default: return string.Empty;
        }
    }
}
