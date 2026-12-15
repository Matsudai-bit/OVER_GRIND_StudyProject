#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 既存PrefabのGUIDを維持したまま、共通部分をBase Prefabへ切り出してVariant化するツールです。
/// </summary>
public sealed class PrefabVariantMigrationEditor : EditorWindow
{
    private const float MIN_WINDOW_WIDTH = 760.0f;
    private const float MIN_WINDOW_HEIGHT = 580.0f;
    private const float TREE_INDENT = 18.0f;
    private const float SECTION_SPACING = 8.0f;
    private const string AUTO_SAVE_LOG_EDITOR_PREF_KEY =
        "PrefabVariantMigration.AutoSaveDebugLog";

    private static readonly string[] TAB_LABELS =
    {
        "1. 対象設定",
        "2. 共通化設定",
        "3. 事前検証",
        "4. 変換・結果",
        "5. ログ"
    };

    /// <summary>
    /// 階層選択UIの1ノードです。
    /// </summary>
    private sealed class HierarchyNode
    {
        public Transform SourceTransform;
        public HierarchyNode Parent;
        public readonly List<HierarchyNode> Children =
            new List<HierarchyNode>();

        public string IndexPath = string.Empty;
        public string DisplayPath = string.Empty;
        public bool IncludedInBase = true;
        public bool Expanded = true;
        public bool IsRoot;
        public bool IsNestedRoot;
        public bool IsLockedByNestedPrefab;
        public int Depth;
    }

    // 現在のタブ
    private int m_selectedTab;

    // 移行元Prefab
    private GameObject m_sourcePrefab;

    // Base Prefab保存先
    private string m_basePrefabPath = string.Empty;

    // Base PrefabのRoot名
    private string m_baseRootName = string.Empty;

    // 階層選択Root
    private HierarchyNode m_hierarchyRoot;

    // 階層スクロール
    private Vector2 m_hierarchyScroll;

    // 検証結果スクロール
    private Vector2 m_validationScroll;

    // 変換結果スクロール
    private Vector2 m_resultScroll;

    // 最新の解析結果
    private PrefabVariantMigrationUtilityEditor.AnalysisResult m_analysisResult;

    // 最新の変換結果
    private PrefabVariantMigrationUtilityEditor.ConversionResult m_conversionResult;

    // 警告を理解して実行するか
    private bool m_acknowledgeWarnings;

    // 変更操作時にデバッグログを自動保存するか
    private bool m_autoSaveDebugLog = true;

    // 最新のデバッグログPath
    private string m_lastLogFilePath = string.Empty;

    // UIスタイル
    private GUIStyle m_titleStyle;
    private GUIStyle m_sectionTitleStyle;
    private GUIStyle m_pathStyle;
    private GUIStyle m_miniBoldStyle;

    /// <summary>
    /// Prefab Variant移行ツールを開きます。
    /// </summary>
    [MenuItem("Tools/Prefab Variant Migration")]
    public static void OpenWindow()
    {
        PrefabVariantMigrationEditor window =
            GetWindow<PrefabVariantMigrationEditor>();

        window.titleContent =
            new GUIContent("Prefab Variant Migration");

        window.minSize =
            new Vector2(
                MIN_WINDOW_WIDTH,
                MIN_WINDOW_HEIGHT);

        window.Show();
    }

    private void OnEnable()
    {
        minSize =
            new Vector2(
                MIN_WINDOW_WIDTH,
                MIN_WINDOW_HEIGHT);

        m_autoSaveDebugLog =
            EditorPrefs.GetBool(
                AUTO_SAVE_LOG_EDITOR_PREF_KEY,
                true);

        m_lastLogFilePath =
            PrefabVariantMigrationLogEditor.LastLogFilePath;
    }

    private void OnDisable()
    {
        EditorPrefs.SetBool(
            AUTO_SAVE_LOG_EDITOR_PREF_KEY,
            m_autoSaveDebugLog);
    }

    private void OnGUI()
    {
        InitializeStyles();

        DrawToolHeader();
        DrawTabs();

        EditorGUILayout.Space(SECTION_SPACING);

        switch (m_selectedTab)
        {
            case 0:
                DrawTargetTab();
                break;

            case 1:
                DrawCommonizationTab();
                break;

            case 2:
                DrawValidationTab();
                break;

            case 3:
                DrawConversionTab();
                break;

            case 4:
                DrawLogTab();
                break;
        }
    }

    /// <summary>
    /// UIスタイルを初期化します。
    /// </summary>
    private void InitializeStyles()
    {
        if (m_titleStyle != null)
        {
            return;
        }

        m_titleStyle =
            new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 18,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };

        m_sectionTitleStyle =
            new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft
            };

        m_pathStyle =
            new GUIStyle(EditorStyles.textField)
            {
                wordWrap = true
            };

        m_miniBoldStyle =
            new GUIStyle(EditorStyles.miniBoldLabel)
            {
                wordWrap = true
            };
    }

    /// <summary>
    /// ツール上部の説明を描画します。
    /// </summary>
    private void DrawToolHeader()
    {
        Rect headerRect =
            EditorGUILayout.GetControlRect(false, 50.0f);

        Color headerColor =
            EditorGUIUtility.isProSkin
                ? new Color(0.14f, 0.24f, 0.33f, 1.0f)
                : new Color(0.74f, 0.86f, 0.96f, 1.0f);

        EditorGUI.DrawRect(
            headerRect,
            headerColor);

        Rect textRect =
            new Rect(
                headerRect.x + 12.0f,
                headerRect.y + 6.0f,
                headerRect.width - 24.0f,
                headerRect.height - 12.0f);

        GUI.Label(
            textRect,
            "Prefab Variant Migration\n既存PrefabのGUIDを維持したままBase Prefab + Variant構成へ移行します",
            m_titleStyle);

        EditorGUILayout.Space(6.0f);

        EditorGUILayout.HelpBox(
            "このツールはPrefab Assetを書き換えます。自動バックアップを作成しますが、実行前にGit等でCommitしておくことを推奨します。",
            MessageType.Warning);
    }

    /// <summary>
    /// タブを描画します。
    /// </summary>
    private void DrawTabs()
    {
        m_selectedTab =
            GUILayout.Toolbar(
                m_selectedTab,
                TAB_LABELS,
                GUILayout.Height(28.0f));
    }

    /// <summary>
    /// 対象設定タブを描画します。
    /// </summary>
    private void DrawTargetTab()
    {
        DrawSectionHeader("移行元Prefab");

        EditorGUILayout.HelpBox(
            "現在Stage固有として存在するRegular Prefabを指定します。このPrefabのAsset Pathと.metaは維持したままVariantへ変換します。",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();

        GameObject sourcePrefab =
            EditorGUILayout.ObjectField(
                "既存Prefab",
                m_sourcePrefab,
                typeof(GameObject),
                false) as GameObject;

        if (EditorGUI.EndChangeCheck())
        {
            SetSourcePrefab(sourcePrefab);
        }

        DrawSourcePrefabInformation();

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("Base Prefab");

        EditorGUILayout.HelpBox(
            "Base Prefabは新規Assetとして作成します。既存Assetへの上書きは安全のため禁止しています。",
            MessageType.Info);

        DrawBasePathField();

        EditorGUI.BeginChangeCheck();

        string baseRootName =
            EditorGUILayout.TextField(
                "Base Root名",
                m_baseRootName);

        if (EditorGUI.EndChangeCheck())
        {
            m_baseRootName = baseRootName;
            InvalidateAnalysis();
        }

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("変換イメージ");

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(
                "変換前",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                "Stage1.prefab  [Regular / GUID: 維持対象]");

            EditorGUILayout.Space(4.0f);
            EditorGUILayout.LabelField("↓");
            EditorGUILayout.Space(4.0f);

            EditorGUILayout.LabelField(
                "変換後",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                "StageBase.prefab  [新規 Base Prefab]");

            EditorGUILayout.LabelField(
                "Stage1.prefab     [Variant / 元GUID維持]");
        }

        DrawNextButton(
            "共通化設定へ",
            1,
            m_sourcePrefab != null);
    }

    /// <summary>
    /// 共通化設定タブを描画します。
    /// </summary>
    private void DrawCommonizationTab()
    {
        DrawSectionHeader("Baseへ含めるGameObject");

        EditorGUILayout.HelpBox(
            "チェックON = Base Prefabへ含めます。OFF = 元Prefab側のAdded GameObject Overrideとして残します。\n"
            + "初版ではGameObject単位で共通化します。チェックONのGameObjectに付いているComponentはすべてBase側へ入ります。",
            MessageType.Info);

        if (m_sourcePrefab == null || m_hierarchyRoot == null)
        {
            EditorGUILayout.HelpBox(
                "先に「1. 対象設定」で移行元Prefabを指定してください。",
                MessageType.Warning);

            DrawPreviousButton("対象設定へ", 0);
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("すべてBase", GUILayout.Height(26.0f)))
            {
                SetAllNodesIncluded(m_hierarchyRoot, true);
                InvalidateAnalysis();
            }

            if (GUILayout.Button("RootのみBase", GUILayout.Height(26.0f)))
            {
                SetAllNodesIncluded(m_hierarchyRoot, false);
                m_hierarchyRoot.IncludedInBase = true;
                InvalidateAnalysis();
            }

            if (GUILayout.Button("すべて展開", GUILayout.Height(26.0f)))
            {
                SetAllNodesExpanded(m_hierarchyRoot, true);
            }

            if (GUILayout.Button("すべて閉じる", GUILayout.Height(26.0f)))
            {
                SetAllNodesExpanded(m_hierarchyRoot, false);
                m_hierarchyRoot.Expanded = true;
            }
        }

        EditorGUILayout.Space(4.0f);
        DrawSelectionSummary();

        m_hierarchyScroll =
            EditorGUILayout.BeginScrollView(
                m_hierarchyScroll,
                GUILayout.ExpandHeight(true));

        DrawHierarchyNode(m_hierarchyRoot);

        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(6.0f);

        EditorGUILayout.HelpBox(
            "Nested Prefabは1つの単位として扱います。Nested Prefab内部だけを部分的にBase/Variantへ分割することはできません。",
            MessageType.None);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("← 対象設定", GUILayout.Height(28.0f)))
            {
                m_selectedTab = 0;
            }

            if (GUILayout.Button("事前検証を実行 →", GUILayout.Height(28.0f)))
            {
                RunAnalysis();
                m_selectedTab = 2;
            }
        }
    }

    /// <summary>
    /// 事前検証タブを描画します。
    /// </summary>
    private void DrawValidationTab()
    {
        DrawSectionHeader("安全性チェック");

        EditorGUILayout.HelpBox(
            "変換前にPrefab構造、同名GameObject、Missing Script、Nested Prefab、Base→Variant参照などを確認します。",
            MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("解析を更新", GUILayout.Height(30.0f)))
            {
                RunAnalysis();
            }

            if (GUILayout.Button("共通化設定へ戻る", GUILayout.Height(30.0f)))
            {
                m_selectedTab = 1;
            }
        }

        EditorGUILayout.Space(SECTION_SPACING);

        if (m_analysisResult == null)
        {
            EditorGUILayout.HelpBox(
                "まだ解析していません。「解析を更新」を押してください。",
                MessageType.Warning);

            return;
        }

        DrawAnalysisSummary(m_analysisResult);

        if (m_analysisResult.DuplicateSiblingNameGroupCount > 0)
        {
            EditorGUILayout.Space(SECTION_SPACING);
            DrawDuplicateNameFixSection();
        }

        if (m_analysisResult.InvalidBaseToVariantReferenceCount > 0)
        {
            EditorGUILayout.Space(SECTION_SPACING);
            DrawReferenceFixSection();
        }

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("検証メッセージ");

        m_validationScroll =
            EditorGUILayout.BeginScrollView(
                m_validationScroll,
                GUILayout.ExpandHeight(true));

        for (int i = 0; i < m_analysisResult.Issues.Count; i++)
        {
            DrawValidationIssue(m_analysisResult.Issues[i]);
        }

        EditorGUILayout.EndScrollView();

        bool canProceed =
            !m_analysisResult.HasErrors;

        DrawNextButton(
            "変換・結果へ",
            3,
            canProceed);
    }

    /// <summary>
    /// BaseからVariant専用Objectへの参照解除UIを描画します。
    /// </summary>
    private void DrawReferenceFixSection()
    {
        DrawSectionHeader(
            "参照エラーの解除");

        EditorGUILayout.HelpBox(
            "Baseへ含めるComponentが、Variant専用Objectを参照しています。\n"
            + "この参照はBase Prefabへ移行できないため、対象フィールドの参照をNone(null)へ変更できます。",
            MessageType.Error);

        EditorGUILayout.HelpBox(
            "参照を解除すると、そのフィールドを使用する処理やUnityEventが動作しなくなる可能性があります。\n"
            + "実行前に確認ウィンドウを表示し、自動バックアップを作成します。",
            MessageType.Warning);

        using (new EditorGUI.DisabledScope(
            m_sourcePrefab == null))
        {
            if (GUILayout.Button(
                $"参照エラーを解除 "
                + $"({m_analysisResult.InvalidBaseToVariantReferenceCount} 件)",
                GUILayout.Height(32.0f)))
            {
                ExecuteReferenceFix();
            }
        }
    }

    /// <summary>
    /// BaseからVariant専用Objectへの参照を確認後に解除します。
    /// </summary>
    private void ExecuteReferenceFix()
    {
        if (m_sourcePrefab == null
            || m_analysisResult == null
            || m_analysisResult.InvalidBaseToVariantReferenceCount <= 0)
        {
            return;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(
                m_sourcePrefab);

        bool confirmed =
            EditorUtility.DisplayDialog(
                "参照エラーを解除します",
                "Base側からVariant専用Objectへの参照をNone(null)へ変更します。\n\n"
                + $"対象Prefab:\n{sourcePath}\n\n"
                + $"解除する参照: "
                + $"{m_analysisResult.InvalidBaseToVariantReferenceCount} 件\n\n"
                + "この操作により、参照先を必要とする処理やUnityEventが動作しなくなる可能性があります。\n"
                + "実行前に元Prefabと.metaを自動バックアップします。\n\n"
                + "参照を解除してもよろしいですか？",
                "参照を解除",
                "キャンセル");

        if (!confirmed)
        {
            return;
        }

        // 参照解除ではHierarchy構造を変更しないため、
        // Index Pathで現在のBase選択状態を保持する
        HashSet<string> includedIndexPaths =
            CreateIncludedIndexPaths();

        BeginOperationLog(
            "ReferenceFix");

        PrefabVariantMigrationUtilityEditor.ReferenceFixResult fixResult =
            PrefabVariantMigrationUtilityEditor.ClearBaseToVariantReferences(
                m_sourcePrefab,
                includedIndexPaths);

        fixResult.LogFilePath =
            EndOperationLog(
                fixResult.IsSuccess,
                fixResult.Message);

        if (!fixResult.IsSuccess)
        {
            EditorUtility.DisplayDialog(
                "参照の解除に失敗しました",
                fixResult.Message
                + (string.IsNullOrEmpty(fixResult.LogFilePath)
                    ? string.Empty
                    : $"\n\nログ:\n{fixResult.LogFilePath}"),
                "OK");

            RunAnalysis();
            return;
        }

        m_sourcePrefab =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                sourcePath);

        BuildHierarchyTree();

        ApplyIncludedIndexPaths(
            m_hierarchyRoot,
            includedIndexPaths);

        RunAnalysis();

        EditorUtility.DisplayDialog(
            "参照の解除が完了しました",
            fixResult.Message
            + $"\n\nGUID: {fixResult.AfterGuid}"
            + $"\nバックアップ:\n{fixResult.BackupDirectory}"
            + (string.IsNullOrEmpty(fixResult.LogFilePath)
                ? string.Empty
                : $"\nログ:\n{fixResult.LogFilePath}"),
            "OK");
    }

    /// <summary>
    /// 重複GameObject名の自動修正UIを描画します。
    /// </summary>
    private void DrawDuplicateNameFixSection()
    {
        DrawSectionHeader(
            "重複GameObject名の自動修正");

        EditorGUILayout.HelpBox(
            "同一親配下で完全に同じ名前のGameObjectへ連番を付けて一意化します。\n"
            + "例: HitBox / HitBox / HitBox → HitBox1 / HitBox2 / HitBox3\n\n"
            + "既に使用されている名前とは衝突しない番号を自動的に選びます。",
            MessageType.Warning);

        EditorGUILayout.HelpBox(
            "GameObject名を文字列で検索する処理や、Hierarchy Pathを使用するAnimation等がある場合は"
            + "リネームの影響を受ける可能性があります。修正前に自動バックアップを作成します。",
            MessageType.Info);

        using (new EditorGUI.DisabledScope(
            m_sourcePrefab == null))
        {
            if (GUILayout.Button(
                $"重複名を自動修正 "
                + $"({m_analysisResult.DuplicateSiblingGameObjectCount} Object)",
                GUILayout.Height(32.0f)))
            {
                ExecuteDuplicateNameFix();
            }
        }
    }

    /// <summary>
    /// 重複GameObject名を自動修正します。
    /// </summary>
    private void ExecuteDuplicateNameFix()
    {
        if (m_sourcePrefab == null
            || m_analysisResult == null
            || m_analysisResult.DuplicateSiblingNameGroupCount <= 0)
        {
            return;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(
                m_sourcePrefab);

        bool confirmed =
            EditorUtility.DisplayDialog(
                "重複GameObject名を修正します",
                "同一親配下の重複GameObject名へ連番を付けます。\n\n"
                + $"対象Prefab:\n{sourcePath}\n\n"
                + $"重複グループ: "
                + $"{m_analysisResult.DuplicateSiblingNameGroupCount}\n"
                + $"変更対象Object: "
                + $"{m_analysisResult.DuplicateSiblingGameObjectCount}\n\n"
                + "名前文字列検索やAnimationのHierarchy Pathへ影響する可能性があります。\n"
                + "実行前に自動バックアップを作成します。",
                "自動修正を実行",
                "キャンセル");

        if (!confirmed)
        {
            return;
        }

        // GameObject名の変更ではSibling Indexが変わらないため、
        // Index Pathで現在のBase選択状態を保持する
        HashSet<string> includedIndexPaths =
            CreateIncludedIndexPaths();

        BeginOperationLog(
            "DuplicateNameFix");

        PrefabVariantMigrationUtilityEditor.DuplicateNameFixResult fixResult =
            PrefabVariantMigrationUtilityEditor.FixDuplicateSiblingNames(
                m_sourcePrefab);

        fixResult.LogFilePath =
            EndOperationLog(
                fixResult.IsSuccess,
                fixResult.Message);

        if (!fixResult.IsSuccess)
        {
            EditorUtility.DisplayDialog(
                "重複名の修正に失敗しました",
                fixResult.Message
                + (string.IsNullOrEmpty(fixResult.LogFilePath)
                    ? string.Empty
                    : $"\n\nログ:\n{fixResult.LogFilePath}"),
                "OK");

            RunAnalysis();
            return;
        }

        m_sourcePrefab =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                sourcePath);

        BuildHierarchyTree();

        ApplyIncludedIndexPaths(
            m_hierarchyRoot,
            includedIndexPaths);

        RunAnalysis();

        EditorUtility.DisplayDialog(
            "重複名の修正が完了しました",
            fixResult.Message
            + $"\n\nGUID: {fixResult.AfterGuid}"
            + $"\nバックアップ:\n{fixResult.BackupDirectory}"
            + (string.IsNullOrEmpty(fixResult.LogFilePath)
                ? string.Empty
                : $"\nログ:\n{fixResult.LogFilePath}"),
            "OK");
    }

    /// <summary>
    /// 変換・結果タブを描画します。
    /// </summary>
    private void DrawConversionTab()
    {
        if (m_conversionResult != null
            && m_conversionResult.IsSuccess)
        {
            DrawSectionHeader("変換結果");
            DrawConversionResult(m_conversionResult);

            EditorGUILayout.Space(SECTION_SPACING);

            if (GUILayout.Button("別のPrefabを変換する", GUILayout.Height(30.0f)))
            {
                SetSourcePrefab(null);
                m_selectedTab = 0;
            }

            return;
        }

        DrawSectionHeader("変換プレビュー");

        if (m_analysisResult == null)
        {
            EditorGUILayout.HelpBox(
                "事前検証がありません。変換前に解析を実行してください。",
                MessageType.Warning);

            if (GUILayout.Button("事前検証を実行", GUILayout.Height(30.0f)))
            {
                RunAnalysis();
            }

            return;
        }

        DrawMigrationPlan();

        if (m_analysisResult.HasErrors)
        {
            EditorGUILayout.HelpBox(
                "エラーがあるため変換できません。「3. 事前検証」で内容を修正してください。",
                MessageType.Error);

            return;
        }

        if (m_analysisResult.HasWarnings)
        {
            EditorGUILayout.Space(6.0f);

            m_acknowledgeWarnings =
                EditorGUILayout.ToggleLeft(
                    "警告内容を確認し、リスクを理解した上で実行します",
                    m_acknowledgeWarnings);
        }

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("実行");

        EditorGUILayout.HelpBox(
            "実行すると、プロジェクトRootの PrefabMigrationBackups フォルダへ元Prefabと.metaを退避してから変換します。",
            MessageType.Warning);

        bool warningAccepted =
            !m_analysisResult.HasWarnings
            || m_acknowledgeWarnings;

        using (new EditorGUI.DisabledScope(!warningAccepted))
        {
            if (GUILayout.Button(
                "GUIDを維持してVariantへ変換",
                GUILayout.Height(38.0f)))
            {
                ExecuteConversion();
            }
        }

        if (m_analysisResult.HasWarnings && !m_acknowledgeWarnings)
        {
            EditorGUILayout.LabelField(
                "警告がある場合は確認チェックをONにすると実行できます。",
                EditorStyles.miniLabel);
        }

        EditorGUILayout.Space(SECTION_SPACING);

        if (m_conversionResult != null)
        {
            DrawSectionHeader("変換結果");
            DrawConversionResult(m_conversionResult);
        }
    }

    /// <summary>
    /// デバッグログタブを描画します。
    /// </summary>
    private void DrawLogTab()
    {
        DrawSectionHeader("デバッグログ");

        EditorGUILayout.HelpBox(
            "Prefab移行時の解析・バックアップ・Nested Prefab移動・参照再マッピング・GUID検証・例外情報を"
            + "テキストログとして保存します。ログはProject RootのPrefabMigrationLogsフォルダへ出力します。",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();

        m_autoSaveDebugLog =
            EditorGUILayout.ToggleLeft(
                "変換・修正操作時にログを自動保存する",
                m_autoSaveDebugLog);

        if (EditorGUI.EndChangeCheck())
        {
            EditorPrefs.SetBool(
                AUTO_SAVE_LOG_EDITOR_PREF_KEY,
                m_autoSaveDebugLog);
        }

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("保存先");

        EditorGUILayout.SelectableLabel(
            PrefabVariantMigrationLogEditor.LogDirectoryPath,
            m_pathStyle,
            GUILayout.Height(34.0f));

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(
                "ログフォルダを開く",
                GUILayout.Height(28.0f)))
            {
                PrefabVariantMigrationLogEditor.RevealLogDirectory();
            }

            using (new EditorGUI.DisabledScope(
                string.IsNullOrWhiteSpace(m_lastLogFilePath)))
            {
                if (GUILayout.Button(
                    "最新ログを表示",
                    GUILayout.Height(28.0f)))
                {
                    PrefabVariantMigrationLogEditor.RevealLastLogFile();
                }
            }
        }

        EditorGUILayout.Space(SECTION_SPACING);
        DrawSectionHeader("現在の解析ログ");

        EditorGUILayout.HelpBox(
            "現在のPrefab・Base選択・事前検証結果だけをログへ書き出します。Prefabは変更しません。",
            MessageType.None);

        using (new EditorGUI.DisabledScope(
            m_sourcePrefab == null
            || m_hierarchyRoot == null))
        {
            if (GUILayout.Button(
                "現在の解析内容をテキスト出力",
                GUILayout.Height(32.0f)))
            {
                ExportCurrentAnalysisLog();
            }
        }

        if (!string.IsNullOrWhiteSpace(m_lastLogFilePath))
        {
            EditorGUILayout.Space(SECTION_SPACING);
            DrawSectionHeader("最新ログ");

            EditorGUILayout.SelectableLabel(
                m_lastLogFilePath,
                m_pathStyle,
                GUILayout.Height(42.0f));
        }
    }

    /// <summary>
    /// 現在の解析内容をデバッグログとして保存します。
    /// </summary>
    private void ExportCurrentAnalysisLog()
    {
        if (m_sourcePrefab == null
            || m_hierarchyRoot == null)
        {
            return;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(
                m_sourcePrefab);

        PrefabVariantMigrationLogEditor.BeginSession(
            "Analysis",
            sourcePath);

        try
        {
            WriteCurrentSettingsToLog();

            RunAnalysis(false);

            bool isSuccess =
                m_analysisResult != null
                && !m_analysisResult.HasErrors;

            string summary =
                m_analysisResult == null
                    ? "解析結果を取得できませんでした。"
                    : $"Issues={m_analysisResult.Issues.Count}, "
                    + $"Errors={m_analysisResult.HasErrors}, "
                    + $"Warnings={m_analysisResult.HasWarnings}";

            m_lastLogFilePath =
                PrefabVariantMigrationLogEditor.EndSession(
                    isSuccess,
                    summary);

            EditorUtility.DisplayDialog(
                "解析ログを保存しました",
                $"ログを保存しました。\n\n{m_lastLogFilePath}",
                "OK");
        }
        catch (Exception exception)
        {
            PrefabVariantMigrationLogEditor.WriteException(
                exception);

            m_lastLogFilePath =
                PrefabVariantMigrationLogEditor.EndSession(
                    false,
                    exception.Message);

            Debug.LogException(
                exception);

            EditorUtility.DisplayDialog(
                "解析ログの保存に失敗しました",
                exception.Message,
                "OK");
        }
    }

    /// <summary>
    /// 変更操作用のログセッションを開始します。
    /// </summary>
    /// <param name="operationName">処理名。</param>
    private void BeginOperationLog(
        string operationName)
    {
        if (!m_autoSaveDebugLog)
        {
            return;
        }

        string sourcePath =
            m_sourcePrefab != null
                ? AssetDatabase.GetAssetPath(
                    m_sourcePrefab)
                : string.Empty;

        PrefabVariantMigrationLogEditor.BeginSession(
            operationName,
            sourcePath);

        WriteCurrentSettingsToLog();
    }

    /// <summary>
    /// 変更操作用のログセッションを保存します。
    /// </summary>
    /// <param name="isSuccess">処理成功状態。</param>
    /// <param name="summary">処理概要。</param>
    /// <returns>保存したログPath。</returns>
    private string EndOperationLog(
        bool isSuccess,
        string summary)
    {
        if (!PrefabVariantMigrationLogEditor.IsActive)
        {
            return string.Empty;
        }

        m_lastLogFilePath =
            PrefabVariantMigrationLogEditor.EndSession(
                isSuccess,
                summary);

        return m_lastLogFilePath;
    }

    /// <summary>
    /// 現在のツール設定をログへ記録します。
    /// </summary>
    private void WriteCurrentSettingsToLog()
    {
        string sourcePath =
            m_sourcePrefab != null
                ? AssetDatabase.GetAssetPath(
                    m_sourcePrefab)
                : string.Empty;

        string sourceGuid =
            string.IsNullOrWhiteSpace(sourcePath)
                ? string.Empty
                : AssetDatabase.AssetPathToGUID(
                    sourcePath);

        HashSet<string> includedIndexPaths =
            CreateIncludedIndexPaths();

        PrefabVariantMigrationLogEditor.Info(
            "Settings",
            $"SourcePath='{sourcePath}', SourceGUID='{sourceGuid}'");

        PrefabVariantMigrationLogEditor.Info(
            "Settings",
            $"BasePath='{NormalizeAssetPath(m_basePrefabPath)}', "
            + $"BaseRootName='{m_baseRootName}', "
            + $"IncludedIndexPathCount={includedIndexPaths.Count}");

        if (m_hierarchyRoot == null)
        {
            return;
        }

        WriteHierarchyNodeToLog(
            m_hierarchyRoot);
    }

    /// <summary>
    /// Hierarchyノード設定を再帰的にログへ記録します。
    /// </summary>
    /// <param name="node">記録するノード。</param>
    private void WriteHierarchyNodeToLog(
        HierarchyNode node)
    {
        if (node == null)
        {
            return;
        }

        PrefabVariantMigrationLogEditor.Info(
            "Hierarchy",
            $"{(node.IncludedInBase ? "BASE" : "VARIANT")} | "
            + $"Path='{node.DisplayPath}', IndexPath='{node.IndexPath}', "
            + $"NestedRoot={node.IsNestedRoot}");

        for (int childIndex = 0;
            childIndex < node.Children.Count;
            childIndex++)
        {
            WriteHierarchyNodeToLog(
                node.Children[childIndex]);
        }
    }

    /// <summary>
    /// 移行元Prefab情報を描画します。
    /// </summary>
    private void DrawSourcePrefabInformation()
    {
        if (m_sourcePrefab == null)
        {
            return;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(m_sourcePrefab);

        string guid =
            AssetDatabase.AssetPathToGUID(sourcePath);

        PrefabAssetType prefabType =
            PrefabUtility.GetPrefabAssetType(m_sourcePrefab);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Asset Path", m_miniBoldStyle);
            EditorGUILayout.SelectableLabel(
                sourcePath,
                m_pathStyle,
                GUILayout.Height(34.0f));

            EditorGUILayout.LabelField("GUID", m_miniBoldStyle);
            EditorGUILayout.SelectableLabel(
                guid,
                m_pathStyle,
                GUILayout.Height(EditorGUIUtility.singleLineHeight));

            EditorGUILayout.LabelField(
                "Prefab Type",
                prefabType.ToString());
        }
    }

    /// <summary>
    /// Base Prefab保存先入力を描画します。
    /// </summary>
    private void DrawBasePathField()
    {
        EditorGUILayout.LabelField(
            "Base Prefab保存先",
            m_miniBoldStyle);

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUI.BeginChangeCheck();

            string path =
                EditorGUILayout.TextField(
                    m_basePrefabPath);

            if (EditorGUI.EndChangeCheck())
            {
                m_basePrefabPath = NormalizeAssetPath(path);
                InvalidateAnalysis();
            }

            if (GUILayout.Button("参照...", GUILayout.Width(80.0f)))
            {
                string defaultName =
                    string.IsNullOrWhiteSpace(m_baseRootName)
                        ? "StageBase"
                        : m_baseRootName;

                string selectedPath =
                    EditorUtility.SaveFilePanelInProject(
                        "Base Prefab保存先",
                        defaultName,
                        "prefab",
                        "新規Base Prefabの保存先を指定してください。");

                if (!string.IsNullOrEmpty(selectedPath))
                {
                    m_basePrefabPath = NormalizeAssetPath(selectedPath);
                    m_baseRootName =
                        Path.GetFileNameWithoutExtension(selectedPath);
                    InvalidateAnalysis();
                }
            }
        }
    }

    /// <summary>
    /// 階層ノードを再帰描画します。
    /// </summary>
    private void DrawHierarchyNode(
        HierarchyNode node)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(node.Depth * TREE_INDENT);

            if (node.Children.Count > 0)
            {
                Rect foldoutRect =
                    GUILayoutUtility.GetRect(
                        14.0f,
                        EditorGUIUtility.singleLineHeight,
                        GUILayout.Width(14.0f));

                node.Expanded =
                    EditorGUI.Foldout(
                        foldoutRect,
                        node.Expanded,
                        GUIContent.none,
                        true);
            }
            else
            {
                GUILayout.Space(14.0f);
            }

            bool isLocked =
                node.IsRoot
                || node.IsLockedByNestedPrefab;

            using (new EditorGUI.DisabledScope(isLocked))
            {
                EditorGUI.BeginChangeCheck();

                bool included =
                    EditorGUILayout.Toggle(
                        node.IncludedInBase,
                        GUILayout.Width(18.0f));

                if (EditorGUI.EndChangeCheck())
                {
                    SetNodeIncluded(node, included);
                    InvalidateAnalysis();
                }
            }

            GUIContent label =
                new GUIContent(
                    node.SourceTransform != null
                        ? node.SourceTransform.name
                        : "Missing",
                    node.DisplayPath);

            EditorGUILayout.LabelField(
                label,
                node.IsNestedRoot
                    ? m_miniBoldStyle
                    : EditorStyles.label);

            GUILayout.FlexibleSpace();

            if (node.IsRoot)
            {
                GUILayout.Label(
                    "BASE固定",
                    EditorStyles.miniLabel,
                    GUILayout.Width(70.0f));
            }
            else if (node.IsNestedRoot)
            {
                GUILayout.Label(
                    "Nested",
                    EditorStyles.miniLabel,
                    GUILayout.Width(50.0f));
            }
            else if (node.IsLockedByNestedPrefab)
            {
                GUILayout.Label(
                    "Nested内",
                    EditorStyles.miniLabel,
                    GUILayout.Width(58.0f));
            }
        }

        if (!node.Expanded)
        {
            return;
        }

        for (int i = 0; i < node.Children.Count; i++)
        {
            DrawHierarchyNode(node.Children[i]);
        }
    }

    /// <summary>
    /// Base/Variant選択数を表示します。
    /// </summary>
    private void DrawSelectionSummary()
    {
        int total = 0;
        int baseCount = 0;

        CountNodes(
            m_hierarchyRoot,
            ref total,
            ref baseCount);

        int variantCount = total - baseCount;

        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(
                $"全体: {total}",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                $"Base: {baseCount}",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                $"Variant専用: {variantCount}",
                m_miniBoldStyle);
        }
    }

    /// <summary>
    /// 解析サマリーを描画します。
    /// </summary>
    private void DrawAnalysisSummary(
        PrefabVariantMigrationUtilityEditor.AnalysisResult result)
    {
        MessageType statusType =
            result.HasErrors
                ? MessageType.Error
                : result.HasWarnings
                    ? MessageType.Warning
                    : MessageType.Info;

        string status =
            result.HasErrors
                ? "変換不可: エラーを修正してください。"
                : result.HasWarnings
                    ? "変換可能: 警告内容を確認してください。"
                    : "変換可能: 基本検証を通過しています。";

        EditorGUILayout.HelpBox(
            status,
            statusType);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(
                $"GameObject合計: {result.TotalGameObjectCount}");

            EditorGUILayout.LabelField(
                $"Baseへ移す: {result.BaseGameObjectCount}");

            EditorGUILayout.LabelField(
                $"Variant専用: {result.VariantGameObjectCount}");

            EditorGUILayout.LabelField(
                $"Component合計: {result.ComponentCount}");

            EditorGUILayout.LabelField(
                $"Nested Prefab: {result.NestedPrefabCount}");

            EditorGUILayout.LabelField(
                $"Missing Script: {result.MissingScriptCount}");

            EditorGUILayout.LabelField(
                $"重複名グループ: {result.DuplicateSiblingNameGroupCount}");

            EditorGUILayout.LabelField(
                $"重複名対象Object: {result.DuplicateSiblingGameObjectCount}");

            EditorGUILayout.LabelField(
                $"解除可能な参照エラー: {result.InvalidBaseToVariantReferenceCount}");

            EditorGUILayout.LabelField(
                $"参照している外部Asset: {result.DependentPrefabOrSceneCount}");
        }
    }

    /// <summary>
    /// 検証メッセージを描画します。
    /// </summary>
    private void DrawValidationIssue(
        PrefabVariantMigrationUtilityEditor.ValidationIssue issue)
    {
        MessageType messageType;

        switch (issue.Severity)
        {
            case PrefabVariantMigrationUtilityEditor.IssueSeverity.ERROR:
                messageType = MessageType.Error;
                break;

            case PrefabVariantMigrationUtilityEditor.IssueSeverity.WARNING:
                messageType = MessageType.Warning;
                break;

            default:
                messageType = MessageType.Info;
                break;
        }

        EditorGUILayout.HelpBox(
            $"{issue.Title}\n{issue.Message}",
            messageType);
    }

    /// <summary>
    /// 変換予定内容を表示します。
    /// </summary>
    private void DrawMigrationPlan()
    {
        string sourcePath =
            m_sourcePrefab != null
                ? AssetDatabase.GetAssetPath(m_sourcePrefab)
                : "未設定";

        string sourceGuid =
            m_sourcePrefab != null
                ? AssetDatabase.AssetPathToGUID(sourcePath)
                : "-";

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(
                "① バックアップ",
                m_miniBoldStyle);
            EditorGUILayout.LabelField(
                "ProjectRoot/PrefabMigrationBackups/... に元.prefabと.metaを保存");

            EditorGUILayout.Space(4.0f);

            EditorGUILayout.LabelField(
                "② Base Prefab作成",
                m_miniBoldStyle);
            EditorGUILayout.LabelField(
                m_basePrefabPath);

            EditorGUILayout.Space(4.0f);

            EditorGUILayout.LabelField(
                "③ 一時Variantを生成し元Prefab本体へ反映",
                m_miniBoldStyle);
            EditorGUILayout.LabelField(sourcePath);
            EditorGUILayout.LabelField(
                ".metaは維持し、.prefab本体のみVariant内容へ置換します。",
                EditorStyles.miniLabel);

            EditorGUILayout.Space(4.0f);

            EditorGUILayout.LabelField(
                "④ GUID検証",
                m_miniBoldStyle);
            EditorGUILayout.SelectableLabel(
                sourceGuid,
                m_pathStyle,
                GUILayout.Height(EditorGUIUtility.singleLineHeight));
        }
    }

    /// <summary>
    /// 変換結果を描画します。
    /// </summary>
    private void DrawConversionResult(
        PrefabVariantMigrationUtilityEditor.ConversionResult result)
    {
        m_resultScroll =
            EditorGUILayout.BeginScrollView(
                m_resultScroll,
                GUILayout.MinHeight(180.0f));

        EditorGUILayout.HelpBox(
            result.Message,
            result.IsSuccess
                ? MessageType.Info
                : MessageType.Error);

        EditorGUILayout.LabelField(
            "GUID Before",
            m_miniBoldStyle);
        EditorGUILayout.SelectableLabel(
            result.BeforeGuid,
            m_pathStyle,
            GUILayout.Height(EditorGUIUtility.singleLineHeight));

        EditorGUILayout.LabelField(
            "GUID After",
            m_miniBoldStyle);
        EditorGUILayout.SelectableLabel(
            result.AfterGuid,
            m_pathStyle,
            GUILayout.Height(EditorGUIUtility.singleLineHeight));

        EditorGUILayout.LabelField(
            "Result Prefab Type",
            result.ResultPrefabType.ToString());

        if (!string.IsNullOrEmpty(result.BackupDirectory))
        {
            EditorGUILayout.LabelField(
                "Backup",
                m_miniBoldStyle);
            EditorGUILayout.SelectableLabel(
                result.BackupDirectory,
                m_pathStyle,
                GUILayout.Height(34.0f));
        }

        if (!string.IsNullOrEmpty(result.LogFilePath))
        {
            EditorGUILayout.LabelField(
                "Debug Log",
                m_miniBoldStyle);

            EditorGUILayout.SelectableLabel(
                result.LogFilePath,
                m_pathStyle,
                GUILayout.Height(34.0f));

            if (GUILayout.Button(
                "ログファイルを表示",
                GUILayout.Height(24.0f)))
            {
                EditorUtility.RevealInFinder(
                    result.LogFilePath);
            }
        }

        if (result.IsSuccess)
        {
            EditorGUILayout.Space(4.0f);
            EditorGUILayout.LabelField(
                "内部Local File ID比較",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                $"維持: {result.StableLocalIdCount}");

            EditorGUILayout.LabelField(
                $"変更: {result.ChangedLocalIdCount}");

            EditorGUILayout.LabelField(
                $"変換後に見つからない: {result.MissingIdentityCount}");

            EditorGUILayout.LabelField(
                $"変換後に追加: {result.AddedIdentityCount}");

            EditorGUILayout.Space(4.0f);
            EditorGUILayout.LabelField(
                "外部参照修復",
                m_miniBoldStyle);

            EditorGUILayout.LabelField(
                $"変換前に検出: {result.CapturedExternalReferenceCount}");

            EditorGUILayout.LabelField(
                $"修復: {result.RepairedExternalReferenceCount}");

            EditorGUILayout.LabelField(
                $"修復Asset: {result.RepairedExternalAssetCount}");

            EditorGUILayout.LabelField(
                $"未解決: {result.UnresolvedExternalReferenceCount}");

            if (result.UnresolvedExternalReferenceCount > 0)
            {
                EditorGUILayout.HelpBox(
                    "未解決の外部参照があります。安全のため変換成功として扱うべきではありません。",
                    MessageType.Error);
            }

            if (result.ChangedLocalIdCount > 0
                || result.MissingIdentityCount > 0)
            {
                EditorGUILayout.HelpBox(
                    "GUIDは維持されていますが、一部の内部Local File IDが変化しています。"
                    + " 変換前に検出できた外部参照は自動修復しますが、変換後はログの修復件数も確認してください。",
                    MessageType.Warning);
            }
        }

        EditorGUILayout.EndScrollView();

        if (result.IsSuccess)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("変換後Prefabを選択"))
                {
                    GameObject converted =
                        AssetDatabase.LoadAssetAtPath<GameObject>(
                            AssetDatabase.GetAssetPath(m_sourcePrefab));

                    if (converted != null)
                    {
                        Selection.activeObject = converted;
                        EditorGUIUtility.PingObject(converted);
                    }
                }

                if (GUILayout.Button("Base Prefabを選択"))
                {
                    GameObject basePrefab =
                        AssetDatabase.LoadAssetAtPath<GameObject>(
                            m_basePrefabPath);

                    if (basePrefab != null)
                    {
                        Selection.activeObject = basePrefab;
                        EditorGUIUtility.PingObject(basePrefab);
                    }
                }
            }
        }
    }

    /// <summary>
    /// セクション見出しを描画します。
    /// </summary>
    private void DrawSectionHeader(
        string title)
    {
        Rect rect =
            EditorGUILayout.GetControlRect(false, 26.0f);

        Color background =
            EditorGUIUtility.isProSkin
                ? new Color(0.20f, 0.20f, 0.20f, 1.0f)
                : new Color(0.90f, 0.90f, 0.90f, 1.0f);

        EditorGUI.DrawRect(rect, background);

        Rect labelRect =
            new Rect(
                rect.x + 8.0f,
                rect.y,
                rect.width - 16.0f,
                rect.height);

        GUI.Label(
            labelRect,
            title,
            m_sectionTitleStyle);
    }

    /// <summary>
    /// 次タブへ進むボタンを描画します。
    /// </summary>
    private void DrawNextButton(
        string label,
        int targetTab,
        bool enabled)
    {
        EditorGUILayout.Space(SECTION_SPACING);

        using (new EditorGUI.DisabledScope(!enabled))
        {
            if (GUILayout.Button(label, GUILayout.Height(30.0f)))
            {
                m_selectedTab = targetTab;
            }
        }
    }

    /// <summary>
    /// 前タブへ戻るボタンを描画します。
    /// </summary>
    private void DrawPreviousButton(
        string label,
        int targetTab)
    {
        EditorGUILayout.Space(SECTION_SPACING);

        if (GUILayout.Button(label, GUILayout.Height(30.0f)))
        {
            m_selectedTab = targetTab;
        }
    }

    /// <summary>
    /// 移行元Prefabを変更します。
    /// </summary>
    private void SetSourcePrefab(
        GameObject sourcePrefab)
    {
        m_sourcePrefab = sourcePrefab;
        m_hierarchyRoot = null;
        m_conversionResult = null;
        m_acknowledgeWarnings = false;

        if (m_sourcePrefab != null)
        {
            BuildHierarchyTree();
            SetDefaultBasePath();
        }
        else
        {
            m_basePrefabPath = string.Empty;
            m_baseRootName = string.Empty;
        }

        InvalidateAnalysis();
    }

    /// <summary>
    /// 移行元Prefabから階層選択データを構築します。
    /// </summary>
    private void BuildHierarchyTree()
    {
        if (m_sourcePrefab == null)
        {
            m_hierarchyRoot = null;
            return;
        }

        Transform root = m_sourcePrefab.transform;

        m_hierarchyRoot =
            BuildHierarchyNode(
                root,
                root,
                null,
                0,
                false);
    }

    /// <summary>
    /// 階層選択ノードを再帰生成します。
    /// </summary>
    private HierarchyNode BuildHierarchyNode(
        Transform current,
        Transform root,
        HierarchyNode parent,
        int depth,
        bool insideNestedPrefab)
    {
        bool isRoot = current == root;
        bool isNestedRoot =
            !isRoot
            && PrefabUtility.IsAnyPrefabInstanceRoot(current.gameObject);

        HierarchyNode node =
            new HierarchyNode
            {
                SourceTransform = current,
                Parent = parent,
                IndexPath =
                    PrefabVariantMigrationUtilityEditor.GetIndexPath(
                        current,
                        root),
                DisplayPath =
                    PrefabVariantMigrationUtilityEditor.GetDisplayPath(
                        current,
                        root),
                IncludedInBase = true,
                Expanded = depth < 2,
                IsRoot = isRoot,
                IsNestedRoot = isNestedRoot,
                IsLockedByNestedPrefab = insideNestedPrefab,
                Depth = depth
            };

        bool childInsideNested =
            insideNestedPrefab || isNestedRoot;

        for (int i = 0; i < current.childCount; i++)
        {
            HierarchyNode child =
                BuildHierarchyNode(
                    current.GetChild(i),
                    root,
                    node,
                    depth + 1,
                    childInsideNested);

            node.Children.Add(child);
        }

        return node;
    }

    /// <summary>
    /// Base保存先の初期値を設定します。
    /// </summary>
    private void SetDefaultBasePath()
    {
        string sourcePath =
            AssetDatabase.GetAssetPath(m_sourcePrefab);

        if (string.IsNullOrEmpty(sourcePath))
        {
            return;
        }

        string directory =
            Path.GetDirectoryName(sourcePath)?.Replace('\\', '/');

        string sourceName =
            Path.GetFileNameWithoutExtension(sourcePath);

        string baseName =
            sourceName + "Base";

        m_baseRootName = baseName;
        m_basePrefabPath =
            string.IsNullOrEmpty(directory)
                ? $"Assets/{baseName}.prefab"
                : $"{directory}/{baseName}.prefab";
    }

    /// <summary>
    /// ノードのBase設定を変更します。
    /// </summary>
    private void SetNodeIncluded(
        HierarchyNode node,
        bool included)
    {
        if (node == null || node.IsRoot)
        {
            return;
        }

        node.IncludedInBase = included;

        // OFFにした場合は子孫もすべてVariant側へ送る
        if (!included)
        {
            SetChildrenIncluded(node, false);
            return;
        }

        // ONにした場合は祖先もBaseへ含める
        HierarchyNode parent = node.Parent;

        while (parent != null)
        {
            parent.IncludedInBase = true;
            parent = parent.Parent;
        }

        // Nested Prefab Rootは内部を一括で扱う
        if (node.IsNestedRoot)
        {
            SetChildrenIncluded(node, true);
        }
    }

    /// <summary>
    /// 子孫ノードのBase設定を一括変更します。
    /// </summary>
    private void SetChildrenIncluded(
        HierarchyNode node,
        bool included)
    {
        for (int i = 0; i < node.Children.Count; i++)
        {
            HierarchyNode child = node.Children[i];
            child.IncludedInBase = included;
            SetChildrenIncluded(child, included);
        }
    }

    /// <summary>
    /// 全ノードのBase設定を変更します。
    /// </summary>
    private void SetAllNodesIncluded(
        HierarchyNode node,
        bool included)
    {
        if (node == null)
        {
            return;
        }

        node.IncludedInBase =
            node.IsRoot || included;

        for (int i = 0; i < node.Children.Count; i++)
        {
            SetAllNodesIncluded(
                node.Children[i],
                included);
        }
    }

    /// <summary>
    /// 全ノードの展開状態を変更します。
    /// </summary>
    private void SetAllNodesExpanded(
        HierarchyNode node,
        bool expanded)
    {
        if (node == null)
        {
            return;
        }

        node.Expanded = expanded;

        for (int i = 0; i < node.Children.Count; i++)
        {
            SetAllNodesExpanded(
                node.Children[i],
                expanded);
        }
    }

    /// <summary>
    /// GameObject選択数を再帰集計します。
    /// </summary>
    private void CountNodes(
        HierarchyNode node,
        ref int total,
        ref int baseCount)
    {
        if (node == null)
        {
            return;
        }

        total++;

        if (node.IncludedInBase)
        {
            baseCount++;
        }

        for (int i = 0; i < node.Children.Count; i++)
        {
            CountNodes(
                node.Children[i],
                ref total,
                ref baseCount);
        }
    }

    /// <summary>
    /// 保存していたIndex PathからBase選択状態を復元します。
    /// </summary>
    /// <param name="node">復元するHierarchy Node。</param>
    /// <param name="includedIndexPaths">Baseへ含めるIndex Path集合。</param>
    private void ApplyIncludedIndexPaths(
        HierarchyNode node,
        HashSet<string> includedIndexPaths)
    {
        if (node == null
            || includedIndexPaths == null)
        {
            return;
        }

        node.IncludedInBase =
            node.IsRoot
            || includedIndexPaths.Contains(
                node.IndexPath);

        for (int i = 0;
            i < node.Children.Count;
            i++)
        {
            ApplyIncludedIndexPaths(
                node.Children[i],
                includedIndexPaths);
        }
    }

    /// <summary>
    /// 現在のBase選択Index Path集合を生成します。
    /// </summary>
    private HashSet<string> CreateIncludedIndexPaths()
    {
        HashSet<string> paths =
            new HashSet<string>();

        CollectIncludedIndexPaths(
            m_hierarchyRoot,
            paths);

        return paths;
    }

    /// <summary>
    /// Base選択Index Pathを再帰収集します。
    /// </summary>
    private void CollectIncludedIndexPaths(
        HierarchyNode node,
        HashSet<string> paths)
    {
        if (node == null)
        {
            return;
        }

        if (node.IncludedInBase)
        {
            paths.Add(node.IndexPath);
        }

        for (int i = 0; i < node.Children.Count; i++)
        {
            CollectIncludedIndexPaths(
                node.Children[i],
                paths);
        }
    }

    /// <summary>
    /// 現在設定で事前解析します。
    /// </summary>
    private void RunAnalysis(
        bool resetWarningAcknowledgement = true)
    {
        m_analysisResult =
            PrefabVariantMigrationUtilityEditor.Analyze(
                m_sourcePrefab,
                NormalizeAssetPath(m_basePrefabPath),
                CreateIncludedIndexPaths());

        if (resetWarningAcknowledgement)
        {
            m_acknowledgeWarnings = false;
        }

        Repaint();
    }

    /// <summary>
    /// Variant変換を実行します。
    /// </summary>
    private void ExecuteConversion()
    {
        RunAnalysis(false);

        if (m_analysisResult == null
            || m_analysisResult.HasErrors)
        {
            EditorUtility.DisplayDialog(
                "変換できません",
                "事前検証にエラーがあります。検証結果を確認してください。",
                "OK");

            m_selectedTab = 2;
            return;
        }

        if (m_analysisResult.HasWarnings
            && !m_acknowledgeWarnings)
        {
            return;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(m_sourcePrefab);

        string guid =
            AssetDatabase.AssetPathToGUID(sourcePath);

        bool confirmed =
            EditorUtility.DisplayDialog(
                "Prefab Variantへ変換します",
                "以下の処理を実行します。\n\n"
                + $"移行元: {sourcePath}\n"
                + $"GUID: {guid}\n\n"
                + $"Base作成: {m_basePrefabPath}\n\n"
                + "一時Variantを作成し、元Prefabの.metaを維持したまま"
                + ".prefab本体だけをVariant内容へ置換します。\n"
                + "Prefab内部Local File IDが変化した場合は、変換前に検出した"
                + "Scene / Prefab / ScriptableObject系Assetの外部参照も自動修復します。\n"
                + "修復できない参照がある場合はロールバックします。\n"
                + "実行前に元Prefabと修復対象Assetを自動バックアップします。",
                "変換実行",
                "キャンセル");

        if (!confirmed)
        {
            return;
        }

        BeginOperationLog(
            "ConvertToVariant");

        m_conversionResult =
            PrefabVariantMigrationUtilityEditor.Convert(
                m_sourcePrefab,
                NormalizeAssetPath(m_basePrefabPath),
                m_baseRootName,
                CreateIncludedIndexPaths());

        m_conversionResult.LogFilePath =
            EndOperationLog(
                m_conversionResult.IsSuccess,
                m_conversionResult.Message);

        if (m_conversionResult.IsSuccess)
        {
            string sourceAssetPath = sourcePath;
            m_sourcePrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(
                    sourceAssetPath);

            // 変換後はRegular Prefabではなくなるため、選択UIは再利用しない
            m_hierarchyRoot = null;
            m_analysisResult = null;
        }

        Repaint();
    }

    /// <summary>
    /// 解析結果を無効化します。
    /// </summary>
    private void InvalidateAnalysis()
    {
        m_analysisResult = null;
        m_acknowledgeWarnings = false;
    }

    /// <summary>
    /// Asset Path表記を正規化します。
    /// </summary>
    private static string NormalizeAssetPath(
        string path)
    {
        return string.IsNullOrEmpty(path)
            ? string.Empty
            : path.Replace('\\', '/').Trim();
    }
}

#endif
