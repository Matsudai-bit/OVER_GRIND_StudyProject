using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// ボス破壊可能部位の見た目を制御します。
/// </summary>
[DisallowMultipleComponent]
public sealed class BossBreakablePartVisual :
    MonoBehaviour
{
    /// <summary>
    /// メッシュのRenderer参照を解決する方法です。
    /// </summary>
    public enum MeshReferenceMode
    {
        // 既存のPrefab・Sceneを維持するため、Registry方式を既定値にします。
        [InspectorName("Registry参照")]
        REGISTRY = 0,

        // RendererをInspectorで個別に指定します。
        [InspectorName("直接指定")]
        DIRECT = 1
    }

    [Header("破壊演出")]
    [SerializeField, Header("生成座標")]
    private Transform spawnTransform;
    [SerializeField, Header("破壊音声")]
    private AudioID audioID;
    [SerializeField]
    private AudioEmitter        m_audioEmitter;
    [SerializeField, Header("破壊エフェクト")]
    private EffectDefinition m_effectDefinition;
    [SerializeField]
    private EffectEmitter m_effectEmitter;

    [Header("破壊時表示")]

    // 破壊時に適用する見た目処理
    [SerializeField]
    private BossBreakablePartBrokenVisualAction
        m_brokenVisualActions =
            BossBreakablePartBrokenVisualAction.DISABLE_NORMAL_MESH |
            BossBreakablePartBrokenVisualAction.ENABLE_BROKEN_MESH;

    [Header("メッシュ参照")]

    // 通常・破壊後Rendererの取得方式
    [SerializeField]
    private MeshReferenceMode m_meshReferenceMode = MeshReferenceMode.REGISTRY;

    // Registry方式で使用するメッシュ参照管理
    [SerializeField]
    private MeshReferenceRegistry m_meshReferenceRegistry;

    // 通常時のメッシュID
    [SerializeField]
    private string m_normalMeshId;

    // 破壊後のメッシュID
    [SerializeField]
    private string m_brokenMeshId;

    // 直接指定方式で使用する通常時のRenderer
    [SerializeField]
    private Renderer m_directNormalRenderer;

    // 直接指定方式で使用する破壊後のRenderer
    [SerializeField]
    private Renderer m_directBrokenRenderer;

    [Header("Material")]

    // Emissiveを操作するMaterial Slot
    [SerializeField, Min(0)]
    private int m_materialSlotIndex;

    // Emissive強度のShader Property名
    [SerializeField]
    private string m_emissivePropertyName =
        "_EmissiveIntencity";

    // 破壊後に設定するEmissive値
    [SerializeField, Min(0.0f)]
    private float m_brokenEmissiveValue =
        0.0f;

    // 被弾演出パラメータ
    [SerializeField, Header("被弾演出")]
    private BossBreakablePartFeedbackParameterAsset
        m_feedbackParameter;

    // 通常時のRenderer
    private Renderer m_normalRenderer;

    // 破壊後のRenderer
    private Renderer m_brokenRenderer;

    // Emissive操作用
    private MaterialPropertyBlock
        m_materialPropertyBlock;

    // Shader Property ID
    private int m_emissivePropertyID;

    // 通常時のEmissive値
    private float m_initialEmissiveValue;

    // 被弾演出Coroutine
    private Coroutine m_feedbackCoroutine;

    // Emissive制御が使用可能か
    private bool m_canControlEmissive;

    /// <summary>
    /// 被弾演出が終了したときに通知されます。
    /// </summary>
    public event Action FeedbackCompleted;

    /// <summary>
    /// 初期化します。
    /// </summary>
    private void Awake()
    {
        InitializeMeshReferences();

        InitializeEmissive();

        InitializeVisualState();
    }

    /// <summary>
    /// 被弾演出を最初から再生します。
    /// </summary>
    public void PlayDamageFeedback()
    {
        if (m_feedbackCoroutine != null)
        {
            StopCoroutine(
                m_feedbackCoroutine);

            m_feedbackCoroutine =
                null;
        }

        /*
         * 再被弾時は一度通常値へ戻し、
         * 最初から被弾演出を再生します。
         */
        RestoreEmissive();

        m_feedbackCoroutine =
            StartCoroutine(
                DamageFeedbackCoroutine());
    }

    /// <summary>
    /// 設定されている破壊時表現を適用します。
    /// </summary>
    public void SetBrokenVisual()
    {
        /*
         * 被弾演出中の場合は停止して、
         * 一度通常のEmissive値へ戻します。
         */
        StopDamageFeedback();

        if (HasBrokenVisualAction(
                BossBreakablePartBrokenVisualAction
                    .APPLY_BROKEN_EMISSIVE))
        {
            ApplyBrokenEmissive();
        }

        if (HasBrokenVisualAction(
                BossBreakablePartBrokenVisualAction
                    .DISABLE_NORMAL_MESH))
        {
            SetNormalMeshActive(
                false);
        }

        if (HasBrokenVisualAction(
                BossBreakablePartBrokenVisualAction
                    .ENABLE_BROKEN_MESH))
        {
            m_effectEmitter.PlayAt(EffectId.BOSS_BREAK_WEAKPOINT, spawnTransform.position, new());
            if (AudioManager.Instance != null)
                AudioManager.Instance.Play3DAtPosition(audioID, spawnTransform.position);
            SetBrokenMeshActive(
                true);
        }
    }

    /// <summary>
    /// 被弾演出を停止します。
    /// </summary>
    public void StopDamageFeedback()
    {
        if (m_feedbackCoroutine != null)
        {
            StopCoroutine(
                m_feedbackCoroutine);

            m_feedbackCoroutine =
                null;
        }

        RestoreEmissive();
    }

    /// <summary>
    /// 設定された方式から通常・破壊後のRendererを解決します。
    /// </summary>
    private void InitializeMeshReferences()
    {
        switch (m_meshReferenceMode)
        {
            case MeshReferenceMode.REGISTRY:
                InitializeRegistryMeshReferences();
                break;

            case MeshReferenceMode.DIRECT:
                InitializeDirectMeshReferences();
                break;

            default:
                Debug.LogError(
                    $"[{nameof(BossBreakablePartVisual)}] " +
                    $"未対応のメッシュ参照方式です: {m_meshReferenceMode}",
                    this);
                break;
        }
    }

    /// <summary>
    /// RegistryとメッシュIDからRendererを取得します。
    /// </summary>
    private void InitializeRegistryMeshReferences()
    {
        // Registry方式では指定された参照管理を必須とします。
        if (m_meshReferenceRegistry == null)
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                $"{nameof(MeshReferenceRegistry)}が設定されていません。",
                this);

            return;
        }

        InitializeNormalRenderer();

        /*
         * 破壊メッシュを使用する設定の場合のみ取得します。
         * Emissive変更だけの場合は破壊メッシュを必要としません。
         */
        if (HasBrokenVisualAction(
                BossBreakablePartBrokenVisualAction
                    .ENABLE_BROKEN_MESH))
        {
            InitializeBrokenRenderer();
        }
    }

    /// <summary>
    /// Inspectorで直接指定されたRendererを取得します。
    /// </summary>
    private void InitializeDirectMeshReferences()
    {
        // 通常Rendererを取得します。RegistryやメッシュIDは参照しません。
        m_normalRenderer = m_directNormalRenderer;

        if (m_normalRenderer == null)
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "通常Rendererが直接指定されていません。",
                this);
        }

        // 破壊後Rendererを使用する設定の場合に限り、参照を取得します。
        if (!HasBrokenVisualAction(
                BossBreakablePartBrokenVisualAction.ENABLE_BROKEN_MESH))
        {
            return;
        }

        m_brokenRenderer = m_directBrokenRenderer;

        if (m_brokenRenderer == null)
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "破壊メッシュを使用する設定ですが、破壊後Rendererが直接指定されていません。",
                this);
        }
    }

    /// <summary>
    /// Registryから通常Rendererを取得します。
    /// </summary>
    private void InitializeNormalRenderer()
    {
        if (string.IsNullOrEmpty(
                m_normalMeshId))
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "通常メッシュIDが設定されていません。",
                this);

            return;
        }

        if (!m_meshReferenceRegistry.TryGetRenderer(
                m_normalMeshId,
                out m_normalRenderer))
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                $"通常メッシュID「{m_normalMeshId}」が見つかりません。",
                this);
        }
    }

    /// <summary>
    /// Registryから破壊後Rendererを取得します。
    /// </summary>
    private void InitializeBrokenRenderer()
    {
        if (string.IsNullOrEmpty(
                m_brokenMeshId))
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "破壊メッシュを使用する設定ですが、" +
                "破壊メッシュIDが設定されていません。",
                this);

            return;
        }

        if (!m_meshReferenceRegistry.TryGetRenderer(
                m_brokenMeshId,
                out m_brokenRenderer))
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                $"破壊メッシュID「{m_brokenMeshId}」が見つかりません。",
                this);
        }
    }

    /// <summary>
    /// 初期表示状態を設定します。
    /// </summary>
    private void InitializeVisualState()
    {
        SetNormalMeshActive(
            true);

        /*
         * 破壊メッシュを使用する場合は
         * 初期状態では非表示にします。
         */
        if (m_brokenRenderer != null)
        {
            SetBrokenMeshActive(
                false);
        }
    }

    /// <summary>
    /// Emissive操作に必要な情報を初期化します。
    /// </summary>
    private void InitializeEmissive()
    {
        m_canControlEmissive =
            false;

        if (m_normalRenderer == null ||
            string.IsNullOrEmpty(
                m_emissivePropertyName))
        {
            return;
        }

        Material[] materials =
            m_normalRenderer.sharedMaterials;

        if (m_materialSlotIndex < 0 ||
            m_materialSlotIndex >=
                materials.Length)
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                $"Material Slot Index " +
                $"{m_materialSlotIndex} が範囲外です。",
                this);

            return;
        }

        Material targetMaterial =
            materials[
                m_materialSlotIndex];

        if (targetMaterial == null)
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "対象Materialが設定されていません。",
                this);

            return;
        }

        m_emissivePropertyID =
            Shader.PropertyToID(
                m_emissivePropertyName);

        if (!targetMaterial.HasProperty(
                m_emissivePropertyID))
        {
            Debug.LogError(
                $"[{nameof(BossBreakablePartVisual)}] " +
                $"Materialに " +
                $"{m_emissivePropertyName} " +
                "が存在しません。",
                this);

            return;
        }

        m_initialEmissiveValue =
            targetMaterial.GetFloat(
                m_emissivePropertyID);

        m_materialPropertyBlock =
            new MaterialPropertyBlock();

        m_canControlEmissive =
            true;
    }

    /// <summary>
    /// 被弾時のEmissive演出を実行します。
    /// </summary>
    /// <returns>被弾演出を順番に実行するCoroutine。</returns>
    private IEnumerator DamageFeedbackCoroutine()
    {
        if (!m_canControlEmissive ||
            m_feedbackParameter == null)
        {
            FeedbackCompleted?.Invoke();

            m_feedbackCoroutine =
                null;

            yield break;
        }

        float maxEmissive =
            m_initialEmissiveValue +
            m_feedbackParameter.EmissiveIncrease;

        // Emissive上昇
        yield return ChangeEmissiveCoroutine(
            m_initialEmissiveValue,
            maxEmissive,
            m_feedbackParameter.RiseDuration,
            m_feedbackParameter.RiseCurve);

        // Emissive下降
        yield return ChangeEmissiveCoroutine(
            maxEmissive,
            m_initialEmissiveValue,
            m_feedbackParameter.FallDuration,
            m_feedbackParameter.FallCurve);

        RestoreEmissive();

        m_feedbackCoroutine =
            null;

        FeedbackCompleted?.Invoke();
    }

    /// <summary>
    /// Emissive値を指定時間で変更します。
    /// </summary>
    /// <param name="startValue">補間開始時のEmissive値。</param>
    /// <param name="endValue">補間終了時のEmissive値。</param>
    /// <param name="duration">補間にかける秒数。</param>
    /// <param name="curve">補間の進行度を評価するカーブ。未設定時は線形補間。</param>
    /// <returns>指定時間でEmissiveを補間するCoroutine。</returns>
    private IEnumerator ChangeEmissiveCoroutine(
        float startValue,
        float endValue,
        float duration,
        AnimationCurve curve)
    {
        if (duration <= 0.0f)
        {
            SetEmissive(
                endValue);

            yield break;
        }

        float elapsedTime =
            0.0f;

        while (elapsedTime <
               duration)
        {
            elapsedTime +=
                Time.deltaTime;

            float normalizedTime =
                Mathf.Clamp01(
                    elapsedTime /
                    duration);

            float curveValue =
                curve != null
                    ? curve.Evaluate(
                        normalizedTime)
                    : normalizedTime;

            float emissive =
                Mathf.LerpUnclamped(
                    startValue,
                    endValue,
                    curveValue);

            SetEmissive(
                emissive);

            yield return null;
        }

        SetEmissive(
            endValue);
    }

    /// <summary>
    /// 破壊時のEmissive値を適用します。
    /// </summary>
    private void ApplyBrokenEmissive()
    {
        if (!m_canControlEmissive)
        {
            Debug.LogWarning(
                $"[{nameof(BossBreakablePartVisual)}] " +
                "破壊時Emissiveが設定されていますが、" +
                "Emissiveを操作できません。",
                this);

            return;
        }

        SetEmissive(
            m_brokenEmissiveValue);
    }

    /// <summary>
    /// Emissive値を設定します。
    /// </summary>
    /// <param name="value">対象Material Slotに適用するEmissive値。</param>
    private void SetEmissive(
        float value)
    {
        if (!m_canControlEmissive ||
            m_normalRenderer == null)
        {
            return;
        }

        m_normalRenderer.GetPropertyBlock(
            m_materialPropertyBlock,
            m_materialSlotIndex);

        m_materialPropertyBlock.SetFloat(
            m_emissivePropertyID,
            value);

        m_normalRenderer.SetPropertyBlock(
            m_materialPropertyBlock,
            m_materialSlotIndex);
    }

    /// <summary>
    /// Emissiveを通常値へ戻します。
    /// </summary>
    private void RestoreEmissive()
    {
        if (!m_canControlEmissive)
        {
            return;
        }

        SetEmissive(
            m_initialEmissiveValue);
    }

    /// <summary>
    /// 通常メッシュの有効状態を設定します。
    /// </summary>
    /// <param name="isActive">通常メッシュのGameObjectを有効にするか。</param>
    private void SetNormalMeshActive(
        bool isActive)
    {
        if (m_normalRenderer == null)
        {
            return;
        }

        m_normalRenderer.gameObject.SetActive(
            isActive);
    }

    /// <summary>
    /// 破壊メッシュの有効状態を設定します。
    /// </summary>
    /// <param name="isActive">破壊後メッシュのGameObjectを有効にするか。</param>
    private void SetBrokenMeshActive(
        bool isActive)
    {
        if (m_brokenRenderer == null)
        {
            return;
        }

        m_brokenRenderer.gameObject.SetActive(
            isActive);
    }

    /// <summary>
    /// 指定した破壊時表現が有効か確認します。
    /// </summary>
    /// <param name="action">確認する破壊時表現のフラグ。</param>
    /// <returns>
    /// true：指定されたフラグがすべて有効です。
    /// false：指定されたフラグの一部または全部が無効です。
    /// </returns>
    private bool HasBrokenVisualAction(
        BossBreakablePartBrokenVisualAction action)
    {
        return
            (m_brokenVisualActions & action) ==
            action;
    }
}