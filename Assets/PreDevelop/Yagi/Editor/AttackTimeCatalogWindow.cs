using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>PrefabとScriptableObjectから破壊までの攻撃時間を一覧表示します。</summary>
public sealed class AttackTimeCatalogWindow : EditorWindow
{
    private const string CATALOG_PATH = "Assets/PreDevelop/Yagi/AttackTimeCatalog.asset";
    private static readonly string[] DEFAULT_PLAYERS =
    {
        "Assets/Develop/Program/Prefabs/InGame/Actor/PlayerRoot.prefab"
    };
    private static readonly string[] DEFAULT_BOSSES =
    {
        "Assets/Develop/Program/Prefabs/InGame/Actor/Boss/S1/P1/Phase1_Root.prefab",
        "Assets/Develop/Program/Prefabs/InGame/Actor/Boss/S1/P2/Phase2_Root.prefab",
        "Assets/Develop/Program/Prefabs/InGame/Actor/Boss/S1/P3/Phase3_Root.prefab"
    };
    private static readonly string[] DEFAULT_INTERACT_OBJECTS =
    {
        "Assets/Develop/Program/Prefabs/InGame/Tutorial/AttackReactiveINteractObject.prefab",
        "Assets/Develop/Program/Prefabs/InGame/Tutorial/AttackReactiveINteractObject Can.prefab"
    };

    private AttackTimeCatalog m_catalog;
    private Vector2 m_scroll;
    private string m_search = string.Empty;
    private readonly List<TargetRow> m_targets = new();

    private sealed class TargetRow
    {
        public string Label;
        public bool IsBoss;
        public int Hp;
        public float Multiplier;
        public bool NormalAllowed;
        public Object Prefab;
        public Object Part;
        public Object Parameter;
        public Object HurtboxParameter;
        public string Warning;
    }

    /// <summary>メニューから一覧を開きます。</summary>
    [MenuItem("Tools/Yagi/攻撃時間一覧")]
    public static void Open()
    {
        GetWindow<AttackTimeCatalogWindow>("攻撃時間一覧").Show();
    }

    /// <summary>設定を読み込み、一覧を更新します。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(700f, 400f);
        m_catalog = AssetDatabase.LoadAssetAtPath<AttackTimeCatalog>(CATALOG_PATH);
        if (m_catalog == null) m_catalog = CreateCatalog();
        Refresh();
    }

    /// <summary>データ変更時に最新の値へ更新します。</summary>
    private void OnFocus() => Refresh();

    /// <summary>Prefab登録欄と計算結果を描画します。</summary>
    private void OnGUI()
    {
        if (m_catalog == null) return;
        CharacterDebugLiveGui.DrawHeader("攻撃時間一覧",
            "Playerの攻撃で対象を壊すまでに必要な攻撃時間", CharacterDebugLiveGui.ATTACK_COLOR);
        EditorGUILayout.HelpBox("表示する秒数は、全弾命中・一定の攻撃レートで、必要な命中回数を攻撃し続けた場合の合計です。複数回の攻撃でもダメージは蓄積すると仮定します。移動・再攻撃の待ち・チャージ待ちの時間は含みません。", MessageType.Info);
        EditorGUILayout.LabelField("青いリンクを押すと、計算に使ったPrefabや設定を選択できます。", EditorStyles.wordWrappedMiniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("対象Prefabを登録・編集", GUILayout.Width(175))) Selection.activeObject = m_catalog;
            if (GUILayout.Button("再計算", GUILayout.Width(90))) Refresh();
        }
        m_search = EditorGUILayout.TextField("対象を探す", m_search);
        int bossCount = m_targets.FindAll(row => row.IsBoss).Count;
        CharacterDebugLiveGui.DrawStatus(
            $"対象: Boss弱点部位 {bossCount}件 / InteractObject {m_targets.Count - bossCount}件",
            true, false);
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        foreach (GameObject player in m_catalog.Players)
        {
            if (player == null) continue;
            DrawPlayer(player);
        }
        EditorGUILayout.EndScrollView();
    }

    /// <summary>Playerごとに全状態と全対象を表示します。</summary>
    private void DrawPlayer(GameObject player)
    {
        EditorGUILayout.Space(12);
        CharacterDebugLiveGui.DrawSection("攻撃するPlayer", CharacterDebugLiveGui.STATE_COLOR);
        DrawObjectLink("Player Prefabを開く", player);
        PlayerAttackController controller = player.GetComponentInChildren<PlayerAttackController>(true);
        PlayerRootController rootController = player.GetComponentInChildren<PlayerRootController>(true);
        if (controller == null || rootController == null)
        {
            EditorGUILayout.HelpBox("PlayerAttackController または PlayerRootController がありません。", MessageType.Warning);
            return;
        }

        Object controllerAsset = GetReference(controller, "m_parameterAsset");
        Object rootAssetObject = GetReference(rootController, "m_parameterAsset");
        PlayerRootControllerParameterAsset rootAsset = rootAssetObject as PlayerRootControllerParameterAsset;
        Object boostAssetObject = rootAsset != null && rootAsset.BoostChargingParameterAsset != null ?
            rootAsset.BoostChargingParameterAsset : GetReference(rootController, "m_boostChargingParameterAsset");
        PlayerAttackControllerParameterAsset controllerAssetTyped = controllerAsset as PlayerAttackControllerParameterAsset;
        PlayerBoostChargingParameterAsset boostAsset = boostAssetObject as PlayerBoostChargingParameterAsset;
        CharacterDebugLiveGui.DrawSection("計算に使う設定", CharacterDebugLiveGui.CHARGE_COLOR);
        DrawObjectLink("攻撃レート設定を開く", controllerAsset);
        DrawObjectLink("ブーストランク設定を開く", boostAssetObject);
        if (boostAsset == null)
        {
            EditorGUILayout.HelpBox("ブーストランク設定を取得できません。", MessageType.Warning);
            return;
        }

        AttackHitbox[] hitboxes = player.GetComponentsInChildren<AttackHitbox>(true);
        if (hitboxes.Length == 0)
        {
            EditorGUILayout.HelpBox("攻撃Hitboxがありません。", MessageType.Warning);
            return;
        }
        int damage = 0;
        foreach (AttackHitbox hitbox in hitboxes)
            damage = Mathf.Max(damage, ReadInt(hitbox, "m_defaultDamage", 0));
        if (damage <= 0)
        {
            EditorGUILayout.HelpBox("攻撃ダメージが0です。", MessageType.Warning);
            return;
        }
        DrawObjectLink("攻撃判定を開く", hitboxes[0]);
        CharacterDebugLiveGui.DrawValue("基準ダメージ", $"{damage} / 回",
            "複数の攻撃判定がある場合は、設定されたダメージの最大値で計算します。");
        EditorGUILayout.LabelField("複数の攻撃判定がある場合、設定ダメージの最大値を使用します。", EditorStyles.wordWrappedMiniLabel);

        DrawTargetGroup("Bossの弱点部位", true, CharacterDebugLiveGui.HEALTH_COLOR,
            damage, boostAsset, controllerAssetTyped, controller);
        DrawTargetGroup("InteractObject", false, CharacterDebugLiveGui.MOVE_COLOR,
            damage, boostAsset, controllerAssetTyped, controller);
    }

    /// <summary>対象の種類ごとに破壊時間をまとめます。</summary>
    private void DrawTargetGroup(string title, bool isBoss, Color color, int damage,
        PlayerBoostChargingParameterAsset boostAsset, PlayerAttackControllerParameterAsset controllerAssetTyped,
        PlayerAttackController controller)
    {
        int count = 0;
        foreach (TargetRow row in m_targets)
            if (row.IsBoss == isBoss && MatchesSearch(row.Label)) count++;
        CharacterDebugLiveGui.DrawSection($"{title}（{count}件）", color);
        if (count == 0)
        {
            EditorGUILayout.LabelField("表示する対象がありません。登録内容か検索語を確認してください。", EditorStyles.wordWrappedMiniLabel);
            return;
        }
        foreach (TargetRow row in m_targets)
        {
            if (row.IsBoss != isBoss || !MatchesSearch(row.Label)) continue;
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField(row.Label, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawSmallLink("Prefab", row.Prefab);
                DrawSmallLink("部位", row.Part);
                DrawSmallLink("HP設定", row.Parameter);
                if (row.HurtboxParameter != null) DrawSmallLink("倍率設定", row.HurtboxParameter);
            }
            EditorGUILayout.LabelField($"必要ダメージ: {row.Hp}　被ダメージ倍率: ×{row.Multiplier:0.##}" +
                (row.NormalAllowed ? "" : "　通常攻撃は対象外"), EditorStyles.wordWrappedLabel);
            if (!string.IsNullOrEmpty(row.Warning))
                EditorGUILayout.HelpBox(row.Warning, MessageType.Warning);
            else
            {
                EditorGUILayout.LabelField("必要な攻撃時間", EditorStyles.boldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawTime("通常", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.NONE), false,
                        CharacterDebugLiveGui.STATE_COLOR);
                    DrawTime("ブースト1", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_1), true,
                        CharacterDebugLiveGui.CHARGE_COLOR);
                    DrawTime("ブースト2", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_2), true,
                        CharacterDebugLiveGui.CHARGE_COLOR);
                    DrawTime("ブースト3", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_3), true,
                        CharacterDebugLiveGui.CHARGE_COLOR);
                    DrawTime("空中", row, damage,
                        controllerAssetTyped != null ? controllerAssetTyped.BaseHitsPerSecond : controller.BaseHitsPerSecond,
                        false, CharacterDebugLiveGui.MOVE_COLOR);
                }
            }
            EditorGUILayout.EndVertical();
        }
    }

    /// <summary>状態別の秒数を表示します。</summary>
    private static void DrawTime(string state, TargetRow row, int damage, float hitsPerSecond,
        bool charged, Color color)
    {
        float seconds = CalculateSeconds(row.Hp, Mathf.RoundToInt(damage * row.Multiplier), hitsPerSecond);
        string result = !charged && !row.NormalAllowed ? "対象外" :
            float.IsNaN(seconds) ? "設定不足" : seconds.ToString("0.00") + "秒";
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.MinWidth(88f)))
        {
            Color previousColor = GUI.color;
            GUI.color = color;
            EditorGUILayout.LabelField(state, EditorStyles.boldLabel);
            GUI.color = previousColor;
            EditorGUILayout.LabelField(result, EditorStyles.boldLabel);
        }
    }

    /// <summary>検索語に合う対象だけを表示します。</summary>
    /// <returns>検索語が空、または名前が一致すればtrue。それ以外はfalse。</returns>
    private bool MatchesSearch(string label) => string.IsNullOrWhiteSpace(m_search) ||
        label.IndexOf(m_search, System.StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>必要な命中回数を一定ヒットレートで割り、攻撃時間を求めます。</summary>
    /// <returns>攻撃時間。設定が不正な場合はNaN。</returns>
    private static float CalculateSeconds(int hp, int damage, float hitsPerSecond)
    {
        if (hp <= 0 || damage <= 0 || hitsPerSecond <= 0f) return float.NaN;
        long requiredHits = ((long)hp + damage - 1) / damage;
        return requiredHits / hitsPerSecond;
    }

    /// <summary>登録Prefabから弱点部位とInteractObjectを収集します。</summary>
    private void Refresh()
    {
        m_targets.Clear();
        if (m_catalog == null) return;
        foreach (GameObject prefab in m_catalog.Bosses)
        {
            if (prefab == null) continue;
            foreach (BossBreakablePart part in prefab.GetComponentsInChildren<BossBreakablePart>(true))
            {
                Health health = part.GetComponent<Health>();
                if (health == null) continue;
                Object hpAsset = GetReference(health, "m_healthValueParameterAsset");
                int hp = hpAsset is HealthValueParameterAsset healthAsset ? healthAsset.HpValue :
                    ReadInt(health, "m_maxHealth", 0);
                Hurtbox hurtbox = FindHurtbox(prefab, part);
                Object hurtboxAsset = hurtbox != null ? GetReference(hurtbox, "m_parameterAsset") : null;
                float multiplier = hurtboxAsset is HurtboxParameterAsset parameter ? parameter.DamageMultiplier :
                    hurtbox != null ? ReadFloat(hurtbox, "m_damageMultiplier", 1f) : 1f;
                bool canDamage = hurtboxAsset is HurtboxParameterAsset setting ? setting.CanReceiveDamage :
                    hurtbox == null || ReadBool(hurtbox, "m_canReceiveDamage", true);
                m_targets.Add(new TargetRow
                {
                    Label = prefab.name + " / " + part.name,
                    IsBoss = true,
                    Hp = hp,
                    Multiplier = multiplier,
                    NormalAllowed = true,
                    Prefab = prefab,
                    Part = part,
                    Parameter = hpAsset,
                    HurtboxParameter = hurtboxAsset,
                    Warning = hurtbox == null ? "対応するHurtbox / Colliderが見つかりません。" :
                        !canDamage ? "このHurtboxはダメージ受付が無効です。" :
                        hp <= 0 ? "HPが未設定です。" : null
                });
            }
        }
        foreach (GameObject prefab in m_catalog.InteractObjects)
        {
            if (prefab == null) continue;
            foreach (AttackReactiveInteractObject part in prefab.GetComponentsInChildren<AttackReactiveInteractObject>(true))
                m_targets.Add(new TargetRow
                {
                    Label = prefab.name + " / " + part.name,
                    Hp = ReadInt(part, "m_requiredDamage", 0),
                    Multiplier = 1f,
                    NormalAllowed = ReadBool(part, "m_canBeLaunchedByNormalAttack", true),
                    Prefab = prefab,
                    Part = part,
                    Warning = part.GetComponent<Collider>() == null ? "Colliderがありません。" : null
                });
        }
        Repaint();
    }

    /// <summary>部位へのダメージを転送するHurtboxを検索します。</summary>
    private static Hurtbox FindHurtbox(GameObject prefab, BossBreakablePart part)
    {
        foreach (Hurtbox hurtbox in prefab.GetComponentsInChildren<Hurtbox>(true))
        {
            if (hurtbox.GetComponentInChildren<Collider>(true) == null) continue;
            if (GetReference(hurtbox, "m_damageReceiverComponent") == part) return hurtbox;
        }
        return null;
    }

    /// <summary>SerializedObjectの参照を取得します。</summary>
    private static Object GetReference(Object owner, string name) =>
        owner != null ? new SerializedObject(owner).FindProperty(name)?.objectReferenceValue : null;

    /// <summary>SerializedObjectの整数値を取得します。</summary>
    private static int ReadInt(Object owner, string name, int fallback) =>
        new SerializedObject(owner).FindProperty(name)?.intValue ?? fallback;

    /// <summary>SerializedObjectの小数値を取得します。</summary>
    private static float ReadFloat(Object owner, string name, float fallback) =>
        new SerializedObject(owner).FindProperty(name)?.floatValue ?? fallback;

    /// <summary>SerializedObjectの真偽値を取得します。</summary>
    private static bool ReadBool(Object owner, string name, bool fallback) =>
        new SerializedObject(owner).FindProperty(name)?.boolValue ?? fallback;

    /// <summary>対象を選択できるリンクを表示します。</summary>
    private static void DrawObjectLink(string label, Object target)
    {
        if (target == null) return;
        if (GUILayout.Button(label + ": " + target.name, EditorStyles.linkLabel))
            Selection.activeObject = target;
    }

    /// <summary>対象を選択できる小さなリンクを表示します。</summary>
    private static void DrawSmallLink(string label, Object target)
    {
        if (target != null && GUILayout.Button(label, EditorStyles.linkLabel, GUILayout.Width(62)))
            Selection.activeObject = target;
    }

    /// <summary>初期Prefabを登録した設定アセットを作ります。</summary>
    private static AttackTimeCatalog CreateCatalog()
    {
        var catalog = CreateInstance<AttackTimeCatalog>();
        var serialized = new SerializedObject(catalog);
        SetPrefabs(serialized.FindProperty("m_players"), DEFAULT_PLAYERS);
        SetPrefabs(serialized.FindProperty("m_bosses"), DEFAULT_BOSSES);
        SetPrefabs(serialized.FindProperty("m_interactObjects"), DEFAULT_INTERACT_OBJECTS);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(catalog, CATALOG_PATH);
        AssetDatabase.SaveAssets();
        return catalog;
    }

    /// <summary>Prefabのパス一覧を登録します。</summary>
    private static void SetPrefabs(SerializedProperty array, string[] paths)
    {
        array.arraySize = paths.Length;
        for (int index = 0; index < paths.Length; index++)
            array.GetArrayElementAtIndex(index).objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(paths[index]);
    }
}
