using UnityEngine;
using UnityEngine.Serialization;

/// <summary>P2で使用する待機・脚別のけ反りのTriggerと監視State設定。</summary>
[CreateAssetMenu(fileName = "S2P2BossAnimationParameters", menuName = "Game/Boss/S2/P2/Animation Parameters")]
public sealed class S2P2BossAnimationParameterAsset : ScriptableObject
{
    [Header("Animator")]
    // 対象Animatorのレイヤー番号。
    [SerializeField, Min(0)] private int m_layerIndex;

    [Header("待機")]
    // 待機アニメーションを要求するTrigger。
    [SerializeField] private string m_idleTrigger = "Idle";
    // 待機中か確認するための識別子（旧フルパスも使用可）。
    [FormerlySerializedAs("m_idleStatePath")]
    [SerializeField] private string m_idleStateIdentifier = "S2P2_Idle";

    [Header("脚別のけ反り Trigger")]
    // 左前脚・右前脚・左後脚・右後脚の再生要求。
    [SerializeField] private string m_recoilTriggerFL = "Recoil_FL";
    [SerializeField] private string m_recoilTriggerFR = "Recoil_FR";
    [SerializeField] private string m_recoilTriggerRL = "Recoil_RL";
    [SerializeField] private string m_recoilTriggerRR = "Recoil_RR";

    [Header("脚別のけ反り 監視State")]
    // 各脚の専用モーションの監視識別子。旧設定も監視に使用できます。
    [SerializeField] private string m_recoilFL = "S2P2_Recoil_FL";
    [SerializeField] private string m_recoilFR = "S2P2_Recoil_FR";
    [SerializeField] private string m_recoilRL = "S2P2_Recoil_RL";
    [SerializeField] private string m_recoilRR = "S2P2_Recoil_RR";

    /// <summary>レイヤー番号。</summary>
    public int LayerIndex => m_layerIndex;

    /// <summary>待機用Trigger。</summary>
    public string IdleTrigger => m_idleTrigger;

    /// <summary>待機Stateの監視識別子。</summary>
    public string IdleStateIdentifier => m_idleStateIdentifier;

    /// <summary>指定された脚の再生Triggerを取得します。</summary>
    /// <param name="id">破壊された脚。</param>
    /// <returns>対応するTrigger。無効なIDの場合は空文字列。</returns>
    public string GetRecoilTrigger(S2P2WeakCableId id)
    {
        switch (id)
        {
            case S2P2WeakCableId.FL: return m_recoilTriggerFL;
            case S2P2WeakCableId.FR: return m_recoilTriggerFR;
            case S2P2WeakCableId.RL: return m_recoilTriggerRL;
            case S2P2WeakCableId.RR: return m_recoilTriggerRR;
            default: return string.Empty;
        }
    }

    /// <summary>指定された脚のState監視識別子を取得します。</summary>
    /// <param name="id">破壊された脚。</param>
    /// <returns>対応するState識別子。無効なIDの場合は空文字列。</returns>
    public string GetRecoilStateIdentifier(S2P2WeakCableId id)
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
