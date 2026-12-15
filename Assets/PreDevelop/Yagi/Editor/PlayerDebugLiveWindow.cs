using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Playerの実行時データを別ウィンドウで継続表示します。</summary>
public sealed class PlayerDebugLiveWindow : EditorWindow
{
    private const string DEFAULT_PREFAB_PATH = "Assets/Develop/Program/Prefabs/InGame/Actor/PlayerRoot.prefab";
    private const double REPAINT_INTERVAL = 0.1d;
    private const double SOURCE_REFRESH_INTERVAL = 2d;

    private readonly PlayerDebugLiveSourceCatalog m_catalog = new();
    private GameObject m_prefab;
    private PlayerRootController m_runtimeRoot;
    private PlayerStatusProvider m_status;
    private PlayerStateMachineComponent m_stateMachine;
    private PlayerMotor m_motor;
    private PlayerAttackController m_attack;
    private PlayerDynamicParameterController m_dynamicParameters;
    private Health m_health;
    private AttackHitbox[] m_hitboxes;
    private string m_search = string.Empty;
    private bool m_showComponentChoices;
    private bool m_showAssetChoices;
    private Vector2 m_pickerScroll;
    private Vector2 m_valuesScroll;
    private double m_nextRepaint;
    private double m_nextSourceRefresh;

    /// <summary>Toolsメニューから独立ウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/Playerデバッグ表示/ウィンドウを開く")]
    public static void Open()
    {
        GetWindow<PlayerDebugLiveWindow>("Player実行時データ").Show();
    }

    /// <summary>以前の項目設定メニューからも同じウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/Playerデバッグ表示/表示項目を選ぶ")]
    public static void OpenSelection() => Open();

    /// <summary>以前のON/OFFメニューから更新を切り替えます。</summary>
    [MenuItem("Tools/Yagi/Playerデバッグ表示/表示を切り替える")]
    public static void Toggle()
    {
        PlayerDebugLivePreferences.Visible = !PlayerDebugLivePreferences.Visible;
        Open();
    }

    /// <summary>ON/OFFメニューのチェック状態を更新します。</summary>
    [MenuItem("Tools/Yagi/Playerデバッグ表示/表示を切り替える", true)]
    private static bool ValidateToggle()
    {
        Menu.SetChecked("Tools/Yagi/Playerデバッグ表示/表示を切り替える",
            PlayerDebugLivePreferences.Visible);
        return true;
    }

    /// <summary>PrefabとEditorイベントを初期化します。</summary>
    private void OnEnable()
    {
        m_prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DEFAULT_PREFAB_PATH);
        minSize = new Vector2(690f, 350f);
        EditorApplication.update += HandleEditorUpdate;
        EditorApplication.playModeStateChanged += HandlePlayModeChange;
        RefreshSources();
    }

    /// <summary>Editorイベントを解除します。</summary>
    private void OnDisable()
    {
        EditorApplication.update -= HandleEditorUpdate;
        EditorApplication.playModeStateChanged -= HandlePlayModeChange;
    }

    /// <summary>プレイ中に数値を更新し、追加されたPlayerも検出します。</summary>
    private void HandleEditorUpdate()
    {
        if (!EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (now >= m_nextSourceRefresh)
        {
            m_nextSourceRefresh = now + SOURCE_REFRESH_INTERVAL;
            RefreshSources();
        }
        if (PlayerDebugLivePreferences.Visible && now >= m_nextRepaint)
        {
            m_nextRepaint = now + REPAINT_INTERVAL;
            Repaint();
        }
    }

    /// <summary>プレイモード切替後に参照先を再収集します。</summary>
    private void HandlePlayModeChange(PlayModeStateChange state)
    {
        EditorApplication.delayCall += RefreshSources;
    }

    /// <summary>現在のPlayerまたはPrefabから選択候補を作り直します。</summary>
    private void RefreshSources()
    {
        m_runtimeRoot = EditorApplication.isPlaying
            ? FindFirstObjectByType<PlayerRootController>() : null;
        GameObject source = m_runtimeRoot != null ? m_runtimeRoot.gameObject : m_prefab;
        m_catalog.Rebuild(source);
        m_status = m_runtimeRoot != null ? m_runtimeRoot.GetComponentInChildren<PlayerStatusProvider>(true) : null;
        m_stateMachine = m_runtimeRoot != null ? m_runtimeRoot.GetComponentInChildren<PlayerStateMachineComponent>(true) : null;
        m_motor = m_runtimeRoot != null ? m_runtimeRoot.GetComponentInChildren<PlayerMotor>(true) : null;
        m_attack = m_runtimeRoot != null ? m_runtimeRoot.GetComponentInChildren<PlayerAttackController>(true) : null;
        m_dynamicParameters = m_runtimeRoot != null
            ? m_runtimeRoot.GetComponentInChildren<PlayerDynamicParameterController>(true) : null;
        m_health = m_runtimeRoot != null ? m_runtimeRoot.GetComponent<Health>() : null;
        m_hitboxes = m_runtimeRoot != null ? m_runtimeRoot.GetComponentsInChildren<AttackHitbox>(true) : null;
        Repaint();
    }

    /// <summary>設定の選択欄と実行時の値を描画します。</summary>
    private void OnGUI()
    {
        EditorGUILayout.LabelField("Player実行時データ", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            bool visible = EditorGUILayout.ToggleLeft("表示 ON / OFF", PlayerDebugLivePreferences.Visible,
                GUILayout.Width(125));
            if (visible != PlayerDebugLivePreferences.Visible)
                PlayerDebugLivePreferences.Visible = visible;
            GameObject selected = (GameObject)EditorGUILayout.ObjectField("選択候補のPrefab", m_prefab,
                typeof(GameObject), false);
            if (selected != m_prefab)
            {
                m_prefab = selected;
                RefreshSources();
            }
            if (GUILayout.Button("再取得", GUILayout.Width(65))) RefreshSources();
        }

        string statusText = !EditorApplication.isPlaying ? "Play開始待ち" :
            m_runtimeRoot == null ? "Playerを探しています" : "更新中: " + m_runtimeRoot.name;
        EditorGUILayout.LabelField(statusText, EditorStyles.miniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(Mathf.Min(330f, position.width * 0.44f))))
            {
                EditorGUILayout.LabelField("表示する数値を選ぶ", EditorStyles.boldLabel);
                m_search = EditorGUILayout.TextField("検索", m_search);
                if (GUILayout.Button("初期項目に戻す", GUILayout.Width(115)))
                    PlayerDebugLivePreferences.ResetItems();
                m_pickerScroll = EditorGUILayout.BeginScrollView(m_pickerScroll);
                DrawMetricChoices();
                DrawCustomChoices();
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("現在の値", EditorStyles.boldLabel);
                m_valuesScroll = EditorGUILayout.BeginScrollView(m_valuesScroll);
                DrawLiveValues();
                EditorGUILayout.EndScrollView();
            }
        }
    }

    /// <summary>ゲームで意味のある計算済み指標を選択できるようにします。</summary>
    private void DrawMetricChoices()
    {
        EditorGUILayout.LabelField("よく使う指標", EditorStyles.boldLabel);
        foreach (PlayerDebugMetric metric in Enum.GetValues(typeof(PlayerDebugMetric)))
        {
            string label = PlayerDebugLivePreferences.GetLabel(metric);
            if (!Matches(label)) continue;
            bool enabled = PlayerDebugLivePreferences.IsEnabled(metric);
            bool selected = EditorGUILayout.ToggleLeft(label, enabled);
            if (selected != enabled) PlayerDebugLivePreferences.SetEnabled(metric, selected);
        }
    }

    /// <summary>PlayerのScriptとScriptableDataから見つけた数値を選択できるようにします。</summary>
    private void DrawCustomChoices()
    {
        DrawCustomGroup("PlayerのScript", ref m_showComponentChoices);
        DrawCustomGroup("参照ScriptableData", ref m_showAssetChoices);
    }

    /// <summary>出所ごとに数値候補を折りたたんで表示します。</summary>
    private void DrawCustomGroup(string group, ref bool expanded)
    {
        int count = 0;
        foreach (PlayerDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
            if (entry.Group == group) count++;
        EditorGUILayout.Space(9);
        expanded = EditorGUILayout.Foldout(expanded, $"{group}（{count}件）", true);
        if (!expanded && string.IsNullOrWhiteSpace(m_search)) return;
        string lastSource = null;
        foreach (PlayerDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
        {
            if (entry.Group != group) continue;
            if (!Matches(entry.Label) && !Matches(entry.Source) && !Matches(entry.FieldPath)) continue;
            if (entry.Source != lastSource)
            {
                EditorGUILayout.LabelField(entry.Source, EditorStyles.miniBoldLabel);
                lastSource = entry.Source;
            }
            bool enabled = PlayerDebugLivePreferences.IsCustomEnabled(entry.Id);
            bool selected = EditorGUILayout.ToggleLeft(new GUIContent(entry.Label, entry.FieldPath), enabled);
            if (selected != enabled) PlayerDebugLivePreferences.SetCustomEnabled(entry.Id, selected);
        }
    }

    /// <summary>選択済みの指標と数値を実行時の値として表示します。</summary>
    private void DrawLiveValues()
    {
        if (!PlayerDebugLivePreferences.Visible)
        {
            EditorGUILayout.HelpBox("表示OFFです。上のチェックをONにすると値を表示します。", MessageType.Info);
            return;
        }
        if (!EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("Playを開始すると、ここに実行時の値を表示します。左側の項目選択はPlay前にもできます。", MessageType.Info);
            return;
        }
        if (m_runtimeRoot == null)
        {
            EditorGUILayout.HelpBox("シーン内のPlayerRootControllerを探しています。", MessageType.Warning);
            return;
        }

        EditorGUILayout.LabelField("よく使う指標", EditorStyles.boldLabel);
        foreach (PlayerDebugMetric metric in Enum.GetValues(typeof(PlayerDebugMetric)))
        {
            if (!PlayerDebugLivePreferences.IsEnabled(metric)) continue;
            DrawValue(PlayerDebugLivePreferences.GetLabel(metric), ReadMetric(metric), null);
        }

        string lastSource = null;
        foreach (PlayerDebugLiveSourceCatalog.NumericEntry entry in m_catalog.Entries)
        {
            if (!PlayerDebugLivePreferences.IsCustomEnabled(entry.Id)) continue;
            if (entry.Source != lastSource)
            {
                EditorGUILayout.Space(7);
                EditorGUILayout.LabelField(entry.Source, EditorStyles.boldLabel);
                lastSource = entry.Source;
            }
            DrawValue(entry.Label, entry.Read(), entry.FieldPath);
        }
    }

    /// <summary>日本語名と現在値を左右に並べて描画します。</summary>
    private static void DrawValue(string label, string value, string tooltip)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(new GUIContent(label, tooltip), GUILayout.MinWidth(155f));
            GUILayout.Label(value, EditorStyles.boldLabel, GUILayout.MinWidth(95f));
        }
    }

    /// <summary>検索語に一致する項目だけを表示します。</summary>
    private bool Matches(string text)
    {
        return string.IsNullOrWhiteSpace(m_search) ||
               text.IndexOf(m_search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>既定の指標を各Playerコンポーネントの現在値から計算します。</summary>
    private string ReadMetric(PlayerDebugMetric metric)
    {
        bool hasStatus = m_status != null && m_status.IsInitialized;
        PlayerStatusSnapshot status = hasStatus ? m_status.CurrentStatus : default;
        VGaugePlaceModel gauge = m_stateMachine != null ? m_stateMachine.VGaugePlaceModel : null;
        PlayerBoostRank rank = m_stateMachine != null ? m_stateMachine.CurrentBoostRank : PlayerBoostRank.NONE;
        PlayerBoostChargingParameterAsset boost = gauge != null ? gauge.BoostRankParameters : null;
        PlayerBoostChargingParameterAsset.RankSettings current = boost != null ? boost.GetRankSettings(rank) : null;
        PlayerBoostChargingParameterAsset.RankSettings baseline = boost != null
            ? boost.GetRankSettings(PlayerBoostRank.NONE) : null;
        return metric switch
        {
            PlayerDebugMetric.STATE => hasStatus ? GetStateText(status.Conditions) : "初期化待ち",
            PlayerDebugMetric.GROUND_STATE => hasStatus
                ? (status.HasCondition(PlayerConditionFlags.GROUNDED) ? "接地" : "空中") : "—",
            PlayerDebugMetric.HORIZONTAL_SPEED => hasStatus ? $"{status.HorizontalSpeed:F2} m/s" : "—",
            PlayerDebugMetric.VERTICAL_SPEED => hasStatus ? $"{status.VerticalSpeed:+0.00;-0.00;0.00} m/s" : "—",
            PlayerDebugMetric.TOTAL_SPEED => hasStatus ? $"{status.Velocity.magnitude:F2} m/s" : "—",
            PlayerDebugMetric.MAX_MOVE_SPEED => m_motor != null ? $"{m_motor.MaxMoveSpeed:F2} m/s" : "—",
            PlayerDebugMetric.SPEED_TO_LIMIT_RATE => hasStatus && m_motor != null && m_motor.MaxMoveSpeed > 0f
                ? $"{status.HorizontalSpeed / m_motor.MaxMoveSpeed * 100f:F0} %" : "—",
            PlayerDebugMetric.BRAKING => m_motor != null ? YesNo(m_motor.IsBraking) : "—",
            PlayerDebugMetric.CHARGE_RATE => gauge != null ? $"{gauge.ChargingRate * 100f:F1} %" : "—",
            PlayerDebugMetric.BOOST_REMAINING_RATE => gauge != null
                ? $"{gauge.SuspendedBoostGaugeRate * 100f:F1} %" : "—",
            PlayerDebugMetric.CHARGE_MOVE_SPEED_MULTIPLIER => boost != null
                ? $"×{boost.ChargeMoveSpeedRate:F2}" : "—",
            PlayerDebugMetric.BOOST_RANK => GetRankText(rank),
            PlayerDebugMetric.RANK_INITIAL_SPEED => current != null ? $"{current.InitialBoostMaxSpeed:F2} m/s" : "—",
            PlayerDebugMetric.RANK_STABLE_SPEED => current != null ? $"{current.StableBoostMaxSpeed:F2} m/s" : "—",
            PlayerDebugMetric.RANK_SPEED_MULTIPLIER => current != null && baseline != null &&
                baseline.StableBoostMaxSpeed > 0f
                    ? $"×{current.StableBoostMaxSpeed / baseline.StableBoostMaxSpeed:F2}（ランク0比）" : "—",
            PlayerDebugMetric.RANK_ATTACK_RATE => boost != null ? $"{boost.GetHitsPerSecond(rank):F1} Hit/秒" : "—",
            PlayerDebugMetric.RANK_ATTACK_MULTIPLIER => boost != null && boost.GetHitsPerSecond(PlayerBoostRank.NONE) > 0f
                ? $"×{boost.GetHitsPerSecond(rank) / boost.GetHitsPerSecond(PlayerBoostRank.NONE):F2}（ランク0比）" : "—",
            PlayerDebugMetric.ATTACK_HIT_RATE => m_attack != null
                ? $"{m_attack.GetHitsPerSecond(gauge != null ? Mathf.Max(gauge.SuspendedBoostGaugeRate, gauge.ChargingRate) : 0f):F1} Hit/秒"
                : "—",
            PlayerDebugMetric.ATTACK_DAMAGE => GetDamageText(),
            PlayerDebugMetric.HEALTH => m_health != null && m_health.IsInitialized
                ? $"{m_health.CurrentHealth} / {m_health.MaxHealth}" : "—",
            PlayerDebugMetric.INVINCIBLE => m_stateMachine != null ? YesNo(m_stateMachine.IsInvincible) : "—",
            PlayerDebugMetric.GROUND_SLOPE => hasStatus ? $"{status.GroundSlopeAngle:F1} °" : "—",
            PlayerDebugMetric.POSITION => $"{m_runtimeRoot.transform.position.x:F1}, {m_runtimeRoot.transform.position.y:F1}, {m_runtimeRoot.transform.position.z:F1}",
            PlayerDebugMetric.INPUT_DEVICE => m_dynamicParameters != null
                ? GetInputDeviceText(m_dynamicParameters.CurrentInputDevice) : "—",
            PlayerDebugMetric.CAMERA_SENSITIVITY => m_dynamicParameters != null
                ? $"{m_dynamicParameters.CameraSensitivity:F2}" : "—",
            _ => "—"
        };
    }

    /// <summary>各攻撃判定の現在ダメージを列挙します。</summary>
    private string GetDamageText()
    {
        if (m_hitboxes == null || m_hitboxes.Length == 0) return "攻撃判定なし";
        List<string> values = new List<string>();
        foreach (AttackHitbox hitbox in m_hitboxes)
            if (hitbox != null) values.Add($"{hitbox.name}: {hitbox.CurrentDamage}");
        return values.Count > 0 ? string.Join(" / ", values) : "攻撃判定なし";
    }

    /// <summary>主要な状態フラグを日本語へ変換します。</summary>
    private static string GetStateText(PlayerConditionFlags flags)
    {
        if ((flags & PlayerConditionFlags.HIT_REACTION) != 0) return "被弾中";
        if ((flags & PlayerConditionFlags.CHARGE_ATTACKING) != 0) return "チャージ攻撃中";
        if ((flags & PlayerConditionFlags.ATTACKING) != 0) return "攻撃中";
        if ((flags & PlayerConditionFlags.BOOST_CHARGING) != 0) return "ブーストチャージ中";
        if ((flags & PlayerConditionFlags.BOOSTING) != 0) return "ブースト中";
        if ((flags & PlayerConditionFlags.GRINDING) != 0) return "レール走行中";
        if ((flags & PlayerConditionFlags.RAIL_JUMPING) != 0) return "レールジャンプ中";
        if ((flags & PlayerConditionFlags.JUMPING) != 0) return "ジャンプ中";
        if ((flags & PlayerConditionFlags.FALLING) != 0) return "落下中";
        if ((flags & PlayerConditionFlags.WALKING) != 0) return "歩行中";
        return "待機中";
    }

    /// <summary>ブーストランクを日本語へ変換します。</summary>
    private static string GetRankText(PlayerBoostRank rank)
    {
        return rank switch
        {
            PlayerBoostRank.RANK_1 => "ランク1",
            PlayerBoostRank.RANK_2 => "ランク2",
            PlayerBoostRank.RANK_3 => "ランク3",
            _ => "ランクなし"
        };
    }

    /// <summary>真偽値を短い日本語にします。</summary>
    private static string YesNo(bool value) => value ? "はい" : "いいえ";

    /// <summary>入力デバイスを日本語へ変換します。</summary>
    private static string GetInputDeviceText(string device)
    {
        return device switch
        {
            "MOUSE" => "マウス",
            "CONTROLLER" => "コントローラー",
            _ => device
        };
    }
}
