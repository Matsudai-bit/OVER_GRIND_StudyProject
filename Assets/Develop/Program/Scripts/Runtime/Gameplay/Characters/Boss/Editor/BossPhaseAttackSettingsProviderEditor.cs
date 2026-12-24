using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using static BossAttackSettingsEditorUtility;

/// <summary>フェーズの攻撃・Hitbox・ダメージ設定をまとめて編集・検証します。</summary>
[CustomEditor(typeof(BossPhaseAttackSettingsProvider), true)]
public sealed class BossPhaseAttackSettingsProviderEditor : Editor
{
    // 狭いInspectorでも表示できる切り替え欄
    private static readonly string[] TABS = { "概要", "ダメージ設定", "Hitbox対応", "攻撃設定", "参照設定", "マニュアル" };
    // 表示中の設定タブ。
    private int m_tab;
    // 一覧の絞り込み文字列。
    private string m_filter = "";
    // ダメージアセットの編集表示状態。
    private bool m_editDamageAsset;
    // 検証結果の表示状態。
    private bool m_showValidation = true;
    // ダメージAssetの既存Inspectorを再利用するためのキャッシュ
    private Editor m_damageEditor;

    /// <summary>埋め込みEditorを破棄して参照を解除します。</summary>
    private void OnDisable()
    {
        // 必要な参照と処理条件を確認します。
        if (m_damageEditor != null) DestroyImmediate(m_damageEditor);
        m_damageEditor = null;
    }

    /// <summary>Providerの設定と対応関係をタブごとに表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        DrawScript(serializedObject);

        // 必要な参照と処理条件を確認します。
        if (serializedObject.FindProperty(BINDINGS) == null || serializedObject.FindProperty(GROUPS) == null)
        {
            DrawDefaultInspector();
            return;
        }

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("フェーズ攻撃設定", target.GetType().Name);
        m_tab = GUILayout.SelectionGrid(m_tab, TABS, EditorGUIUtility.currentViewWidth < 330f ? 2 : 3);
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            EditorUi.Note("Play Mode中は設定値の編集を無効にしています。");

        var report = BossAttackSettingsEditorValidator.ValidateProvider(serializedObject, out var rows);
        if (m_tab != 5) report.Draw(false);

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            switch (m_tab)
            {
                case 0: DrawOverview(report, rows); break;
                case 1: DrawDamage(); break;
                case 2: DrawBindings(); break;
                case 3: DrawGroups(); break;
                case 4: DrawReferences(); break;
                case 5: DrawManual(); break;
            }
        }
        serializedObject.ApplyModifiedProperties();
    }

    /// <summary>攻撃と判定の対応表および検証結果を描画します。</summary>
    /// <param name="report">エラー・警告を記録する検証結果。</param>
    /// <param name="rows">攻撃とHitboxの対応を示す検証行の一覧。</param>
    private void DrawOverview(BossAttackSettingsEditorValidator.Report report,
        List<BossAttackSettingsEditorValidator.MappingRow> rows)
    {
        m_showValidation = EditorGUILayout.Foldout(m_showValidation, "検証詳細", true);
        if (m_showValidation) report.Draw();

        // 「攻撃 → 判定 → ダメージ」の設定項目を描画します。
        using (EditorUi.Card("攻撃 → 判定 → ダメージ", EditorUi.Tone.REFERENCE))
        {
            m_filter = EditorGUILayout.TextField("検索", m_filter);
            if (rows.Count == 0) EditorUi.Note("攻撃設定を追加すると対応関係が表示されます。");
            int displayed = 0;
            foreach (var row in rows)
            {
                if (!Matches(row.AttackName + " " + row.HitboxName, m_filter)) continue;
                ++displayed;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(row.AttackName, EditorStyles.wordWrappedLabel);
                    EditorUi.Header(row.HitboxName, EditorUi.Tone.BASIC);
                    EditorGUILayout.LabelField("登録判定数", row.ColliderCount.ToString());
                    EditorGUILayout.LabelField("ダメージ", row.DamageValue.HasValue ? row.DamageValue.Value.ToString() : "未設定");
                    EditorUi.Status(row.IsValid ? "対応あり" : "判定またはダメージ不足",
                        row.IsValid ? EditorUi.Tone.SUCCESS : EditorUi.Tone.WARNING);
                }
            }
            if (displayed == 0 && rows.Count > 0) EditorUi.Note("検索に一致する攻撃/Hitboxがありません。");
        }

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Note("検証は設定値のみを確認します。実際のアニメーションイベント・判定形状はPlay Modeで確認してください。");
    }

    /// <summary>フェーズ専用ダメージアセットの設定と埋め込みInspectorを描画します。</summary>
    private void DrawDamage()
    {
        // 処理対象の参照を取得します。
        var parameter = serializedObject.FindProperty(PARAMETER_ASSET);

        // 「ダメージパラメータ」の設定項目を描画します。
        using (EditorUi.Card("ダメージパラメータ", EditorUi.Tone.DETAIL))
        {
            System.Type assetType = target is S1BossPhaseAttackSettingsProvider ? typeof(S1BossAttackDamageParameterAsset) :
                target is S2BossPhaseAttackSettingsProvider ? typeof(S2BossAttackDamageParameterAsset) : typeof(AttackDamageParameterAssetBase);
            DrawField(parameter, "パラメータAsset", assetType);
            var asset = GetObject(parameter);
            if (asset == null)
            {
                EditorGUILayout.HelpBox("Projectから対応するダメージAssetを指定してください。", MessageType.Warning);
                return;
            }
            if (EditorUi.Button("ProjectでAssetを表示", EditorUi.Tone.REFERENCE)) EditorGUIUtility.PingObject(asset);
            m_editDamageAsset = EditorGUILayout.Foldout(m_editDamageAsset, "ここでダメージを編集", true);
            if (m_editDamageAsset)
            {
                // 参照するAssetそのものを変更することを明示します。
                EditorGUILayout.HelpBox("共有Assetを直接編集します。同じAssetを参照する全フェーズに反映されます。", MessageType.Info);
                CreateCachedEditor(asset, null, ref m_damageEditor);
                if (m_damageEditor != null) m_damageEditor.OnInspectorGUI();
            }
        }
    }

    /// <summary>Hitbox IDとAttackHitboxの対応を編集する一覧を描画します。</summary>
    private void DrawBindings()
    {
        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Note("1つのHitbox IDに複数のAttackHitboxを登録できます。同じ判定の重複登録はできません。");
        DrawList(serializedObject.FindProperty(BINDINGS), "＋ Hitbox対応を追加", EditorUi.Tone.REFERENCE,
            p => GetEnumName(p.FindPropertyRelative(HITBOX_ID)),
            p =>
            {
                DrawField(p.FindPropertyRelative(HITBOX_ID), "Hitbox ID");
                DrawValueList(p.FindPropertyRelative(HITBOXES), "判定", true);
            },
            p => { ResetEnum(p, HITBOX_ID); ResetList(p, HITBOXES); });
    }

    /// <summary>攻撃IDから有効にするHitbox ID群の編集欄を描画します。</summary>
    private void DrawGroups()
    {
        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Note("1つのAttackIdentifierから有効化するHitbox ID群を設定します。");
        DrawList(serializedObject.FindProperty(GROUPS), "＋ 攻撃グループを追加", EditorUi.Tone.BASIC,
            GetAttackName,
            p =>
            {
                DrawField(p.FindPropertyRelative(ATTACK_ID), "Attack ID", typeof(AttackIdentifier));
                DrawValueList(p.FindPropertyRelative(HITBOX_IDS), "使用Hitbox ID", false);
            },
            p => { ResetObject(p, ATTACK_ID); ResetList(p, HITBOX_IDS); });
    }

    /// <summary>ダメージ管理とHitbox Registryへの参照設定を描画します。</summary>
    private void DrawReferences()
    {
        // 処理対象の参照を取得します。
        var controller = serializedObject.FindProperty(CONTROLLER);
        var registry = serializedObject.FindProperty(REGISTRY);
        var component = (Component)target;

        // 「BossRootコンポーネント」の設定項目を描画します。
        using (EditorUi.Card("BossRootコンポーネント", EditorUi.Tone.REFERENCE))
        {
            System.Type controllerType = target is S1BossPhaseAttackSettingsProvider ? typeof(S1BossAttackDamageController) :
                target is S2BossPhaseAttackSettingsProvider ? typeof(S2BossAttackDamageController) : typeof(AttackDamageControllerBase);
            DrawField(controller, "DamageController", controllerType, true);
            DrawField(registry, "HitboxRegistry", typeof(AttackHitboxRegistry), true);
            EditorUi.Note("未設定時は親階層から検索します。既に指定した参照は自動取得で上書きしません。");
            if (EditorUi.Button("未設定参照を親から取得", EditorUi.Tone.REFERENCE))
            {
                if (GetObject(controller) == null && controller != null)
                    controller.objectReferenceValue = BossAttackSettingsEditorValidator.FindDamageController(component);
                if (GetObject(registry) == null && registry != null)
                    registry.objectReferenceValue = component.GetComponentInParent<AttackHitboxRegistry>(true);
            }
        }

        // 現在の設定と操作用コントロールを描画します。
        DrawPropertiesExcluding(serializedObject, "m_Script", PARAMETER_ASSET, BINDINGS, GROUPS, CONTROLLER, REGISTRY);
    }

    /// <summary>フェーズ攻撃設定の使い方と注意事項を描画します。</summary>
    private static void DrawManual()
    {
        // 現在の設定と操作用コントロールを描画します。
        EditorUi.ManualSection("セットアップ", EditorUi.Tone.BASIC,
            "ダメージ設定：対応するステージのAssetを指定する。",
            "Hitbox対応：各IDに実際のAttackHitboxを登録する。",
            "攻撃設定：AttackIdentifierに使用するHitbox IDを登録する。",
            "参照設定：BossRootのコンポーネントを指定する。",
            "概要：対応関係と設定エラーを確認する。");
        EditorUi.ManualSection("ダメージと安全性", EditorUi.Tone.DETAIL,
            "ダメージは攻撃ごと・Hitboxごとに設定される。0は有効な値。",
            "ボス2では本体攻撃に使うIDとダメージ設定のID集合を一致させる。",
            "独立した電撃波・子蜘蛛の判定は本体の一覧に登録しない。");
        EditorUi.ManualSection("警告・注意", EditorUi.Tone.WARNING,
            "共有Assetを変更すると他の参照先にも反映される。",
            "エラーがある場合は各タブで参照・重複・数値を修正する。",
            "ボス1は従来の実行仕様を維持するため、一部のダメージ対応不備を警告として扱う。");
    }
}
