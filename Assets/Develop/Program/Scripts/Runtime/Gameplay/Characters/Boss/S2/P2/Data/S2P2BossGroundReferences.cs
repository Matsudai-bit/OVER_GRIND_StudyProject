using UnityEngine;

/// <summary>地上行動の追加参照と行動履歴。既存P2 Referencesは変更しません。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossGroundReferences : MonoBehaviour
{
    // 地上行動のパラメータアセット。
    [SerializeField] private S2P2BossGroundParameterAsset m_parameters;
    // 既存Prefabの登録値を維持します。直接制御時またはParameter継承時に使用。
    [SerializeField] private GroundShockwave m_stompWavePrefab;
    // 新規設定ではPrefabを作らず、攻撃・形状Assetを直接指定できます。
    [SerializeField] private GroundShockwaveParameterAsset m_stompWaveParameters;
    // エフェクト方式（既存アセットは直接制御のまま）。
    [SerializeField] private GroundShockwaveVisualMode m_stompWaveVisualMode = GroundShockwaveVisualMode.DIRECT_PREFAB;
    // メッシュ表示とエフェクト失敗時のフォールバックに共通で使用。
    [SerializeField] private Material m_stompWaveMeshMaterial;
    // 既存EffectEmitter経由で再生するエフェクトID。
    [SerializeField] private EffectId m_stompWaveEffectId = EffectId.S2P2_BOSS_STOMP_WAVE;
    // 地上行動のアニメーションイベント受信先。
    [SerializeField] private S2P2GroundAnimationEventReceiver m_eventReceiver;
    // 現在追跡中の独立踏みつけ波。
    private GroundShockwave m_activeWave;
    /// <summary>地上行動に使用するパラメータ。</summary>
    public S2P2BossGroundParameterAsset Parameters => m_parameters;
    /// <summary>踏みつけ着地時に発生させる波Prefab。</summary>
    public GroundShockwave StompWavePrefab => m_stompWavePrefab;
    /// <summary>直接指定を優先した実際の波パラメータ。旧Prefabからの継承に対応。</summary>
    public GroundShockwaveParameterAsset StompWaveParameters =>
        GroundShockwaveSpawner.ResolveParameters(m_stompWaveParameters, m_stompWavePrefab);
    /// <summary>波の要求表示方式。</summary>
    public GroundShockwaveVisualMode StompWaveVisualMode => m_stompWaveVisualMode;
    /// <summary>既存フレームワークで使用するエフェクトID。</summary>
    public EffectId StompWaveEffectId => m_stompWaveEffectId;
    /// <summary>生成波またはフォールバックで使用するMaterial。</summary>
    public Material StompWaveMeshMaterial => m_stompWaveMeshMaterial;
    /// <summary>現在発生中の波が使用している実際の表示方式。</summary>
    public GroundShockwaveVisualMode? ActiveWaveVisualMode =>
        HasActiveWave ? m_activeWave.ActiveVisualMode : (GroundShockwaveVisualMode?)null;
    /// <summary>地上攻撃のアニメーションイベント受信先。</summary>
    public S2P2GroundAnimationEventReceiver EventReceiver => m_eventReceiver;
    /// <summary>直前に記録した地上行動。</summary>
    public S2P2BossActionId LastGroundAction { get; private set; }
    /// <summary>直前に踏みつけで使用した前脚。</summary>
    public S2P2WeakCableId PreviousStompLeg { get; private set; } = S2P2WeakCableId.FR;
    /// <summary>未完了の踏みつけ波が残っているか。</summary>
    public bool HasActiveWave => m_activeWave != null && !m_activeWave.IsCompleted;

#if UNITY_EDITOR
    /// <summary>再生要求済み区間の物理目標位置。目標が存在しない場合はnull。</summary>
    public Vector3? DebugMotionTarget { get; internal set; }
#endif

    /// <summary>踏みつけ波の必須設定とフォールバック可能な表示不備を確認します。</summary>
    /// <param name="emitter">Phase共通のEffectEmitter。</param>
    /// <param name="error">攻撃の開始を妨げる必須設定の不備。</param>
    /// <param name="warning">表示方式の警告（メッシュへ切替可能）。</param>
    /// <returns>true：波を開始可能。false：必須設定不備。</returns>
    public bool TryValidateStompWave(EffectEmitter emitter, out string error, out string warning) =>
        GroundShockwaveSpawner.TryValidate(m_stompWaveParameters, m_stompWavePrefab, m_stompWaveVisualMode,
            emitter, m_stompWaveEffectId, out error, out warning);

    /// <summary>指定位置に、ボスと独立した踏みつけ波を生成します。</summary>
    /// <param name="position">選択した脚の発生ワールド座標。</param>
    /// <param name="emitter">既存フレームワークの発生元。</param>
    /// <param name="wave">開始済みの独立波。</param>
    /// <param name="error">生成に失敗した理由。</param>
    /// <returns>true：生成成功。false：必須設定または物理初期化失敗。</returns>
    public bool TrySpawnStompWave(Vector3 position, EffectEmitter emitter, out GroundShockwave wave, out string error) =>
        GroundShockwaveSpawner.TrySpawn(m_stompWaveParameters, m_stompWavePrefab, m_stompWaveVisualMode,
            m_stompWaveMeshMaterial, emitter, m_stompWaveEffectId, position, out wave, out error);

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
