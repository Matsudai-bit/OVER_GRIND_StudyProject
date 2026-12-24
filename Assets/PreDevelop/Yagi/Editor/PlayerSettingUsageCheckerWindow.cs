using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Player Prefabの数値とScriptableObject参照の使用先を一覧表示します。</summary>
public sealed class PlayerSettingUsageCheckerWindow : EditorWindow
{
    private const string DEFAULT_PREFAB_PATH = "Assets/Develop/Program/Prefabs/InGame/Actor/PlayerRoot.prefab";
    private const string RUNTIME_SCRIPT_PATH = "Assets/Develop/Program/Scripts/Runtime/";
    private const int MAX_REFERENCE_DEPTH = 8;
    private static readonly Dictionary<string, string> ASSET_LABELS = new()
    {
        { "HealthValueParameterAsset", "体力" },
        { "PlayerAnimationPresenterParameterAsset", "アニメーション" },
        { "PlayerAttackAssistParameterAsset", "攻撃補助" },
        { "PlayerAttackControllerParameterAsset", "攻撃動作" },
        { "PlayerAttackParameterAsset", "攻撃ヒット" },
        { "PlayerBoostChargingParameterAsset", "ブーストチャージ" },
        { "PlayerCameraControllerParameterAsset", "カメラ" },
        { "PlayerChainsawSpeedData", "チェーンソー速度" },
        { "PlayerElectricDamageParameterAsset", "電気ダメージ" },
        { "PlayerGroundParameterAsset", "接地" },
        { "PlayerHitDebugInputParameterAsset", "被弾デバッグ" },
        { "PlayerHurtParameterAsset", "被ダメージ" },
        { "PlayerInputReaderParameterAsset", "入力" },
        { "PlayerInvincibilityParameterAsset", "無敵時間" },
        { "PlayerKickbackParameterAsset", "キックバック" },
        { "PlayerKnockbackProfile", "ノックバック" },
        { "PlayerLockOnCameraParameterAsset", "ロックオンカメラ" },
        { "PlayerMonitorParameterAsset", "状態監視" },
        { "PlayerMotorComponentParameterAsset", "移動時の物理判定" },
        { "PlayerMovementParameterAsset", "移動・ジャンプ" },
        { "PlayerObstacleParameterAsset", "障害物" },
        { "PlayerRailDetectionParameterAsset", "レール検知" },
        { "PlayerRailGrindChargeParameterAsset", "レールチャージ" },
        { "PlayerRailJumpParameterAsset", "レールジャンプ" },
        { "PlayerRootControllerParameterAsset", "Player全体設定" },
        { "PlayerStateMachineParameterAsset", "状態切り替え" },
        { "PlayerTargetingControllerParameterAsset", "ターゲット選択" },
        { "PlayerTargetParameterAsset", "ターゲット判定" },
        { "PlayerVBoostMovementParameterAsset", "Vブースト移動" },
        { "SplineGrindControllerParameterAsset", "レール走行" },
        { "HurtboxParameterAsset", "被弾判定" }
    };
    private static readonly Dictionary<string, string> COMPONENT_LABELS = new()
    {
        { "PlayerRootController", "Player全体" },
        { "PlayerInputReader", "入力" },
        { "PlayerMonitor", "状態監視" },
        { "PlayerMotor", "移動" },
        { "PlayerKickbackController", "キックバック" },
        { "PlayerStateMachineComponent", "状態切り替え" },
        { "PlayerAnimationPresenter", "アニメーション" },
        { "PlayerAttackController", "攻撃" },
        { "SplineGrindController", "レール走行" },
        { "PlayerHealth", "体力" },
        { "PlayerHitDebugInput", "被弾デバッグ" },
        { "PlayerTargetingController", "ターゲット選択" },
        { "PlayerStatusProvider", "ステータス" },
        { "PlayerDynamicParameterController", "動的パラメータ" },
        { "PlayerChainsawPresenter", "チェーンソー表示" },
        { "PlayerFootIK", "足IK" },
        { "PlayerRumbleController", "振動" },
        { "PlayerLockOnCamera", "ロックオンカメラ" },
        { "PlayerElectricDamageController", "電気ダメージ" }
    };

    private GameObject m_prefab;
    private Vector2 m_listScroll;
    private Vector2 m_detailScroll;
    private string m_filter = string.Empty;
    private Object m_selected;
    private Editor m_selectedEditor;
    private bool m_showWarnings;
    private bool m_showAllNumbers = true;
    private bool m_showOriginalInspector;
    private readonly List<ComponentEntry> m_components = new();
    private readonly Dictionary<ScriptableObject, List<string>> m_assetUsages = new();
    private readonly List<string> m_warnings = new();

    private sealed class ComponentEntry
    {
        public MonoBehaviour Component;
        public string HierarchyPath;
        public readonly List<NumberEntry> Numbers = new();
        public readonly List<ReferenceEntry> References = new();
    }

    private sealed class NumberEntry
    {
        public string Name;
        public string Path;
        public string Value;
    }

    private sealed class ReferenceEntry
    {
        public string FieldName;
        public string FieldPath;
        public ScriptableObject Asset;
        public string AssetPath;
        public readonly List<NumberEntry> Numbers = new();
        public readonly List<ReferenceEntry> Children = new();
    }

    /// <summary>設定の使用先チェッカーを開きます。</summary>
    [MenuItem("Tools/Yagi/Player設定の使用先チェッカー")]
    public static void Open()
    {
        GetWindow<PlayerSettingUsageCheckerWindow>("Player設定の使用先").Show();
    }

    /// <summary>初回表示時に標準のPlayer Prefabを読み込みます。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(690f, 400f);
        m_prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DEFAULT_PREFAB_PATH);
        Refresh();
    }

    /// <summary>ウィンドウに戻ったとき最新の保存値を読み込みます。</summary>
    private void OnFocus() => Refresh();

    /// <summary>埋め込みInspectorを破棄します。</summary>
    private void OnDisable()
    {
        if (m_selectedEditor != null) DestroyImmediate(m_selectedEditor);
    }

    /// <summary>Prefab、警告、設定一覧を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("Player 設定の使用先",
            "左で設定を選択 → 右で使用先と保存数値を確認", CharacterDebugLiveGui.STATE_COLOR);

        using (new EditorGUILayout.HorizontalScope())
        {
            GameObject selected = (GameObject)EditorGUILayout.ObjectField("確認するPrefab", m_prefab, typeof(GameObject), false);
            if (selected != m_prefab)
            {
                m_prefab = selected;
                Refresh();
            }
            if (GUILayout.Button("再読込", GUILayout.Width(72))) Refresh();
        }

        if (m_prefab == null)
        {
            EditorGUILayout.HelpBox("確認するPlayer Prefabを選択してください。", MessageType.Warning);
            return;
        }

        CharacterDebugLiveGui.DrawStatus(
            m_warnings.Count == 0 ? $"確認できる設定: {m_assetUsages.Count}件 / コンポーネント: {m_components.Count}件 / 要確認: 0件"
                : $"確認できる設定: {m_assetUsages.Count}件 / コンポーネント: {m_components.Count}件 / 要確認: {m_warnings.Count}件",
            m_warnings.Count == 0, m_warnings.Count > 0);
        m_showWarnings = CharacterDebugLiveGui.DrawFoldoutSection(m_showWarnings,
            $"要確認の項目（{m_warnings.Count}件）", CharacterDebugLiveGui.ATTACK_COLOR);
        if (m_showWarnings)
            foreach (string warning in m_warnings)
                EditorGUILayout.HelpBox(warning, MessageType.Warning);

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Min(300f, position.width * 0.38f))))
            {
                EditorGUILayout.LabelField("① 設定元を選ぶ", EditorStyles.boldLabel);
                m_filter = EditorGUILayout.TextField("名前で探す", m_filter);
                m_listScroll = EditorGUILayout.BeginScrollView(m_listScroll);
                DrawSourceList();
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("② 設定値と使用先を確認する", EditorStyles.boldLabel);
                m_detailScroll = EditorGUILayout.BeginScrollView(m_detailScroll);
                DrawSelectedDetail();
                EditorGUILayout.EndScrollView();
            }
        }
    }

    /// <summary>Prefab内のPlayer用Scriptと、その数値および参照を収集します。</summary>
    private void Refresh()
    {
        m_components.Clear();
        m_assetUsages.Clear();
        m_warnings.Clear();
        if (m_prefab == null) return;

        string prefabPath = AssetDatabase.GetAssetPath(m_prefab);
        if (!prefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            m_warnings.Add("選択対象はPrefabアセットにしてください。");
            return;
        }

        foreach (Transform transform in m_prefab.GetComponentsInChildren<Transform>(true))
        {
            MonoBehaviour[] behaviours = transform.GetComponents<MonoBehaviour>();
            foreach (MonoBehaviour behaviour in behaviours)
            {
                if (behaviour == null)
                {
                    m_warnings.Add($"{GetHierarchyPath(transform)}: Missing Scriptがあります。");
                    continue;
                }

                MonoScript script = MonoScript.FromMonoBehaviour(behaviour);
                if (script == null || !AssetDatabase.GetAssetPath(script).StartsWith(RUNTIME_SCRIPT_PATH, StringComparison.Ordinal))
                    continue;

                ComponentEntry entry = new ComponentEntry
                {
                    Component = behaviour,
                    HierarchyPath = GetHierarchyPath(transform)
                };
                ScanObject(behaviour, entry.Numbers, entry.References, new HashSet<ScriptableObject>(), 0,
                    $"{entry.HierarchyPath} / {behaviour.GetType().Name}");
                m_components.Add(entry);
            }
        }

        if (m_components.Count == 0)
            m_warnings.Add("プロジェクトのRuntime Scriptが見つかりません。PrefabとScriptの配置を確認してください。");
        if (m_selected == null ||
            (m_selected is ScriptableObject selectedAsset && !m_assetUsages.ContainsKey(selectedAsset)) ||
            (m_selected is MonoBehaviour selectedComponent &&
             !m_components.Exists(entry => entry.Component == selectedComponent)))
            m_selected = null;
        if (m_selected == null && m_assetUsages.Count > 0)
        {
            foreach (ScriptableObject asset in m_assetUsages.Keys)
            {
                m_selected = asset;
                break;
            }
        }
        Repaint();
    }

    /// <summary>保存済みの数値とScriptableObject参照を再帰的に取得します。</summary>
    private void ScanObject(Object source, List<NumberEntry> numbers, List<ReferenceEntry> references,
        HashSet<ScriptableObject> ancestors, int depth, string usage)
    {
        SerializedObject serialized = new SerializedObject(source);
        SerializedProperty iterator = serialized.GetIterator();
        bool enterChildren = true;
        while (iterator.NextVisible(enterChildren))
        {
            enterChildren = true;
            if (iterator.propertyPath == "m_Script") continue;
            if (iterator.propertyPath.EndsWith(".Array.size", StringComparison.Ordinal)) continue;

            if (iterator.propertyType == SerializedPropertyType.Integer || iterator.propertyType == SerializedPropertyType.Float)
            {
                numbers.Add(new NumberEntry
                {
                    Name = iterator.displayName,
                    Path = iterator.propertyPath,
                    Value = iterator.propertyType == SerializedPropertyType.Integer
                        ? iterator.longValue.ToString()
                        : iterator.propertyType == SerializedPropertyType.Float && iterator.type == "double"
                            ? iterator.doubleValue.ToString("G15")
                            : iterator.floatValue.ToString("G7")
                });
            }
            else if (iterator.propertyType == SerializedPropertyType.ObjectReference)
            {
                ScriptableObject asset = iterator.objectReferenceValue as ScriptableObject;
                bool expectedAsset = asset != null || IsScriptableObjectField(source.GetType(), iterator.propertyPath);
                if (!expectedAsset) continue;

                ReferenceEntry reference = new ReferenceEntry
                {
                    FieldName = iterator.displayName,
                    FieldPath = iterator.propertyPath,
                    Asset = asset,
                    AssetPath = asset == null ? string.Empty : AssetDatabase.GetAssetPath(asset)
                };
                references.Add(reference);

                if (asset != null)
                {
                    if (!m_assetUsages.TryGetValue(asset, out List<string> usages))
                    {
                        usages = new List<string>();
                        m_assetUsages.Add(asset, usages);
                    }
                    string use = $"{usage} / {reference.FieldPath}";
                    if (!usages.Contains(use)) usages.Add(use);
                }

                if (asset == null)
                {
                    m_warnings.Add($"{usage} / {reference.FieldPath}: 保存値が未設定です。実行時に別Assetから代入する設計か確認してください。");
                }
                else if (string.IsNullOrEmpty(reference.AssetPath))
                {
                    m_warnings.Add($"{usage} / {reference.FieldPath}: 参照先が保存済みアセットではありません。");
                }
                else if (depth < MAX_REFERENCE_DEPTH && ancestors.Add(asset))
                {
                    ScanObject(asset, reference.Numbers, reference.Children, ancestors, depth + 1,
                        $"{usage} / {reference.FieldPath} → {asset.name}");
                    ancestors.Remove(asset);
                }
            }
        }
    }

    /// <summary>直下のシリアライズフィールドがScriptableObject型か確認します。</summary>
    /// <returns>ScriptableObject型ならtrue、それ以外ならfalse。</returns>
    private static bool IsScriptableObjectField(Type sourceType, string propertyPath)
    {
        if (propertyPath.Contains(".")) return false;
        for (Type type = sourceType; type != null; type = type.BaseType)
        {
            FieldInfo field = type.GetField(propertyPath,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null) return typeof(ScriptableObject).IsAssignableFrom(field.FieldType);
        }
        return false;
    }

    /// <summary>Prefab内で識別できるGameObjectの階層名を返します。</summary>
    private static string GetHierarchyPath(Transform transform)
    {
        string path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }
        return path;
    }

    /// <summary>設定アセットとPrefab内コンポーネントを選択しやすい一覧で描画します。</summary>
    private void DrawSourceList()
    {
        CharacterDebugLiveGui.DrawSection($"設定データ（{m_assetUsages.Count}件）", CharacterDebugLiveGui.CHARGE_COLOR);
        EditorGUILayout.LabelField("Playerから参照されている設定ファイル", EditorStyles.wordWrappedMiniLabel);
        List<ScriptableObject> assets = new List<ScriptableObject>(m_assetUsages.Keys);
        assets.Sort((left, right) => string.Compare(GetAssetLabel(left), GetAssetLabel(right), StringComparison.OrdinalIgnoreCase));
        foreach (ScriptableObject asset in assets)
        {
            string label = GetAssetLabel(asset);
            if (!ContainsFilter(label) && !ContainsFilter(asset.name) && !ContainsFilter(asset.GetType().Name)) continue;
            DrawSourceButton(asset, label);
            EditorGUILayout.LabelField(asset.name, EditorStyles.wordWrappedMiniLabel);
        }

        CharacterDebugLiveGui.DrawSection($"Prefab内の動作部品（{m_components.Count}件）", CharacterDebugLiveGui.MOVE_COLOR);
        EditorGUILayout.LabelField("Player Prefabに付いているコンポーネント", EditorStyles.wordWrappedMiniLabel);
        foreach (ComponentEntry entry in m_components)
        {
            string scriptName = entry.Component.GetType().Name;
            string label = COMPONENT_LABELS.TryGetValue(scriptName, out string japaneseName)
                ? japaneseName + " / " + scriptName
                : scriptName;
            if (!ContainsFilter(label) && !ContainsFilter(entry.HierarchyPath)) continue;
            DrawSourceButton(entry.Component, label);
            EditorGUILayout.LabelField(entry.HierarchyPath, EditorStyles.wordWrappedMiniLabel);
        }
    }

    /// <summary>アセットの役割を日本語で先に示し、元のアセット名も識別できるようにします。</summary>
    private static string GetAssetLabel(ScriptableObject asset)
    {
        return ASSET_LABELS.TryGetValue(asset.GetType().Name, out string label)
            ? label + " 設定"
            : asset.name;
    }

    /// <summary>一覧の選択ボタンを描画します。</summary>
    private void DrawSourceButton(Object source, string label)
    {
        GUIStyle style = m_selected == source ? EditorStyles.toolbarButton : EditorStyles.miniButton;
        if (GUILayout.Button(label, style))
        {
            m_selected = source;
            m_detailScroll = Vector2.zero;
        }
    }

    /// <summary>選択対象の使用先と既存の専用Inspectorを表示します。</summary>
    private void DrawSelectedDetail()
    {
        if (m_selected == null)
        {
            EditorGUILayout.HelpBox("左側で設定アセットまたはPrefab内のScriptを選択してください。", MessageType.Info);
            return;
        }

        bool isAsset = m_selected is ScriptableObject;
        CharacterDebugLiveGui.DrawSection(
            isAsset ? GetAssetLabel((ScriptableObject)m_selected) : "Prefab内の動作部品",
            isAsset ? CharacterDebugLiveGui.CHARGE_COLOR : CharacterDebugLiveGui.MOVE_COLOR);
        EditorGUILayout.LabelField(m_selected.name, EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Inspectorで開く", GUILayout.Width(120))) SelectObject(m_selected);
            if (!isAsset && GUILayout.Button("Prefabを開く", GUILayout.Width(110)))
                AssetDatabase.OpenAsset(m_prefab);
        }

        if (m_selected is ScriptableObject asset && m_assetUsages.TryGetValue(asset, out List<string> usages))
        {
            EditorGUILayout.Space(8);
            CharacterDebugLiveGui.DrawSection($"この設定の使用先（{usages.Count}件）", CharacterDebugLiveGui.STATE_COLOR);
            foreach (string usage in usages)
                EditorGUILayout.LabelField("・" + usage, EditorStyles.wordWrappedMiniLabel);
        }
        else if (m_selected is MonoBehaviour behaviour)
        {
            ComponentEntry entry = m_components.Find(item => item.Component == behaviour);
            if (entry != null)
            {
                CharacterDebugLiveGui.DrawSection("Prefabでの配置と参照", CharacterDebugLiveGui.STATE_COLOR);
                EditorGUILayout.LabelField("配置場所: " + entry.HierarchyPath, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField($"直接保存された数値: {entry.Numbers.Count}件 / 設定データ参照: {entry.References.Count}件", EditorStyles.wordWrappedMiniLabel);
            }
        }

        m_showAllNumbers = CharacterDebugLiveGui.DrawFoldoutSection(m_showAllNumbers,
            "すべての保存数値（日本語）", CharacterDebugLiveGui.HEALTH_COLOR);
        if (m_showAllNumbers) DrawAllNumbers(m_selected);

        m_showOriginalInspector = CharacterDebugLiveGui.DrawFoldoutSection(m_showOriginalInspector,
            "元のInspectorで編集", CharacterDebugLiveGui.SOURCE_COLOR);
        if (m_showOriginalInspector)
        {
            Editor.CreateCachedEditor(m_selected, null, ref m_selectedEditor);
            if (m_selectedEditor != null) m_selectedEditor.OnInspectorGUI();
        }
    }

    /// <summary>専用Inspectorで省略される値も含め、保存された数値を確認用に表示します。</summary>
    private static void DrawAllNumbers(Object source)
    {
        SerializedObject serialized = new SerializedObject(source);
        SerializedProperty iterator = serialized.GetIterator();
        bool hasNumber = false;
        while (iterator.NextVisible(true))
        {
            if (iterator.propertyPath.EndsWith(".Array.size", StringComparison.Ordinal)) continue;
            if (iterator.propertyType != SerializedPropertyType.Integer &&
                iterator.propertyType != SerializedPropertyType.Float) continue;
            hasNumber = true;
            string value = iterator.propertyType == SerializedPropertyType.Integer
                ? iterator.longValue.ToString()
                : iterator.type == "double" ? iterator.doubleValue.ToString("G15") : iterator.floatValue.ToString("G7");
            CharacterDebugLiveGui.DrawValue(PlayerSettingJapaneseLabels.GetLabel(iterator),
                value, iterator.propertyPath);
        }
        if (!hasNumber) EditorGUILayout.LabelField("保存された数値はありません。", EditorStyles.miniLabel);
    }

    /// <summary>一覧の検索文字列に名前が一致するか判定します。</summary>
    /// <returns>一致、または検索語が空ならtrue。それ以外はfalse。</returns>
    private bool ContainsFilter(string value)
    {
        return string.IsNullOrWhiteSpace(m_filter) ||
               value.IndexOf(m_filter, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>対象をInspectorに表示しProjectウィンドウで強調します。</summary>
    private static void SelectObject(Object target)
    {
        Selection.activeObject = target;
        EditorGUIUtility.PingObject(target);
    }
}
