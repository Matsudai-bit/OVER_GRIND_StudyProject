using UnityEditor;
using UnityEngine;

/// <summary>Playerのブースト設定からチャージ時間とランク別性能を一覧表示します。</summary>
public sealed class BoostTuningTableWindow : EditorWindow
{
    private const string DEFAULT_ASSET_PATH =
        "Assets/Develop/Paramater/InGame/Player/Boost/PlayerBoostChargingParameterAsset.asset";
    private const float DEFAULT_START_SPEED_MPS = 12f;
    private static readonly PlayerBoostRank[] BOOST_RANKS =
        { PlayerBoostRank.RANK_1, PlayerBoostRank.RANK_2, PlayerBoostRank.RANK_3 };
    private static readonly Color[] RANK_COLORS =
    {
        CharacterDebugLiveGui.STATE_COLOR,
        CharacterDebugLiveGui.CHARGE_COLOR,
        CharacterDebugLiveGui.ATTACK_COLOR
    };

    private PlayerBoostChargingParameterAsset m_parameterAsset;
    private float m_startSpeed = DEFAULT_START_SPEED_MPS;
    private float m_carriedChargeRate;
    private Vector2 m_scroll;

    /// <summary>Toolsメニューからブースト調整表を開きます。</summary>
    [MenuItem("Tools/Yagi/ブースト調整表")]
    public static void Open()
    {
        GetWindow<BoostTuningTableWindow>("ブースト調整表").Show();
    }

    /// <summary>標準のブースト設定を読み込みます。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(760f, 540f);
        if (m_parameterAsset == null)
            m_parameterAsset = AssetDatabase.LoadAssetAtPath<PlayerBoostChargingParameterAsset>(DEFAULT_ASSET_PATH);
    }

    /// <summary>設定の選択欄、入力条件、比較結果を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("ブースト調整表",
            "設定を選択 → 開始条件を入力 → チャージ時間とランク別性能を比較",
            CharacterDebugLiveGui.CHARGE_COLOR);
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        DrawAssetSelection();
        if (m_parameterAsset == null)
        {
            EditorGUILayout.HelpBox("ブースト設定データを選択してください。", MessageType.Warning);
            EditorGUILayout.EndScrollView();
            return;
        }

        DrawScenarioInputs();
        DrawChargeSummary();
        DrawChargeTimeTable();
        DrawRankPerformanceTable();
        EditorGUILayout.EndScrollView();
    }

    /// <summary>計算元のScriptableDataを選択・確認できるようにします。</summary>
    private void DrawAssetSelection()
    {
        CharacterDebugLiveGui.DrawSection("① 計算元の設定を選ぶ", CharacterDebugLiveGui.STATE_COLOR);
        m_parameterAsset = (PlayerBoostChargingParameterAsset)EditorGUILayout.ObjectField(
            "ブースト設定データ", m_parameterAsset, typeof(PlayerBoostChargingParameterAsset), false);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (m_parameterAsset != null && GUILayout.Button("Inspectorで設定を開く", GUILayout.Width(170f)))
            {
                Selection.activeObject = m_parameterAsset;
                EditorGUIUtility.PingObject(m_parameterAsset);
            }
            if (GUILayout.Button("標準設定に戻す", GUILayout.Width(130f)))
                m_parameterAsset = AssetDatabase.LoadAssetAtPath<PlayerBoostChargingParameterAsset>(DEFAULT_ASSET_PATH);
        }
    }

    /// <summary>速度と持ち越しチャージ率を入力します。</summary>
    private void DrawScenarioInputs()
    {
        CharacterDebugLiveGui.DrawSection("② チャージ開始時の条件", CharacterDebugLiveGui.MOVE_COLOR);
        EditorGUILayout.LabelField("値を変えても設定データは保存・変更されません。", EditorStyles.wordWrappedMiniLabel);
        m_startSpeed = Mathf.Max(0f, EditorGUILayout.FloatField("開始時の水平速度（m/s）", m_startSpeed));
        m_carriedChargeRate = EditorGUILayout.Slider("持ち越しチャージ率", m_carriedChargeRate, 0f, 1f);

        float total = m_parameterAsset.TotalRequiredCharge;
        float carried = m_carriedChargeRate * total;
        CharacterDebugLiveGui.DrawValue("開始時のチャージ量", $"{carried:0.##} / {total:0.##}（{m_carriedChargeRate * 100f:0.#}%）");
        DrawGauge(m_carriedChargeRate);

        bool canMoveCharge = m_parameterAsset.CanStartMovingCharge(m_startSpeed);
        float maintainedSpeed = m_startSpeed * m_parameterAsset.ChargeMoveSpeedRate;
        CharacterDebugLiveGui.DrawStatus(canMoveCharge
            ? $"移動中チャージの速度条件を満たしています（最低 {m_parameterAsset.MinMovingChargeStartSpeed:0.##} m/s）"
            : $"移動中チャージの速度条件に未達です（最低 {m_parameterAsset.MinMovingChargeStartSpeed:0.##} m/s）",
            canMoveCharge, !canMoveCharge);
        CharacterDebugLiveGui.DrawValue("チャージ中の維持速度", $"{maintainedSpeed:0.##} m/s",
            "開始時の実速度 × チャージ中の開始時速度倍率。移動中チャージを開始できた場合の設定上の値です。");
        EditorGUILayout.LabelField("移動中チャージには速度以外の開始条件もあります。下の時間はチャージ開始後の計算値です。",
            EditorStyles.wordWrappedMiniLabel);
    }

    /// <summary>全ゲージとダッシュ可能割合までの残り時間を表示します。</summary>
    private void DrawChargeSummary()
    {
        CharacterDebugLiveGui.DrawSection("③ まず確認する時間", CharacterDebugLiveGui.CHARGE_COLOR);
        float total = m_parameterAsset.TotalRequiredCharge;
        float carried = m_carriedChargeRate * total;
        float movingRate = m_parameterAsset.GetChargeAmountPerSecond(false);
        float stationaryRate = m_parameterAsset.GetChargeAmountPerSecond(true);
        float minimum = m_parameterAsset.MinBoostChargeRate * total;

        CharacterDebugLiveGui.DrawValue("全ゲージ満タンまで・移動中",
            $"{CalculateRemainingSeconds(total, carried, movingRate):0.00} 秒");
        CharacterDebugLiveGui.DrawValue("全ゲージ満タンまで・停止中",
            $"{CalculateRemainingSeconds(total, carried, stationaryRate):0.00} 秒");
        CharacterDebugLiveGui.DrawValue("ダッシュ可能まで・移動中",
            $"{CalculateRemainingSeconds(minimum, carried, movingRate):0.00} 秒",
            "最低チャージ割合を満たして解放できるまでの計算値です。");
        CharacterDebugLiveGui.DrawValue("ダッシュ可能まで・停止中",
            $"{CalculateRemainingSeconds(minimum, carried, stationaryRate):0.00} 秒");
    }

    /// <summary>各ゲージが満たされるまでの累計量と追加時間を比較表示します。</summary>
    private void DrawChargeTimeTable()
    {
        CharacterDebugLiveGui.DrawSection("④ ゲージ別の必要時間", CharacterDebugLiveGui.HEALTH_COLOR);
        EditorGUILayout.LabelField("時間は現在の持ち越しチャージ率から、各ゲージを満たすまでの追加時間です。",
            EditorStyles.wordWrappedMiniLabel);
        DrawChargeHeader();

        float cumulative = 0f;
        float carried = m_carriedChargeRate * m_parameterAsset.TotalRequiredCharge;
        float movingRate = m_parameterAsset.GetChargeAmountPerSecond(false);
        float stationaryRate = m_parameterAsset.GetChargeAmountPerSecond(true);
        for (int index = 0; index < BOOST_RANKS.Length; index++)
        {
            PlayerBoostRank rank = BOOST_RANKS[index];
            float required = m_parameterAsset.GetRequiredCharge(rank);
            cumulative += required;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                DrawAccent(RANK_COLORS[index]);
                GUILayout.Label($"ランク{index + 1}ゲージ満了", GUILayout.Width(155f));
                GUILayout.Label($"{required:0.##}", GUILayout.Width(80f));
                GUILayout.Label($"{cumulative:0.##}", GUILayout.Width(80f));
                GUILayout.Label($"{CalculateRemainingSeconds(cumulative, carried, movingRate):0.00} 秒", GUILayout.Width(110f));
                GUILayout.Label($"{CalculateRemainingSeconds(cumulative, carried, stationaryRate):0.00} 秒");
            }
        }
        EditorGUILayout.HelpBox("表の時刻は各ゲージが満了するまでの時間です。ランク1はチャージ開始後、ランク2・3は前のゲージが満了して次のゲージに少し入った直後に判定されます。",
            MessageType.None);
    }

    /// <summary>各ランクで設定された速度と地上攻撃の基準レートを表示します。</summary>
    private void DrawRankPerformanceTable()
    {
        CharacterDebugLiveGui.DrawSection("⑤ 解放後のランク別性能", CharacterDebugLiveGui.ATTACK_COLOR);
        EditorGUILayout.LabelField("速度は設定上の最高速度、Hit/秒は地上連続攻撃の基準値です。",
            EditorStyles.wordWrappedMiniLabel);
        DrawPerformanceHeader();
        float noBoostHits = m_parameterAsset.GetHitsPerSecond(PlayerBoostRank.NONE);
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            DrawAccent(CharacterDebugLiveGui.SOURCE_COLOR);
            GUILayout.Label("ブーストなし", GUILayout.Width(155f));
            GUILayout.Label("—", GUILayout.Width(115f));
            GUILayout.Label("—", GUILayout.Width(115f));
            GUILayout.Label($"{noBoostHits:0.##} Hit/秒");
        }
        PlayerBoostChargingParameterAsset.RankSettings previous = null;
        for (int index = 0; index < BOOST_RANKS.Length; index++)
        {
            PlayerBoostRank rank = BOOST_RANKS[index];
            PlayerBoostChargingParameterAsset.RankSettings settings = m_parameterAsset.GetRankSettings(rank);
            if (settings == null)
            {
                EditorGUILayout.HelpBox($"ランク{index + 1}の設定がありません。", MessageType.Warning);
                continue;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                DrawAccent(RANK_COLORS[index]);
                GUILayout.Label($"ランク{index + 1}", GUILayout.Width(155f));
                GUILayout.Label($"{settings.InitialBoostMaxSpeed:0.##} m/s", GUILayout.Width(115f));
                GUILayout.Label($"{settings.StableBoostMaxSpeed:0.##} m/s", GUILayout.Width(115f));
                GUILayout.Label($"{m_parameterAsset.GetHitsPerSecond(rank):0.##} Hit/秒");
            }
            if (previous != null)
                EditorGUILayout.LabelField(
                    $"　前ランク比：初速 {FormatDifference(settings.InitialBoostMaxSpeed - previous.InitialBoostMaxSpeed)} m/s" +
                    $" ／ 通常 {FormatDifference(settings.StableBoostMaxSpeed - previous.StableBoostMaxSpeed)} m/s" +
                    $" ／ 攻撃 {FormatDifference(settings.HitsPerSecond - previous.HitsPerSecond)} Hit/秒",
                    EditorStyles.wordWrappedMiniLabel);
            else
                EditorGUILayout.LabelField(
                    $"　ブーストなし比：地上攻撃 {FormatDifference(settings.HitsPerSecond - noBoostHits)} Hit/秒",
                    EditorStyles.wordWrappedMiniLabel);
            previous = settings;
        }
        EditorGUILayout.HelpBox("実際の速度は加速・減速や移動状態で変わります。地上連続攻撃のHit/秒も、攻撃中の速度低下に応じて変化します。",
            MessageType.Info);
    }

    /// <summary>チャージ時間表の見出しを描画します。</summary>
    private static void DrawChargeHeader()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(9f);
            GUILayout.Label("ゲージ", EditorStyles.boldLabel, GUILayout.Width(155f));
            GUILayout.Label("必要量", EditorStyles.boldLabel, GUILayout.Width(80f));
            GUILayout.Label("累計量", EditorStyles.boldLabel, GUILayout.Width(80f));
            GUILayout.Label("移動中", EditorStyles.boldLabel, GUILayout.Width(110f));
            GUILayout.Label("停止中", EditorStyles.boldLabel);
        }
    }

    /// <summary>性能表の見出しを描画します。</summary>
    private static void DrawPerformanceHeader()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Space(9f);
            GUILayout.Label("ランク", EditorStyles.boldLabel, GUILayout.Width(155f));
            GUILayout.Label("初速最高", EditorStyles.boldLabel, GUILayout.Width(115f));
            GUILayout.Label("通常最高", EditorStyles.boldLabel, GUILayout.Width(115f));
            GUILayout.Label("地上攻撃", EditorStyles.boldLabel);
        }
    }

    /// <summary>行の左端にランク識別用の色を描きます。</summary>
    private static void DrawAccent(Color color)
    {
        Rect rect = GUILayoutUtility.GetRect(5f, 18f, GUILayout.Width(5f));
        EditorGUI.DrawRect(rect, color);
    }

    /// <summary>持ち越し割合をゲージで表示します。</summary>
    private static void DrawGauge(float rate)
    {
        Rect rect = GUILayoutUtility.GetRect(0f, 18f, GUILayout.ExpandWidth(true));
        EditorGUI.ProgressBar(rect, rate, $"開始時 {rate * 100f:0.#}%");
    }

    /// <summary>目標量まで追加で必要な秒数を返します。</summary>
    private static float CalculateRemainingSeconds(float targetAmount, float currentAmount, float amountPerSecond)
    {
        return Mathf.Max(0f, targetAmount - currentAmount) / Mathf.Max(0.01f, amountPerSecond);
    }

    /// <summary>前ランクとの差を符号付きで表示します。</summary>
    private static string FormatDifference(float difference) => difference >= 0f
        ? $"+{difference:0.##}" : $"{difference:0.##}";
}
