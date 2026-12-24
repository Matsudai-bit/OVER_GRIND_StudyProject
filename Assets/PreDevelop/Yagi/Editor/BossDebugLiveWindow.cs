using System;
using UnityEditor;
using UnityEngine;

/// <summary>BossのPhase Rootの数値を別ウィンドウで継続表示します。</summary>
public sealed class BossDebugLiveWindow : EditorWindow
{
    private const string PREFAB_DIRECTORY = "Assets/Develop/Program/Prefabs/InGame/Actor/Boss/S1/";
    private const string BOSS_SCRIPT_PATH = "Assets/Develop/Program/Scripts/Runtime/Gameplay/Characters/Boss/";
    private const double REPAINT_INTERVAL = 0.1d;
    private const double SOURCE_REFRESH_INTERVAL = 2d;
    private static readonly BossDebugLivePreferences.Metric[] STATE_METRICS =
    {
        BossDebugLivePreferences.Metric.CURRENT_PHASE, BossDebugLivePreferences.Metric.CURRENT_STATE,
        BossDebugLivePreferences.Metric.PHASE_ACTIVE, BossDebugLivePreferences.Metric.TRANSITIONING
    };
    private static readonly BossDebugLivePreferences.Metric[] MOVE_METRICS =
    {
        BossDebugLivePreferences.Metric.HORIZONTAL_SPEED, BossDebugLivePreferences.Metric.MOVE_SPEED_LIMIT,
        BossDebugLivePreferences.Metric.SPEED_RATE, BossDebugLivePreferences.Metric.WORLD_POSITION
    };
    private static readonly BossDebugLivePreferences.Metric[] WEAK_POINT_METRICS =
    {
        BossDebugLivePreferences.Metric.WEAK_POINT_HEALTH, BossDebugLivePreferences.Metric.WEAK_POINT_STATE
    };
    private static readonly BossDebugLivePreferences.Metric[] ATTACK_METRICS =
        { BossDebugLivePreferences.Metric.ATTACK_DAMAGE };

    private CharacterDebugLiveSourceCatalog m_catalog;
    private BossPhaseID m_phase;
    private GameObject m_prefab;
    private GameObject m_runtimeRoot;
    private BossPhaseController m_phaseController;
    private BossController m_bossController;
    private BossMotor m_motor;
    private BossBreakablePart[] m_parts;
    private AttackHitbox[] m_hitboxes;
    private Vector2 m_pickerScroll;
    private Vector2 m_valuesScroll;
    private string m_search = string.Empty;
    private bool m_showBossChoices;
    private bool m_showAssetChoices;
    private double m_nextRepaint;
    private double m_nextSourceRefresh;

    /// <summary>Phase1 Rootのウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/Bossデバッグ表示/Phase1_Root")]
    public static void OpenPhase1() => OpenPhase(BossPhaseID.PHASE_1);

    /// <summary>Phase2 Rootのウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/Bossデバッグ表示/Phase2_Root")]
    public static void OpenPhase2() => OpenPhase(BossPhaseID.PHASE_2);

    /// <summary>Phase3 Rootのウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/Bossデバッグ表示/Phase3_Root")]
    public static void OpenPhase3() => OpenPhase(BossPhaseID.PHASE_3);

    /// <summary>指定フェーズを選んでウィンドウを開きます。</summary>
    private static void OpenPhase(BossPhaseID phase)
    {
        BossDebugLiveWindow window = GetWindow<BossDebugLiveWindow>("Boss実行時データ");
        window.SetPhase(phase);
        window.Show();
    }

    /// <summary>PrefabとEditorイベントを初期化します。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(690f, 350f);
        m_phase = BossDebugLivePreferences.SelectedPhase;
        SetPhase(m_phase);
        EditorApplication.update += HandleEditorUpdate;
        EditorApplication.playModeStateChanged += HandlePlayModeChange;
    }

    /// <summary>Editorイベントを解除します。</summary>
    private void OnDisable()
    {
        EditorApplication.update -= HandleEditorUpdate;
        EditorApplication.playModeStateChanged -= HandlePlayModeChange;
    }

    /// <summary>選択フェーズと標準Prefabを切り替えます。</summary>
    private void SetPhase(BossPhaseID phase)
    {
        m_phase = phase;
        BossDebugLivePreferences.SelectedPhase = phase;
        int number = (int)phase + 1;
        m_prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            $"{PREFAB_DIRECTORY}P{number}/Phase{number}_Root.prefab");
        m_catalog = new CharacterDebugLiveSourceCatalog(BOSS_SCRIPT_PATH, $"Boss P{number}");
        RefreshSources();
    }

    /// <summary>プレイ中に値を更新し、フェーズの切替も追跡します。</summary>
    private void HandleEditorUpdate()
    {
        if (!EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (now >= m_nextSourceRefresh)
        {
            m_nextSourceRefresh = now + SOURCE_REFRESH_INTERVAL;
            if (m_runtimeRoot == null) RefreshSources();
        }
        if (BossDebugLivePreferences.Visible && now >= m_nextRepaint)
        {
            m_nextRepaint = now + REPAINT_INTERVAL;
            Repaint();
        }
    }

    /// <summary>プレイモード切替後にシーンのBossを再取得します。</summary>
    private void HandlePlayModeChange(PlayModeStateChange state)
    {
        EditorApplication.delayCall += RefreshSources;
    }

    /// <summary>実行中のフェーズRootと表示候補を取得します。</summary>
    private void RefreshSources()
    {
        m_runtimeRoot = null;
        m_phaseController = null;
        m_bossController = null;
        if (EditorApplication.isPlaying) FindRuntimePhaseRoot();
        m_catalog?.Rebuild(m_runtimeRoot != null ? m_runtimeRoot : m_prefab);
        m_motor = m_bossController != null && m_bossController.Motor != null
            ? m_bossController.Motor : m_runtimeRoot != null ? m_runtimeRoot.GetComponentInChildren<BossMotor>(true) : null;
        m_parts = m_runtimeRoot != null ? m_runtimeRoot.GetComponentsInChildren<BossBreakablePart>(true) : null;
        m_hitboxes = m_runtimeRoot != null ? m_runtimeRoot.GetComponentsInChildren<AttackHitbox>(true) : null;
        Repaint();
    }

    /// <summary>PhaseControllerの参照から非アクティブのRootも探します。</summary>
    private void FindRuntimePhaseRoot()
    {
        BossPhaseController[] controllers = FindObjectsByType<BossPhaseController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (BossPhaseController controller in controllers)
        {
            if (controller == null || !controller.gameObject.scene.IsValid()) continue;
            SerializedProperty definitions = new SerializedObject(controller).FindProperty("m_phaseDefinitions");
            if (definitions == null || !definitions.isArray) continue;
            for (int index = 0; index < definitions.arraySize; index++)
            {
                SerializedProperty definition = definitions.GetArrayElementAtIndex(index);
                SerializedProperty id = definition.FindPropertyRelative("m_phaseID");
                SerializedProperty root = definition.FindPropertyRelative("m_phaseRoot");
                if (id == null || root == null || id.enumValueIndex != (int)m_phase ||
                    root.objectReferenceValue is not GameObject phaseRoot || !phaseRoot.scene.IsValid()) continue;
                m_phaseController = controller;
                m_bossController = controller.GetComponent<BossController>();
                m_runtimeRoot = phaseRoot;
                return;
            }
        }

        string expectedName = $"Phase{(int)m_phase + 1}_Root";
        foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (candidate.name != expectedName || !candidate.gameObject.scene.IsValid()) continue;
            m_runtimeRoot = candidate.gameObject;
            m_phaseController = candidate.GetComponentInParent<BossPhaseController>(true);
            m_bossController = candidate.GetComponentInParent<BossController>(true);
            return;
        }
    }

    /// <summary>フェーズ選択、項目選択、実行中の値を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("Boss 実行時データ",
            "フェーズを選択 → 左で項目を選択 → Play中の値を右で確認",
            CharacterDebugLiveGui.ATTACK_COLOR);
        using (new EditorGUILayout.HorizontalScope())
        {
            bool visible = EditorGUILayout.ToggleLeft("数値を表示", BossDebugLivePreferences.Visible,
                GUILayout.Width(100));
            if (visible != BossDebugLivePreferences.Visible) BossDebugLivePreferences.Visible = visible;
            BossPhaseID selectedPhase = (BossPhaseID)EditorGUILayout.EnumPopup("フェーズ", m_phase);
            if (selectedPhase != m_phase) SetPhase(selectedPhase);
            if (GUILayout.Button("再取得", GUILayout.Width(65))) RefreshSources();
        }
        GameObject selectedPrefab = (GameObject)EditorGUILayout.ObjectField("確認するPrefab", m_prefab,
            typeof(GameObject), false);
        if (selectedPrefab != m_prefab)
        {
            m_prefab = selectedPrefab;
            RefreshSources();
        }
        string status = !EditorApplication.isPlaying ? "Play開始待ち" :
            m_runtimeRoot == null ? "フェーズRootを探しています" :
            m_runtimeRoot.activeInHierarchy ? "更新中: " + m_runtimeRoot.name : "非アクティブ: " + m_runtimeRoot.name;
        CharacterDebugLiveGui.DrawStatus(status,
            EditorApplication.isPlaying && m_runtimeRoot != null && m_runtimeRoot.activeInHierarchy,
            EditorApplication.isPlaying && (m_runtimeRoot == null || !m_runtimeRoot.activeInHierarchy));

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(Mathf.Min(330f, position.width * 0.44f))))
            {
                EditorGUILayout.LabelField("① 見たい項目を選ぶ", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("チェックした項目が右側に表示されます。弱点部位のHPや攻撃判定の数値も選べます。", MessageType.None);
                m_search = EditorGUILayout.TextField("項目を探す", m_search);
                if (GUILayout.Button("選択を初期状態に戻す", GUILayout.Width(155)))
                    BossDebugLivePreferences.ResetItems();
                m_pickerScroll = EditorGUILayout.BeginScrollView(m_pickerScroll);
                DrawMetricChoices();
                DrawCustomGroup($"Boss P{(int)m_phase + 1}のScript", ref m_showBossChoices);
                DrawCustomGroup("参照ScriptableData", ref m_showAssetChoices);
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("② 現在の値を確認する", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("「—」は参照先がない、または初期化前の値です。", EditorStyles.wordWrappedMiniLabel);
                m_valuesScroll = EditorGUILayout.BeginScrollView(m_valuesScroll);
                DrawLiveValues();
                EditorGUILayout.EndScrollView();
            }
        }
    }

    /// <summary>よく使うBoss指標を選択できるようにします。</summary>
    private void DrawMetricChoices()
    {
        DrawMetricChoiceGroup("フェーズ・状態", CharacterDebugLiveGui.STATE_COLOR, STATE_METRICS);
        DrawMetricChoiceGroup("移動・速度", CharacterDebugLiveGui.MOVE_COLOR, MOVE_METRICS);
        DrawMetricChoiceGroup("弱点部位", CharacterDebugLiveGui.HEALTH_COLOR, WEAK_POINT_METRICS);
        DrawMetricChoiceGroup("攻撃", CharacterDebugLiveGui.ATTACK_COLOR, ATTACK_METRICS);
    }

    /// <summary>主要指標の選択欄を用途ごとにまとめます。</summary>
    private void DrawMetricChoiceGroup(string title, Color color, BossDebugLivePreferences.Metric[] metrics)
    {
        bool hasMatch = false;
        foreach (BossDebugLivePreferences.Metric metric in metrics)
            if (Matches(BossDebugLivePreferences.GetLabel(metric))) hasMatch = true;
        if (!hasMatch) return;
        CharacterDebugLiveGui.DrawSection(title, color);
        foreach (BossDebugLivePreferences.Metric metric in metrics)
        {
            string label = BossDebugLivePreferences.GetLabel(metric);
            if (!Matches(label)) continue;
            bool enabled = BossDebugLivePreferences.IsEnabled(metric);
            bool selected = EditorGUILayout.ToggleLeft(
                new GUIContent(label, BossDebugLivePreferences.GetDescription(metric)), enabled);
            if (selected != enabled) BossDebugLivePreferences.SetEnabled(metric, selected);
        }
    }

    /// <summary>Boss Scriptと参照アセットの数値を選択できるようにします。</summary>
    private void DrawCustomGroup(string group, ref bool expanded)
    {
        if (m_catalog == null) return;
        int count = 0;
        foreach (CharacterDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
            if (entry.Group == group) count++;
        string title = group == "参照ScriptableData" ? "参照データ内の数値" : "コンポーネント内の数値";
        expanded = CharacterDebugLiveGui.DrawFoldoutSection(expanded, $"{title}（{count}件）",
            CharacterDebugLiveGui.SOURCE_COLOR);
        if (!expanded && string.IsNullOrWhiteSpace(m_search)) return;
        string lastSource = null;
        foreach (CharacterDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
        {
            if (entry.Group != group ||
                (!Matches(entry.Label) && !Matches(entry.Source) && !Matches(entry.FieldPath))) continue;
            if (entry.Source != lastSource)
            {
                CharacterDebugLiveGui.DrawSource(entry.Source);
                lastSource = entry.Source;
            }
            bool enabled = BossDebugLivePreferences.IsCustomEnabled(entry.Id);
            bool selected = EditorGUILayout.ToggleLeft(new GUIContent(entry.Label, entry.FieldPath), enabled);
            if (selected != enabled) BossDebugLivePreferences.SetCustomEnabled(entry.Id, selected);
        }
    }

    /// <summary>選択したBossの実行時データを表示します。</summary>
    private void DrawLiveValues()
    {
        if (!BossDebugLivePreferences.Visible)
        {
            EditorGUILayout.HelpBox("表示OFFです。上のチェックをONにすると値を表示します。", MessageType.Info);
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("Playを開始すると値を更新します。左側ではPlay前にも項目を選べます。", MessageType.Info);
            return;
        }
        if (m_runtimeRoot == null)
        {
            EditorGUILayout.HelpBox("選択フェーズのRootをシーン内で探しています。", MessageType.Warning);
            return;
        }
        bool hasSelection = false;
        foreach (BossDebugLivePreferences.Metric metric in Enum.GetValues(typeof(BossDebugLivePreferences.Metric)))
            if (BossDebugLivePreferences.IsEnabled(metric)) hasSelection = true;
        foreach (CharacterDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
            if (BossDebugLivePreferences.IsCustomEnabled(entry.Id)) hasSelection = true;
        if (!hasSelection)
        {
            EditorGUILayout.HelpBox("左側で表示したい項目にチェックを入れてください。", MessageType.Info);
            return;
        }

        DrawMetricValueGroup("フェーズ・状態", CharacterDebugLiveGui.STATE_COLOR, STATE_METRICS);
        DrawMetricValueGroup("移動・速度", CharacterDebugLiveGui.MOVE_COLOR, MOVE_METRICS);
        DrawMetricValueGroup("弱点部位", CharacterDebugLiveGui.HEALTH_COLOR, WEAK_POINT_METRICS);
        DrawMetricValueGroup("攻撃", CharacterDebugLiveGui.ATTACK_COLOR, ATTACK_METRICS);

        string lastSource = null;
        foreach (CharacterDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
        {
            if (!BossDebugLivePreferences.IsCustomEnabled(entry.Id)) continue;
            if (entry.Source != lastSource)
            {
                CharacterDebugLiveGui.DrawSection(entry.Source, CharacterDebugLiveGui.SOURCE_COLOR);
                lastSource = entry.Source;
            }
            CharacterDebugLiveGui.DrawValue(entry.Label, entry.Read(), entry.FieldPath);
        }
    }

    /// <summary>選択済みの主要指標を色付きの区分に表示します。</summary>
    private void DrawMetricValueGroup(string title, Color color, BossDebugLivePreferences.Metric[] metrics)
    {
        bool hasSelected = false;
        foreach (BossDebugLivePreferences.Metric metric in metrics)
            if (BossDebugLivePreferences.IsEnabled(metric)) hasSelected = true;
        if (!hasSelected) return;
        CharacterDebugLiveGui.DrawSection(title, color);
        foreach (BossDebugLivePreferences.Metric metric in metrics)
            if (BossDebugLivePreferences.IsEnabled(metric))
            {
                if (metric == BossDebugLivePreferences.Metric.WEAK_POINT_HEALTH)
                {
                    DrawWeakPointHealthRows();
                    continue;
                }
                if (metric == BossDebugLivePreferences.Metric.WEAK_POINT_STATE)
                {
                    DrawWeakPointStateRows();
                    continue;
                }
                if (metric == BossDebugLivePreferences.Metric.ATTACK_DAMAGE)
                {
                    DrawAttackDamageRows();
                    continue;
                }
                CharacterDebugLiveGui.DrawValue(BossDebugLivePreferences.GetLabel(metric),
                    ReadMetric(metric), BossDebugLivePreferences.GetDescription(metric));
            }
    }

    /// <summary>弱点部位のHPを部位ごとに表示します。</summary>
    private void DrawWeakPointHealthRows()
    {
        if (m_parts == null || m_parts.Length == 0)
        {
            CharacterDebugLiveGui.DrawValue("弱点部位のHP", "部位なし");
            return;
        }
        foreach (BossBreakablePart part in m_parts)
        {
            if (part == null) continue;
            Health health = part.GetComponent<Health>();
            string value = health == null ? "HPなし" : health.IsInitialized
                ? $"{health.CurrentHealth} / {health.MaxHealth}"
                : $"未初期化（最大{health.MaxHealth}）";
            CharacterDebugLiveGui.DrawValue($"HP: {part.name}", value,
                BossDebugLivePreferences.GetDescription(BossDebugLivePreferences.Metric.WEAK_POINT_HEALTH));
        }
    }

    /// <summary>弱点部位の破壊状態を部位ごとに表示します。</summary>
    private void DrawWeakPointStateRows()
    {
        if (m_parts == null || m_parts.Length == 0)
        {
            CharacterDebugLiveGui.DrawValue("弱点部位の状態", "部位なし");
            return;
        }
        foreach (BossBreakablePart part in m_parts)
        {
            if (part == null) continue;
            string value = part.CurrentState switch
            {
                BossBreakablePartState.BROKEN => "破壊",
                BossBreakablePartState.DESTROYED => "消滅",
                _ => "通常"
            };
            CharacterDebugLiveGui.DrawValue($"状態: {part.name}", value);
        }
    }

    /// <summary>攻撃判定の現在ダメージを判定ごとに表示します。</summary>
    private void DrawAttackDamageRows()
    {
        if (m_hitboxes == null || m_hitboxes.Length == 0)
        {
            CharacterDebugLiveGui.DrawValue("攻撃判定ダメージ", "判定なし");
            return;
        }
        for (int index = 0; index < m_hitboxes.Length; index++)
        {
            AttackHitbox hitbox = m_hitboxes[index];
            if (hitbox == null) continue;
            CharacterDebugLiveGui.DrawValue($"攻撃判定 {index + 1}（{hitbox.name}）",
                $"{hitbox.CurrentDamage} ダメージ", BossDebugLivePreferences.GetDescription(BossDebugLivePreferences.Metric.ATTACK_DAMAGE));
        }
    }

    /// <summary>検索語との一致を確認します。</summary>
    private bool Matches(string value)
    {
        return string.IsNullOrWhiteSpace(m_search) ||
               value.IndexOf(m_search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>主要指標の現在値を各Bossコンポーネントから取得します。</summary>
    private string ReadMetric(BossDebugLivePreferences.Metric metric)
    {
        return metric switch
        {
            BossDebugLivePreferences.Metric.CURRENT_PHASE => m_phaseController != null
                ? GetPhaseText(m_phaseController.CurrentPhase) : "—",
            BossDebugLivePreferences.Metric.CURRENT_STATE => m_bossController != null &&
                m_bossController.StateMachine?.GetNowState() != null
                    ? GetStateText(m_bossController.StateMachine.GetNowState().GetType().Name) : "—",
            BossDebugLivePreferences.Metric.PHASE_ACTIVE => m_runtimeRoot.activeInHierarchy ? "有効" : "非アクティブ",
            BossDebugLivePreferences.Metric.TRANSITIONING => m_phaseController != null
                ? YesNo(m_phaseController.IsTransitioning) : "—",
            BossDebugLivePreferences.Metric.HORIZONTAL_SPEED => m_motor != null
                ? $"{m_motor.HorizontalSpeed:F2} m/s" : "—",
            BossDebugLivePreferences.Metric.MOVE_SPEED_LIMIT => m_motor != null
                ? $"{m_motor.MoveSpeed:F2} m/s" : "—",
            BossDebugLivePreferences.Metric.SPEED_RATE => m_motor != null && m_motor.MoveSpeed > 0f
                ? $"{m_motor.HorizontalSpeed / m_motor.MoveSpeed * 100f:F0} %" : "—",
            BossDebugLivePreferences.Metric.WORLD_POSITION =>
                $"{m_runtimeRoot.transform.position.x:F1}, {m_runtimeRoot.transform.position.y:F1}, {m_runtimeRoot.transform.position.z:F1}",
            _ => "—"
        };
    }

    /// <summary>フェーズIDを日本語で返します。</summary>
    private static string GetPhaseText(BossPhaseID phase) => $"フェーズ{(int)phase + 1}";

    /// <summary>状態名を日本語で返します。</summary>
    private static string GetStateText(string name)
    {
        if (name.Contains("Idle")) return "待機";
        if (name.Contains("MoveMissile")) return "移動・ミサイル攻撃";
        if (name.Contains("Walk") || name.Contains("Move")) return "移動";
        if (name.Contains("Turn")) return "旋回";
        if (name.Contains("Stomp")) return "踏みつけ";
        if (name.Contains("Missile")) return "ミサイル攻撃";
        if (name.Contains("HeatVent")) return "排熱";
        if (name.Contains("LegsCollapsing") || name.Contains("Collapsing")) return "崩壊";
        if (name.Contains("TailSlam")) return "尻尾叩きつけ";
        if (name.Contains("ChargingAttack")) return "突進攻撃";
        if (name.Contains("EnergyCannon")) return "エネルギー砲";
        if (name.Contains("DreadAttack")) return "ドレッド攻撃";
        if (name.Contains("Stunned")) return "スタン";
        return name;
    }

    /// <summary>真偽値を日本語で返します。</summary>
    private static string YesNo(bool value) => value ? "はい" : "いいえ";
}
