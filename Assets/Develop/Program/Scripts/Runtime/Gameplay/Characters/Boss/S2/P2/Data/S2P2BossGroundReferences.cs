using UnityEngine;

/// <summary>地上行動の追加参照と行動履歴。既存P2 Referencesは変更しません。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossGroundReferences : MonoBehaviour
{
    [SerializeField] private S2P2BossGroundParameterAsset m_parameters;
    [SerializeField] private GroundShockwave m_stompWavePrefab;
    [SerializeField] private S2P2GroundAnimationEventReceiver m_eventReceiver;
    private GroundShockwave m_activeWave;
    public S2P2BossGroundParameterAsset Parameters => m_parameters;
    public GroundShockwave StompWavePrefab => m_stompWavePrefab;
    public S2P2GroundAnimationEventReceiver EventReceiver => m_eventReceiver;
    public S2P2BossActionId LastGroundAction { get; private set; }
    public S2P2WeakCableId PreviousStompLeg { get; private set; } = S2P2WeakCableId.FR;
    public bool HasActiveWave => m_activeWave != null && !m_activeWave.IsCompleted;

    /// <summary>踏みつけ開始を記録し、連続踏みつけを防ぎます。</summary>
    public void RecordStomp(S2P2WeakCableId leg)
    {
        LastGroundAction = S2P2BossActionId.STOMP;
        PreviousStompLeg = leg;
    }

    /// <summary>壁張り付き開始を記録します（工程4の接続先）。</summary>
    public void RecordWallAttach() => LastGroundAction = S2P2BossActionId.WALL_ATTACH;

    /// <summary>波の参照のみを保持します。ボスの退出で波を破棄しません。</summary>
    public void TrackWave(GroundShockwave wave) => m_activeWave = wave;
}
