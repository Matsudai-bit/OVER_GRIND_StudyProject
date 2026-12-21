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

    /// <summary>
    /// 被弾時の見た目を変更する方式です。
    /// </summary>
    public enum DamageFeedbackMode
    {
        // 既存設定を維持するため、Emissive方式を既定値にします。
        [InspectorName("Emissive変更")]
        EMISSIVE = 0,

        // 指定したMaterialへ一定時間だけ変更します。
        [InspectorName("Material切り替え")]
        MATERIAL_SWAP = 1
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

    // 被弾演出と破壊時Emissiveの変更対象となるMaterial Slot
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

    [Header("被弾演出")]

    // 被弾時の表示変更方式
    [SerializeField]
    private DamageFeedbackMode m_damageFeedbackMode = DamageFeedbackMode.EMISSIVE;

    // Emissive方式で使用する被弾演出パラメータ
    [SerializeField]
    private BossBreakablePartFeedbackParameterAsset
        m_feedbackParameter;

    // Material切り替え方式で一時的に適用するMaterial
    [SerializeField]
    private Material m_damageFeedbackMaterial;

    // Material切り替えを維持する時間（ゲーム内秒）
    [SerializeField, Min(0.0f)]
    private float m_materialFeedbackDuration = 0.5f;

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

    // Emissiveによる被弾演出が再生中か
    private bool m_isEmissiveFeedbackActive;

    // Material切り替え開始時に確保したRendererとSlot
    private Renderer m_materialFeedbackRenderer;
    private int m_materialFeedbackSlotIndex;

    // 被弾前に対象Slotへ設定されていたMaterial
    private Material m_originalFeedbackMaterial;

    // この演出が対象Slotへ設定したMaterial
    private Material m_appliedFeedbackMaterial;

    // 自身がMaterialを一時的に切り替えているか
    private bool m_isMaterialFeedbackActive;

    /// <summary>
    /// 被弾演出が終了したときに通知されます。
    /// </summary>
    public event Action FeedbackCompleted;

    /// <summary>
    /// 初期化します。
    /// </summary>
    private void Awake()
    {
        // Registry・直接指定のどちらからでもRendererを解決します。
        InitializeMeshReferences();

        // 被弾演出または破壊時にEmissiveを操作する場合のみ初期化します。
        if (m_damageFeedbackMode == DamageFeedbackMode.EMISSIVE ||
            HasBrokenVisualAction(BossBreakablePartBrokenVisualAction.APPLY_BROKEN_EMISSIVE))
        {
            InitializeEmissive();
        }

        // 通常・破壊後の初期表示を設定します。
        InitializeVisualState();
    }

    /// <summary>
    /// 無効化時に一時的なMaterialやEmissiveの変更を解除します。
    /// </summary>
    private void OnDisable()
    {
        StopDamageFeedback();
    }

    /// <summary>
    /// 設定された方式で被弾演出を最初から再生します。
    /// </summary>
    public void PlayDamageFeedback()
    {
        // 再被弾時は前回演出の表示を戻してから再生し直します。
        StopDamageFeedback();

        // 非アクティブ時にCoroutineを開始せず、破壊待ちを残さないようにします。
        if (!isActiveAndEnabled)
        {
            FeedbackCompleted?.Invoke();
            return;
        }

        // 選択された方式の演出のみを実行します。
        switch (m_damageFeedbackMode)
        {
            case DamageFeedbackMode.EMISSIVE:
                PlayEmissiveFeedback();
                break;

            case DamageFeedbackMode.MATERIAL_SWAP:
                PlayMaterialFeedback();
                break;

            default:
                Debug.LogError(
                    $"[{nameof(BossBreakablePartVisual)}] 未対応の被弾演出方式です: {m_damageFeedbackMode}",
                    this);

                // 設定不備でも部位の破壊処理が進められるようにします。
                FeedbackCompleted?.Invoke();
                break;
        }
    }

    /// <summary>
    /// Emissive方式の被弾演出を開始します。
    /// </summary>
    private void PlayEmissiveFeedback()
    {
        // 初期化後にInspectorで方式を変更した場合も参照を解決できます。
        if (!m_canControlEmissive)
        {
            InitializeEmissive();
        }

        // 演出できない場合は即座に完了し、破壊待ちを残しません。
        if (!m_canControlEmissive || m_feedbackParameter == null)
        {
            FeedbackCompleted?.Invoke();
            return;
        }

        // 通常値から演出を開始します。
        RestoreEmissive();
        m_isEmissiveFeedbackActive = true;
        m_feedbackCoroutine = StartCoroutine(DamageFeedbackCoroutine());
    }

    /// <summary>
    /// 指定Materialに切り替えて被弾演出を開始します。
    /// </summary>
    private void PlayMaterialFeedback()
    {
        // 設定不備または表示時間が0の場合は、演出せずに完了します。
        if (!TryBeginMaterialFeedback())
        {
            FeedbackCompleted?.Invoke();
            return;
        }

        // Materialを指定時間だけ維持します。
        m_feedbackCoroutine = StartCoroutine(MaterialFeedbackCoroutine(m_materialFeedbackDuration));
    }

    /// <summary>
    /// 設定されている破壊時表現を適用します。
    /// </summary>
    public void SetBrokenVisual()
    {
        // 一時的なMaterialまたはEmissiveを解除してから破壊時表現を適用します。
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
        // 進行中の演出を停止します。明示停止では完了通知を行いません。
        if (m_feedbackCoroutine != null)
        {
            StopCoroutine(m_feedbackCoroutine);
            m_feedbackCoroutine = null;
        }

        // 選択方式にかかわらず、自身が変更した表示を解除します。
        RestoreDamageFeedbackVisual();
    }

    /// <summary>
    /// 被弾演出で一時変更した表示を通常状態へ戻します。
    /// </summary>
    private void RestoreDamageFeedbackVisual()
    {
        // Materialを切り替えていた場合は、先に元のMaterialへ戻します。
        RestoreDamageMaterial();

        // Emissive演出を実行していた場合だけ値を戻します。
        if (m_isEmissiveFeedbackActive)
        {
            m_isEmissiveFeedbackActive = false;
            RestoreEmissive();
        }
    }

    /// <summary>
    /// 表示を通常状態に戻して被弾演出の完了を通知します。
    /// </summary>
    private void CompleteDamageFeedback()
    {
        // 完了通知から破壊処理が呼ばれても、演出中の表示が残らないようにします。
        m_feedbackCoroutine = null;
        RestoreDamageFeedbackVisual();

        FeedbackCompleted?.Invoke();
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
        // 上昇演出の到達値を計算します。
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

        // 通常表示に戻した後、破壊可能部位へ完了を通知します。
        CompleteDamageFeedback();
    }

    /// <summary>
    /// 被弾前のMaterialを保持して対象Slotだけを一時的に変更します。
    /// </summary>
    /// <returns>
    /// true：Materialの切り替えを開始しました。
    /// false：参照・Slot・表示時間が無効、または表示時間が0です。
    /// </returns>
    private bool TryBeginMaterialFeedback()
    {
        // 設定不足や無効な時間を検証します。
        if (m_normalRenderer == null || m_damageFeedbackMaterial == null ||
            float.IsNaN(m_materialFeedbackDuration) || float.IsInfinity(m_materialFeedbackDuration) ||
            m_materialFeedbackDuration < 0.0f)
        {
            Debug.LogWarning(
                $"[{nameof(BossBreakablePartVisual)}] Material切り替えのRenderer・Material・表示時間を確認してください。",
                this);
            return false;
        }

        if (m_materialFeedbackDuration == 0.0f)
        {
            return false;
        }

        // 現在のMaterial配列を取得し、変更対象Slotが有効か確認します。
        Material[] materials = m_normalRenderer.sharedMaterials;
        if (m_materialSlotIndex < 0 || m_materialSlotIndex >= materials.Length)
        {
            Debug.LogWarning(
                $"[{nameof(BossBreakablePartVisual)}] 被弾演出のMaterial Slot Index {m_materialSlotIndex} が範囲外です。",
                this);
            return false;
        }

        // 元の参照を保存します。再被弾や停止時にも同じSlotを復元できます。
        m_materialFeedbackRenderer = m_normalRenderer;
        m_materialFeedbackSlotIndex = m_materialSlotIndex;
        m_originalFeedbackMaterial = materials[m_materialSlotIndex];
        m_appliedFeedbackMaterial = m_damageFeedbackMaterial;

        // Material Asset自体は変更せず、Rendererの対象Slotのみ差し替えます。
        materials[m_materialSlotIndex] = m_appliedFeedbackMaterial;
        m_materialFeedbackRenderer.sharedMaterials = materials;
        m_isMaterialFeedbackActive = true;
        return true;
    }

    /// <summary>
    /// 被弾Materialの表示時間が終了するまで待機します。
    /// </summary>
    /// <param name="duration">被弾Materialを表示するゲーム内秒数。</param>
    /// <returns>Material表示時間を待機し、被弾演出を完了させるCoroutine。</returns>
    private IEnumerator MaterialFeedbackCoroutine(float duration)
    {
        yield return new WaitForSeconds(duration);

        CompleteDamageFeedback();
    }

    /// <summary>
    /// 自身が差し替えたMaterial Slotを元の参照に戻します。
    /// </summary>
    private void RestoreDamageMaterial()
    {
        // 切り替えを行っていない場合は何も変更しません。
        if (!m_isMaterialFeedbackActive)
        {
            return;
        }

        // 自身が設定したMaterialがまだ残っている場合だけ復元します。
        // 他の演出が設定したMaterialや別Slotの変更を上書きしません。
        if (m_materialFeedbackRenderer != null)
        {
            Material[] materials = m_materialFeedbackRenderer.sharedMaterials;
            if (m_materialFeedbackSlotIndex >= 0 &&
                m_materialFeedbackSlotIndex < materials.Length &&
                materials[m_materialFeedbackSlotIndex] == m_appliedFeedbackMaterial)
            {
                materials[m_materialFeedbackSlotIndex] = m_originalFeedbackMaterial;
                m_materialFeedbackRenderer.sharedMaterials = materials;
            }
        }

        // 演出が所有していた参照を解除します。
        m_isMaterialFeedbackActive = false;
        m_materialFeedbackRenderer = null;
        m_originalFeedbackMaterial = null;
        m_appliedFeedbackMaterial = null;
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