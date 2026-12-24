using OverGrind.EditorUI;
using Tone = OverGrind.EditorUI.EditorUi.Tone;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 破壊可能部位のメッシュ参照方式と演出設定をInspectorで編集します。
/// </summary>
[CustomEditor(typeof(BossBreakablePartVisual))]
[CanEditMultipleObjects]
public sealed class BossBreakablePartVisualEditor : Editor
{
    // メッシュ参照の設定項目
    private const string MODE = "m_meshReferenceMode";
    private const string REGISTRY = "m_meshReferenceRegistry";
    private const string NORMAL_ID = "m_normalMeshId";
    private const string BROKEN_ID = "m_brokenMeshId";
    private const string NORMAL_RENDERER = "m_directNormalRenderer";
    private const string BROKEN_RENDERER = "m_directBrokenRenderer";

    // 破壊時表現のフラグ設定
    private const string ACTIONS = "m_brokenVisualActions";

    // 被弾演出・Materialの設定項目
    private const string FEEDBACK_MODE = "m_damageFeedbackMode";
    private const string MATERIAL_SLOT = "m_materialSlotIndex";
    private const string FEEDBACK_PARAMETER = "m_feedbackParameter";
    private const string FEEDBACK_MATERIAL = "m_damageFeedbackMaterial";
    private const string MATERIAL_DURATION = "m_materialFeedbackDuration";
    private const string EMISSIVE_PROPERTY = "m_emissivePropertyName";
    private const string BROKEN_EMISSIVE = "m_brokenEmissiveValue";

    // 操作ガイドの開閉状態
    private bool m_showHelp;

    /// <summary>
    /// 参照方式別の設定と、既存の破壊・被弾演出設定を描画します。
    /// </summary>
    public override void OnInspectorGUI()
    {
        // シリアライズ内容を同期し、UndoとPrefab Overrideに対応します。
        serializedObject.Update();

        EditorUi.Title("破壊可能部位の表示設定",
            "通常時・破壊後のRendererと演出を設定します。");

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        }

        // 選択した方式に必要な入力だけを表示します。
        using (EditorUi.Card("メッシュ参照", Tone.REFERENCE))
        {
            DrawMeshReferences();
        }

        // 被弾演出方式と破壊時Emissiveを別々に設定できるよう表示します。
        using (EditorUi.Card("被弾演出・Material", Tone.BASIC))
        {
            DrawDamageFeedback();
        }

        // その他の破壊演出パラメータを省略せず表示します。
        using (EditorUi.Card("破壊演出", Tone.DETAIL))
        {
            DrawPropertiesExcluding(serializedObject, "m_Script", MODE,
                REGISTRY, NORMAL_ID, BROKEN_ID, NORMAL_RENDERER, BROKEN_RENDERER, ACTIONS,
                FEEDBACK_MODE, MATERIAL_SLOT, FEEDBACK_PARAMETER, FEEDBACK_MATERIAL,
                MATERIAL_DURATION, EMISSIVE_PROPERTY, BROKEN_EMISSIVE);
        }

        DrawHelp();

        // Inspectorで変更した値を保存します。
        serializedObject.ApplyModifiedProperties();
    }

    /// <summary>
    /// メッシュ参照方式と破壊時表現に応じた項目を表示します。
    /// </summary>
    private void DrawMeshReferences()
    {
        // 方式とフラグを先に表示し、破壊後Rendererが必要か判断します。
        SerializedProperty mode = serializedObject.FindProperty(MODE);
        SerializedProperty actions = serializedObject.FindProperty(ACTIONS);

        EditorGUILayout.PropertyField(mode, new GUIContent("参照方式",
            "RegistryのIDを使うか、Rendererを直接指定するか選択します。"));
        EditorGUILayout.PropertyField(actions, new GUIContent("破壊時表示",
            "破壊時に適用する処理を選択します。"));

        // 複数選択時に方式が混在していれば、非選択方式への誤編集を防ぎます。
        if (mode.hasMultipleDifferentValues)
        {
            EditorUi.Note("参照方式が混在しています。同じ方式を選択すると参照項目を編集できます。");
            return;
        }

        // フラグが混在する場合も、必要な対象を設定できるよう破壊後項目を表示します。
        bool useBrokenMesh = actions.hasMultipleDifferentValues ||
            (actions.intValue & (int)BossBreakablePartBrokenVisualAction.ENABLE_BROKEN_MESH) != 0;
        bool checkBrokenMesh = !actions.hasMultipleDifferentValues && useBrokenMesh;

        EditorGUILayout.Space();

        switch ((BossBreakablePartVisual.MeshReferenceMode)mode.intValue)
        {
            case BossBreakablePartVisual.MeshReferenceMode.REGISTRY:
                DrawRegistryReferences(useBrokenMesh, checkBrokenMesh);
                break;

            case BossBreakablePartVisual.MeshReferenceMode.DIRECT:
                DrawDirectReferences(useBrokenMesh, checkBrokenMesh);
                break;

            default:
                EditorUi.Status("参照方式が不正です。有効な方式を選択してください。", Tone.ERROR);
                break;
        }

        if (!useBrokenMesh)
        {
            EditorUi.Note("破壊後メッシュを表示しない設定のため、破壊後Rendererの指定は不要です。");
        }
    }

    /// <summary>
    /// Registry参照方式の設定項目と未設定警告を表示します。
    /// </summary>
    /// <param name="useBrokenMesh">破壊後メッシュの設定欄を表示するか。</param>
    /// <param name="checkBrokenMesh">破壊後の参照を必須として検証するか。</param>
    private void DrawRegistryReferences(bool useBrokenMesh, bool checkBrokenMesh)
    {
        EditorUi.Property(serializedObject, REGISTRY, "Mesh Reference Registry（必須）",
            "RendererのIDを管理しているコンポーネント。");
        EditorUi.Property(serializedObject, NORMAL_ID, "通常メッシュID（必須）",
            "Registryに登録された通常時RendererのID。");

        if (useBrokenMesh)
        {
            EditorUi.Property(serializedObject, BROKEN_ID, "破壊後メッシュID",
                "破壊後の表示を有効にしている場合に必要なID。");
        }

        // 選択した方式の必須項目のみ検証します。
        WarnIfMissing(serializedObject.FindProperty(REGISTRY), "Mesh Reference Registry");
        WarnIfMissing(serializedObject.FindProperty(NORMAL_ID), "通常メッシュID");

        if (checkBrokenMesh)
        {
            WarnIfMissing(serializedObject.FindProperty(BROKEN_ID), "破壊後メッシュID");
        }
    }

    /// <summary>
    /// Renderer直接指定方式の設定項目と未設定警告を表示します。
    /// </summary>
    /// <param name="useBrokenMesh">破壊後メッシュの設定欄を表示するか。</param>
    /// <param name="checkBrokenMesh">破壊後の参照を必須として検証するか。</param>
    private void DrawDirectReferences(bool useBrokenMesh, bool checkBrokenMesh)
    {
        // MeshRenderer・SkinnedMeshRendererのどちらも指定できます。
        SerializedProperty normal = serializedObject.FindProperty(NORMAL_RENDERER);
        SerializedProperty broken = serializedObject.FindProperty(BROKEN_RENDERER);

        EditorGUILayout.PropertyField(normal, new GUIContent("通常Renderer（必須）",
            "通常時に表示するRendererをHierarchyから指定します。"));

        if (useBrokenMesh)
        {
            EditorGUILayout.PropertyField(broken, new GUIContent("破壊後Renderer",
                "破壊後に表示するRenderer。破壊後メッシュを使用する場合に必須です。"));
        }

        // 必須参照の欠落と、同一GameObjectへの誤指定を通知します。
        WarnIfMissing(normal, "通常Renderer");

        if (checkBrokenMesh)
        {
            WarnIfMissing(broken, "破壊後Renderer");

            if (!normal.hasMultipleDifferentValues && !broken.hasMultipleDifferentValues &&
                normal.objectReferenceValue is Renderer normalRenderer &&
                broken.objectReferenceValue is Renderer brokenRenderer &&
                normalRenderer.gameObject == brokenRenderer.gameObject)
            {
                EditorUi.Status("通常・破壊後Rendererは別々のGameObjectに指定してください。表示はGameObject単位で切り替わります。", Tone.WARNING);
            }
        }
    }

    /// <summary>
    /// 被弾演出方式に応じたMaterial設定を表示します。
    /// </summary>
    private void DrawDamageFeedback()
    {
        // 方式を選択し、両方式で共通の変更対象Slotを設定します。
        SerializedProperty mode = serializedObject.FindProperty(FEEDBACK_MODE);
        SerializedProperty actions = serializedObject.FindProperty(ACTIONS);

        EditorGUILayout.PropertyField(mode, new GUIContent("被弾演出方式",
            "Emissiveの増減、または指定Materialへの一時切り替えを選択します。"));

        EditorUi.Property(serializedObject, MATERIAL_SLOT, "対象Material Slot Index",
            "通常RendererのMaterials配列のインデックス（0始まり）。");

        bool useBrokenEmissive = actions.hasMultipleDifferentValues ||
            (actions.intValue & (int)BossBreakablePartBrokenVisualAction.APPLY_BROKEN_EMISSIVE) != 0;

        // 複数選択で被弾演出方式が混在している場合は、方式固有項目の誤編集を防ぎます。
        if (mode.hasMultipleDifferentValues)
        {
            EditorUi.Note("被弾演出方式が混在しています。同じ方式を選択すると専用項目が表示されます。");
        }
        else
        {
            switch ((BossBreakablePartVisual.DamageFeedbackMode)mode.intValue)
            {
                case BossBreakablePartVisual.DamageFeedbackMode.EMISSIVE:
                    DrawEmissiveFeedback();
                    break;

                case BossBreakablePartVisual.DamageFeedbackMode.MATERIAL_SWAP:
                    DrawMaterialFeedback();
                    break;

                default:
                    EditorUi.Status("被弾演出方式が不正です。有効な方式を指定してください。", Tone.ERROR);
                    break;
            }
        }

        // 破壊時Emissiveは被弾演出方式から独立した既存機能として表示します。
        if (useBrokenEmissive)
        {
            EditorUi.Header("破壊時Emissive", Tone.DETAIL);

            if (mode.hasMultipleDifferentValues ||
                (BossBreakablePartVisual.DamageFeedbackMode)mode.intValue !=
                    BossBreakablePartVisual.DamageFeedbackMode.EMISSIVE)
            {
                EditorUi.Property(serializedObject, EMISSIVE_PROPERTY, "Shader Property名",
                    "通常Materialの破壊時Emissiveを操作するShader Property名。");
            }

            EditorUi.Property(serializedObject, BROKEN_EMISSIVE, "破壊後Emissive値",
                "破壊時表示のAPPLY_BROKEN_EMISSIVEが有効な場合に使用します。");
        }
    }

    /// <summary>
    /// Emissive変更方式の設定を描画します。
    /// </summary>
    private void DrawEmissiveFeedback()
    {
        EditorUi.Header("Emissive変更", Tone.DETAIL);
        EditorUi.Property(serializedObject, EMISSIVE_PROPERTY, "Shader Property名",
            "Emissive強度を変更するShader Property名。");

        EditorUi.Property(serializedObject, FEEDBACK_PARAMETER, "被弾演出パラメータ",
            "Emissiveの加算値・上昇時間・下降時間・カーブを保持するAsset。");

        WarnIfMissing(serializedObject.FindProperty(FEEDBACK_PARAMETER), "被弾演出パラメータ");
    }

    /// <summary>
    /// Material切り替え方式の設定と表示時間の警告を描画します。
    /// </summary>
    private void DrawMaterialFeedback()
    {
        // 切り替えるMaterialと切り替え時間を指定します。
        EditorUi.Header("Material切り替え", Tone.REFERENCE);
        EditorUi.Property(serializedObject, FEEDBACK_MATERIAL, "被弾時Material（必須）",
            "被弾時だけ対象Material Slotへ設定するMaterial Asset。");

        EditorUi.Property(serializedObject, MATERIAL_DURATION, "表示時間（秒）",
            "ゲーム内秒。0の場合は切り替えを行わず即座に完了します。");

        WarnIfMissing(serializedObject.FindProperty(FEEDBACK_MATERIAL), "被弾時Material");

        // 既存設定の異常値を警告します。値の自動上書きは行いません。
        SerializedProperty duration = serializedObject.FindProperty(MATERIAL_DURATION);
        if (!duration.hasMultipleDifferentValues &&
            (float.IsNaN(duration.floatValue) || float.IsInfinity(duration.floatValue) ||
             duration.floatValue < 0.0f))
        {
            EditorUi.Status("表示時間は0以上の有限値を設定してください。", Tone.WARNING);
        }

        EditorUi.Note("終了・再被弾・停止時には、この演出が差し替えたSlotだけを元のMaterialに戻します。");
    }

    /// <summary>
    /// 参照またはIDが未設定の場合に設定方法を表示します。
    /// </summary>
    /// <param name="property">検証対象のシリアライズプロパティ。</param>
    /// <param name="label">Inspector上での設定項目名。</param>
    private static void WarnIfMissing(SerializedProperty property, string label)
    {
        // 複数選択中の異なる値を未設定と誤判定しないようにします。
        if (property.hasMultipleDifferentValues)
        {
            return;
        }

        bool missing = property.propertyType == SerializedPropertyType.String
            ? string.IsNullOrEmpty(property.stringValue)
            : property.objectReferenceValue == null;

        if (missing)
        {
            EditorUi.Status(label + "が未設定です。", Tone.WARNING);
        }
    }

    /// <summary>
    /// 参照方式の使い分けと設定上の注意を表示します。
    /// </summary>
    private void DrawHelp()
    {
        m_showHelp = EditorGUILayout.Foldout(m_showHelp, "設定方法 / マニュアル", true);

        if (!m_showHelp)
        {
            return;
        }

        EditorUi.ManualSection("Registry参照", Tone.REFERENCE,
            "Mesh Reference Registryを指定し、登録済みの通常メッシュIDを入力します。",
            "破壊後メッシュを使用する場合は破壊後メッシュIDも入力します。");

        EditorUi.ManualSection("直接指定", Tone.BASIC,
            "Hierarchyから通常時のMeshRendererまたはSkinnedMeshRendererを指定します。",
            "破壊時表示にENABLE_BROKEN_MESHを選んだ場合は破壊後Rendererも指定します。");

        EditorUi.ManualSection("Emissive変更", Tone.DETAIL,
            "被弾演出方式をEmissive変更にし、対象Slot・Shader Property名・被弾演出パラメータを指定します。",
            "パラメータAssetの上昇・下降時間とイージングを使用します。");

        EditorUi.ManualSection("Material切り替え", Tone.REFERENCE,
            "被弾演出方式をMaterial切り替えにし、対象Slot・被弾時Material・表示時間を指定します。",
            "被弾中だけ設定したMaterialを表示し、終了後に元の参照へ戻します。再被弾時は時間を最初から計測します。",
            "破壊時Emissiveは被弾演出方式に関係なく、破壊時表示の設定で利用できます。");

        EditorUi.ManualSection("注意事項", Tone.WARNING,
            "方式を切り替えても、非選択方式の設定値は消去されません。",
            "表示はRendererが属するGameObjectの有効状態で切り替わります。制御コンポーネントとは別の子GameObjectを指定してください。");
    }
}
