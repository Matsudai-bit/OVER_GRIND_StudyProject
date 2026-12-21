using UnityEngine;

/// <summary>地上行動の追加参照と行動履歴。既存P2 Referencesは変更しません。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossGroundReferences : MonoBehaviour
{
    // 地上行動のパラメータアセット。
    [SerializeField] private S2P2BossGroundParameterAsset m_parameters;
    // 着地時に発生させる波Prefab。
    [SerializeField] private GroundShockwave m_stompWavePrefab;
    // 地上行動のアニメーションイベント受信先。
    [SerializeField] private S2P2GroundAnimationEventReceiver m_eventReceiver;
    // 現在追跡中の独立踏みつけ波。
    private GroundShockwave m_activeWave;
    /// <summary>地上行動に使用するパラメータ。</summary>
    public S2P2BossGroundParameterAsset Parameters => m_parameters;
    /// <summary>踏みつけ着地時に発生させる波Prefab。</summary>
    public GroundShockwave StompWavePrefab => m_stompWavePrefab;
    /// <summary>地上攻撃のアニメーションイベント受信先。</summary>
    public S2P2GroundAnimationEventReceiver EventReceiver => m_eventReceiver;
    /// <summary>直前に記録した地上行動。</summary>
    public S2P2BossActionId LastGroundAction { get; private set; }
    /// <summary>直前に踏みつけで使用した前脚。</summary>
    public S2P2WeakCableId PreviousStompLeg { get; private set; } = S2P2WeakCableId.FR;
    /// <summary>未完了の踏みつけ波が残っているか。</summary>
    public bool HasActiveWave => m_activeWave != null && !m_activeWave.IsCompleted;

    /// <summary>踏みつけ開始を記録し、連続踏みつけを防ぎます。</summary>
    /// <param name="leg">使用する前脚の識別子。</param>
    public void RecordStomp(S2P2WeakCableId leg)
    {
        LastGroundAction = S2P2BossActionId.STOMP;
        PreviousStompLeg = leg;
    }

    /// <summary>壁張り付き開始を記録します（工程4の接続先）。</summary>
    public void RecordWallAttach() => LastGroundAction = S2P2BossActionId.WALL_ATTACH;

    /// <summary>波の参照のみを保持します。ボスの退出で波を破棄しません。</summary>
    /// <param name="wave">追跡する独立した衝撃波インスタンス。</param>
    public void TrackWave(GroundShockwave wave) => m_activeWave = wave;
}
