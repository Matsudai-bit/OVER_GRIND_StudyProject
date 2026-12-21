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

        // 既存の他のシリアライズ項目を省略せず表示します。
        using (EditorUi.Card("破壊演出・Material・被弾演出", Tone.DETAIL))
        {
            DrawPropertiesExcluding(serializedObject, "m_Script", MODE,
                REGISTRY, NORMAL_ID, BROKEN_ID, NORMAL_RENDERER, BROKEN_RENDERER, ACTIONS);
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

        EditorUi.ManualSection("注意事項", Tone.WARNING,
            "方式を切り替えても、非選択方式の設定値は消去されません。",
            "表示はRendererが属するGameObjectの有効状態で切り替わります。制御コンポーネントとは別の子GameObjectを指定してください。");
    }
}
