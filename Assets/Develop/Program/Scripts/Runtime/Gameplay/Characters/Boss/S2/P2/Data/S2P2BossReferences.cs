using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>P2で使用するステージ参照、ボス参照、パラメータを保持します。</summary>
[DisallowMultipleComponent]
public sealed class S2P2BossReferences : MonoBehaviour
{
    /// <summary>壁・ワイヤー・弱点それぞれの必要地点数。</summary>
    public const int SLOT_COUNT = 4;

    [Header("パラメータ")]
    // 意思決定用パラメータ
    [SerializeField] private S2P2BossDecisionParameterAsset m_decisionParameters;
    // Stateの動作用パラメータ
    [SerializeField] private S2P2BossStateParameterAsset m_stateParameters;
    // アニメーションの接続設定
    [SerializeField] private S2P2BossAnimationParameterAsset m_animationParameters;

    [Header("ステージ固定地点")]
    // 壁地点
    [SerializeField] private S2P2WallSlot[] m_wallSlots = new S2P2WallSlot[SLOT_COUNT];
    // 飛び降り地点
    [SerializeField] private Transform m_dropLandingPose;
    // 子蜘蛛配置範囲
    [SerializeField] private Collider m_childSpiderLandingArea;

    [Header("ワイヤー")]
    // 太ワイヤー射出口
    [SerializeField] private Transform m_wireThickLaunchOrigin;
    // 細ワイヤー射出口と着地点
    [SerializeField] private S2P2WireSlot[] m_wireSlots = new S2P2WireSlot[SLOT_COUNT];

    [Header("ボスモデル")]
    // 弱点部位
    [SerializeField] private S2P2WeakCableSlot[] m_weakCableSlots = new S2P2WeakCableSlot[SLOT_COUNT];
    // 子蜘蛛射出口
    [SerializeField] private Transform m_childSpiderLaunchOrigin;
    // 挟角先端
    [SerializeField] private Transform m_fangImpactPoint;
    // ダウンエフェクト位置
    [SerializeField] private Transform m_downFxOrigin;
    // 踏みつけ波の発生位置
    [SerializeField] private Transform m_stompWaveOriginFL;
    // 右前脚の踏みつけ波発生地点。
    [SerializeField] private Transform m_stompWaveOriginFR;

    /// <summary>意思決定パラメータ。</summary>
    public S2P2BossDecisionParameterAsset DecisionParameters => m_decisionParameters;
    /// <summary>状態動作パラメータ。</summary>
    public S2P2BossStateParameterAsset StateParameters => m_stateParameters;
    /// <summary>アニメーションパラメータ。</summary>
    public S2P2BossAnimationParameterAsset AnimationParameters => m_animationParameters;
    /// <summary>飛び降り着地姿勢。</summary>
    public Transform DropLandingPose => m_dropLandingPose;
    /// <summary>子蜘蛛配置範囲。</summary>
    public Collider ChildSpiderLandingArea => m_childSpiderLandingArea;
    /// <summary>子蜘蛛射出口。</summary>
    public Transform ChildSpiderLaunchOrigin => m_childSpiderLaunchOrigin;
    /// <summary>太ワイヤー射出口。</summary>
    public Transform WireThickLaunchOrigin => m_wireThickLaunchOrigin;
    /// <summary>挟角の位置。</summary>
    public Transform FangImpactPoint => m_fangImpactPoint;
    /// <summary>ダウンエフェクト接続先。</summary>
    public Transform DownFxOrigin => m_downFxOrigin;
    /// <summary>左前踏みつけ波の発生点。</summary>
    public Transform StompWaveOriginFL => m_stompWaveOriginFL;
    /// <summary>右前踏みつけ波の発生点。</summary>
    public Transform StompWaveOriginFR => m_stompWaveOriginFR;

    /// <summary>壁地点IDに対応する参照を取得します。</summary>
    /// <param name="id">壁地点ID。</param>
    /// <param name="slot">対応する地点。</param>
    /// <returns>true：取得成功。false：未設定。</returns>
    public bool TryGetWallSlot(S2P2WallSlotId id, out S2P2WallSlot slot)
    {
        slot = Array.Find(m_wallSlots ?? Array.Empty<S2P2WallSlot>(),
            value => value != null && value.Id == id);
        return slot != null;
    }

    /// <summary>細ワイヤーIDに対応する参照を取得します。</summary>
    /// <param name="id">細ワイヤーID。</param>
    /// <param name="slot">対応する地点。</param>
    /// <returns>true：取得成功。false：未設定。</returns>
    public bool TryGetWireSlot(S2P2WireSlotId id, out S2P2WireSlot slot)
    {
        slot = Array.Find(m_wireSlots ?? Array.Empty<S2P2WireSlot>(),
            value => value != null && value.Id == id);
        return slot != null;
    }

    /// <summary>脚IDに対応する弱点を取得します。</summary>
    /// <param name="id">脚ID。</param>
    /// <param name="slot">対応する弱点。</param>
    /// <returns>true：取得成功。false：未設定。</returns>
    public bool TryGetWeakCableSlot(S2P2WeakCableId id, out S2P2WeakCableSlot slot)
    {
        slot = Array.Find(m_weakCableSlots ?? Array.Empty<S2P2WeakCableSlot>(),
            value => value != null && value.Id == id);
        return slot != null && slot.Part != null;
    }

    /// <summary>弱点4本の設定が揃い、同じ部位を重複登録していないことを確認します。</summary>
    /// <returns>true：有効。false：設定不備。</returns>
    public bool ValidateWeakCables()
    {
        // 必要な参照と処理条件を確認します。
        if (m_weakCableSlots == null || m_weakCableSlots.Length != SLOT_COUNT)
            return false;

        var parts = new HashSet<BossBreakablePart>();
        var ids = new HashSet<S2P2WeakCableId>();
        foreach (var slot in m_weakCableSlots)
        {
            if (slot == null || slot.Part == null ||
                !Enum.IsDefined(typeof(S2P2WeakCableId), slot.Id) ||
                !ids.Add(slot.Id) || !parts.Add(slot.Part))
                return false;
        }

        // 処理結果を呼び出し元へ返します。
        return ids.Count == SLOT_COUNT;
    }

    /// <summary>壁地点の設定を確認し、最も遠い到着地点を選択します。</summary>
    /// <param name="playerPosition">比較するプレイヤー座標。</param>
    /// <param name="slot">選択された壁地点。</param>
    /// <returns>true：取得成功。false：使用可能な壁地点なし。</returns>
    public bool TrySelectFarthestWall(Vector3 playerPosition, out S2P2WallSlot slot)
    {
        slot = null;
        float bestDistance = -1f;

        // ID順とすることでHierarchyの並び順に依存しません。
        for (int index = 0; index < SLOT_COUNT; ++index)
        {
            if (!TryGetWallSlot((S2P2WallSlotId)index, out var candidate) ||
                candidate.AttachPose == null || candidate.WireAnchor == null ||
                candidate.DownLandingPose == null || candidate.ChargeFallbackPose == null)
                continue;

            float distance = (candidate.AttachPose.position - playerPosition).sqrMagnitude;
            if (distance <= bestDistance)
                continue;

            bestDistance = distance;
            slot = candidate;
        }

        // 処理結果を呼び出し元へ返します。
        return slot != null;
    }

    /// <summary>Inspector上から参照の登録状態を確認します。</summary>
    [ContextMenu("P2 参照を検証")]
    private void ValidateReferences()
    {
        if (!ValidateWeakCables())
            Debug.LogError("[S2P2] 弱点ケーブル4本のID/部位設定に不足または重複があります。", this);

        // 必要な参照と処理条件を確認します。
        if (m_wallSlots == null || m_wallSlots.Length != SLOT_COUNT)
            Debug.LogWarning("[S2P2] 壁地点の要素数が4ではありません。", this);
        if (m_wireSlots == null || m_wireSlots.Length != SLOT_COUNT)
            Debug.LogWarning("[S2P2] 細ワイヤー地点の要素数が4ではありません。", this);

        for (int index = 0; index < SLOT_COUNT; ++index)
        {
            if (!TryGetWallSlot((S2P2WallSlotId)index, out var wall) ||
                wall.AttachPose == null || wall.WireAnchor == null ||
                wall.DownLandingPose == null || wall.ChargeFallbackPose == null)
                Debug.LogWarning($"[S2P2] 壁地点 {index + 1:00} に未設定の参照があります。", this);

            if (!TryGetWireSlot((S2P2WireSlotId)index, out var wire) ||
                wire.LaunchOrigin == null || wire.GroundAnchor == null)
                Debug.LogWarning($"[S2P2] 細ワイヤー地点 {index + 1:00} に未設定の参照があります。", this);
        }
        if (m_decisionParameters == null || m_stateParameters == null || m_animationParameters == null)
            Debug.LogError("[S2P2] パラメータAssetを設定してください。", this);
    }
}
