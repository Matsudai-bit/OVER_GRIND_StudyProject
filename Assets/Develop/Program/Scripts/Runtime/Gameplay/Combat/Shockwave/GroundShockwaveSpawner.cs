using UnityEngine;

/// <summary>波Prefabの有無や表示方式に依存せず独立したGroundShockwaveを生成します。</summary>
public static class GroundShockwaveSpawner
{
    /// <summary>直接指定された波パラメータを優先し、未指定なら既存Prefabから取得します。</summary>
    /// <param name="parameters">直接指定されたAsset。</param>
    /// <param name="prefab">互換用の波Prefab。</param>
    /// <returns>実際に使用するパラメータ。取得できない場合はnull。</returns>
    public static GroundShockwaveParameterAsset ResolveParameters(GroundShockwaveParameterAsset parameters, GroundShockwave prefab) =>
        parameters != null ? parameters : (prefab != null ? prefab.Parameters : null);

    /// <summary>必須の攻撃・物理設定と、フォールバック可能な表示不備を分けて確認します。</summary>
    /// <param name="parameters">直接指定されたAsset。</param>
    /// <param name="prefab">直接制御または互換用のPrefab。</param>
    /// <param name="mode">表示方式。</param>
    /// <param name="emitter">既存基盤の発生元。</param>
    /// <param name="id">エフェクトID。</param>
    /// <param name="error">実行できない必須設定の不足。</param>
    /// <param name="warning">メッシュへのフォールバックが必要な表示不備。</param>
    /// <returns>true：波の判定を生成できます。false：必須設定が無効です。</returns>
    public static bool TryValidate(GroundShockwaveParameterAsset parameters, GroundShockwave prefab,
        GroundShockwaveVisualMode mode, EffectEmitter emitter, EffectId id, out string error, out string warning)
    {
        warning = string.Empty;
        var effective = ResolveParameters(parameters, prefab);
        if (effective == null)
        {
            error = "波パラメータAssetを指定してください（既存Prefabからの取得も可能）。";
            return false;
        }

        // 表示設定ではなく、攻撃・形状の必須条件だけを失敗として扱います。
        if (!effective.TryValidate(out error)) return false;

        if (mode == GroundShockwaveVisualMode.DIRECT_PREFAB)
        {
            if (prefab == null) warning = "直接制御するGroundShockwave Prefabが未設定です。";
            else if (!prefab.enabled || !prefab.gameObject.activeSelf)
                warning = "波Prefabが無効です。";
            else if (prefab.transform.localScale != Vector3.one)
                warning = $"波Prefab RootのLocal Scaleが(1, 1, 1)ではありません: {prefab.transform.localScale}";
            else if (!prefab.TryValidateDirectVisual(out string visualError)) warning = visualError;
        }
        else if (mode == GroundShockwaveVisualMode.EFFECT_FRAMEWORK)
        {
            if (emitter == null || id == EffectId.NONE) warning = $"EffectEmitterまたはEffectIdが未設定です: {id}";
        }
        else if (mode != GroundShockwaveVisualMode.GENERATED_MESH)
        {
            warning = $"未知の表示方式です: {mode}";
        }

        return true;
    }

    /// <summary>指定ワールド位置に独立波を生成して開始します。</summary>
    /// <param name="parameters">直接指定されたAsset。</param>
    /// <param name="prefab">直接制御または互換用Prefab。</param>
    /// <param name="mode">表示方式。</param>
    /// <param name="material">生成メッシュとフォールバック用の任意Material。</param>
    /// <param name="emitter">既存基盤の発生元。</param>
    /// <param name="id">エフェクトID。</param>
    /// <param name="position">波が発生するワールド座標。</param>
    /// <param name="wave">生成された独立波。</param>
    /// <param name="error">波の生成・開始に失敗した理由。</param>
    /// <returns>true：波の開始成功。false：攻撃・物理条件の不備。</returns>
    public static bool TrySpawn(GroundShockwaveParameterAsset parameters, GroundShockwave prefab,
        GroundShockwaveVisualMode mode, Material material, EffectEmitter emitter, EffectId id, Vector3 position,
        out GroundShockwave wave, out string error)
    {
        wave = null;
        if (!TryValidate(parameters, prefab, mode, emitter, id, out error, out string warning)) return false;
        var effective = ResolveParameters(parameters, prefab);

        // 直接制御に必要なPrefabが無効でも、パラメータから通常の波を組み立てます。
        if (!string.IsNullOrEmpty(warning))
        {
            Debug.LogWarning($"[GroundShockwave] {warning} 生成メッシュへ切り替えます。");
            mode = GroundShockwaveVisualMode.GENERATED_MESH;
        }

        if (mode == GroundShockwaveVisualMode.DIRECT_PREFAB)
        {
            wave = Object.Instantiate(prefab, position, Quaternion.identity);
            if (wave != null && wave.TryBegin(effective, mode, material, emitter, id)) return true;

            // Instantiate後にルートが無効になるケースも表示不備として扱います。
            if (wave != null) Object.Destroy(wave.gameObject);
            Debug.LogWarning("[GroundShockwave] 直接Prefabの開始に失敗しました。生成メッシュで再試行します。");
            mode = GroundShockwaveVisualMode.GENERATED_MESH;
        }

        // 生成メッシュ・既存EffectEmitterは攻撃Prefab不要。RootにRigidbodyが自動追加されます。
        var root = new GameObject("GroundShockwave");
        root.transform.SetPositionAndRotation(position, Quaternion.identity);
        wave = root.AddComponent<GroundShockwave>();
        if (wave.TryBegin(effective, mode, material, emitter, id)) return true;

        Object.Destroy(root);
        wave = null;
        error = "GroundShockwaveの物理初期化に失敗しました。";
        return false;
    }
}
