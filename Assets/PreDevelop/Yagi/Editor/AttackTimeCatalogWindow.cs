using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>PrefabとScriptableObjectから破壊までの攻撃時間を一覧表示します。</summary>
public sealed class AttackTimeCatalogWindow : EditorWindow
{
    private const string CATALOG_PATH = "Assets/PreDevelop/Yagi/AttackTimeCatalog.asset";
    private const float SPEED_DECAY_PER_SECOND = 8f;
    private const float SPEED_EPSILON = 0.01f;
    private const int MAX_SIMULATION_STEPS = 10000;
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
    private readonly List<TargetRow> m_targets = new();

    private sealed class TargetRow
    {
        public string Label;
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
        EditorGUILayout.LabelField("攻撃を当て続けた場合の到達時間", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("全弾命中を仮定した推定値です。初速はブーストランクの安定時最高速度、空中は通常移動設定の空中最高速度を使用します。R1～R3はチャージ残量が攻撃中維持される前提です。減速を反映し、速度切れ前に届かない場合は「到達不可」と表示します。", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("登録を編集", GUILayout.Width(110))) Selection.activeObject = m_catalog;
            if (GUILayout.Button("再計算", GUILayout.Width(90))) Refresh();
        }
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
        DrawObjectLink("Player", player);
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
        PlayerMovementParameterAsset movementAsset = rootAsset != null && rootAsset.MovementParameterAsset != null ?
            rootAsset.MovementParameterAsset :
            GetReference(rootController, "m_movementParameterAsset") as PlayerMovementParameterAsset;
        DrawObjectLink("攻撃レート設定", controllerAsset);
        DrawObjectLink("ブーストランク設定", boostAssetObject);
        DrawObjectLink("通常移動設定", movementAsset);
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
        DrawObjectLink("攻撃Hitbox（ダメージ/回）", hitboxes[0]);
        EditorGUILayout.LabelField($"基準ダメージ: {damage} / 回 （複数Hitboxは最大値で計算）");

        DrawHeader();
        foreach (TargetRow row in m_targets)
        {
            EditorGUILayout.BeginVertical("box");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(row.Label, EditorStyles.boldLabel);
                DrawSmallLink("Prefab", row.Prefab);
                DrawSmallLink("部位", row.Part);
                DrawSmallLink("HP設定", row.Parameter);
                if (row.HurtboxParameter != null) DrawSmallLink("倍率設定", row.HurtboxParameter);
            }
            EditorGUILayout.LabelField($"必要ダメージ {row.Hp} / 被ダメージ倍率 {row.Multiplier:0.##}" +
                (row.NormalAllowed ? "" : " / チャージ攻撃のみ"));
            if (!string.IsNullOrEmpty(row.Warning))
                EditorGUILayout.HelpBox(row.Warning, MessageType.Warning);
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawTime("通常", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.NONE),
                        boostAsset.GetRankSettings(PlayerBoostRank.NONE)?.StableBoostMaxSpeed ?? 0f, false);
                    DrawTime("R1", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_1),
                        boostAsset.GetRankSettings(PlayerBoostRank.RANK_1)?.StableBoostMaxSpeed ?? 0f, true);
                    DrawTime("R2", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_2),
                        boostAsset.GetRankSettings(PlayerBoostRank.RANK_2)?.StableBoostMaxSpeed ?? 0f, true);
                    DrawTime("R3", row, damage, boostAsset.GetHitsPerSecond(PlayerBoostRank.RANK_3),
                        boostAsset.GetRankSettings(PlayerBoostRank.RANK_3)?.StableBoostMaxSpeed ?? 0f, true);
                    DrawTime("空中", row, damage,
                        controllerAssetTyped != null ? controllerAssetTyped.BaseHitsPerSecond : controller.BaseHitsPerSecond,
                        movementAsset != null ? movementAsset.CreateAirMoveParameters().MaxMoveSpeed : 0f, false);
                }
            }
            EditorGUILayout.EndVertical();
        }
    }

    /// <summary>状態別の秒数を表示します。</summary>
    private static void DrawTime(string state, TargetRow row, int damage, float hitsPerSecond,
        float initialSpeed, bool charged)
    {
        float seconds = CalculateSeconds(row.Hp, Mathf.RoundToInt(damage * row.Multiplier),
            hitsPerSecond, initialSpeed);
        string result = !charged && !row.NormalAllowed ? "対象外" :
            float.IsInfinity(seconds) ? "到達不可" : seconds.ToString("0.00") + "秒";
        GUILayout.Label($"{state}: {result}", GUILayout.MinWidth(100));
    }

    /// <summary>初速から減速する連続攻撃を固定ステップで計算します。</summary>
    /// <returns>到達秒数。到達できない場合は正の無限大。</returns>
    private static float CalculateSeconds(int hp, int damage, float baseRate, float initialSpeed)
    {
        if (hp <= 0 || damage <= 0 || baseRate <= 0f || initialSpeed <= 0f) return float.PositiveInfinity;
        float step = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;
        float speed = initialSpeed;
        float timer = 0f;
        int remaining = hp;
        for (int index = 1; index <= MAX_SIMULATION_STEPS; index++)
        {
            speed = Mathf.Max(0f, speed - SPEED_DECAY_PER_SECOND * step);
            if (speed <= SPEED_EPSILON) break;
            float rate = baseRate * Mathf.Clamp01(speed / initialSpeed);
            float interval = 1f / Mathf.Max(rate, 0.0001f);
            timer += step;
            while (timer >= interval)
            {
                timer -= interval;
                remaining -= damage;
                if (remaining <= 0) return index * step;
            }
        }
        return float.PositiveInfinity;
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

    /// <summary>状態列の説明を表示します。</summary>
    private static void DrawHeader() =>
        EditorGUILayout.HelpBox("通常/R1/R2/R3 は地上攻撃、空中は空中攻撃。各セルは必要な累積命中時間です。", MessageType.None);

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
