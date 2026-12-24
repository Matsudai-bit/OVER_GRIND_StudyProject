using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Bossの行動条件を仮の戦闘状況で確認するEditorウィンドウです。</summary>
public sealed class BossDecisionPreviewWindow : EditorWindow
{
    private const string DECISION_ASSET_DIRECTORY = "Assets/Develop/Paramater/InGame/Boss/BehaviorDection/";
    private const float DEFAULT_PLAYER_DISTANCE = 30f;
    private const float DEFAULT_TAIL_DISTANCE = 10f;
    private static readonly string[] PHASE_LABELS = { "フェーズ1", "フェーズ2", "フェーズ3" };

    private S1P1BossDecisionParameterAsset m_phase1Asset;
    private S1P2BossDecisionParameterAsset m_phase2Asset;
    private S1P3BossDecisionParameterAsset m_phase3Asset;
    private readonly Dictionary<string, bool> m_cooldownReady = new();
    private int m_phaseIndex;
    private float m_playerDistance = DEFAULT_PLAYER_DISTANCE;
    private float m_nearStaySeconds;
    private float m_tailDistance = DEFAULT_TAIL_DISTANCE;
    private bool m_isOnBack;
    private bool m_isInMouth;
    private bool m_isStunnedRequested;
    private int m_otherActionCount;
    private Vector2 m_scroll;

    /// <summary>Toolsメニューから行動条件ビューを開きます。</summary>
    [MenuItem("Tools/Yagi/Boss行動条件ビュー")]
    public static void Open()
    {
        GetWindow<BossDecisionPreviewWindow>("Boss行動条件").Show();
    }

    /// <summary>標準のフェーズ別設定データを読み込みます。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(720f, 520f);
        m_phase1Asset ??= AssetDatabase.LoadAssetAtPath<S1P1BossDecisionParameterAsset>(
            DECISION_ASSET_DIRECTORY + "S1P1BossDecisionParameterAsset.asset");
        m_phase2Asset ??= AssetDatabase.LoadAssetAtPath<S1P2BossDecisionParameterAsset>(
            DECISION_ASSET_DIRECTORY + "S1P2BossDecisionParameterAsset.asset");
        m_phase3Asset ??= AssetDatabase.LoadAssetAtPath<S1P3BossDecisionParameterAsset>(
            DECISION_ASSET_DIRECTORY + "S1P3BossDecisionParameterAsset.asset");
    }

    /// <summary>設定元、仮の戦闘状況、行動ごとの判定結果を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("Boss 行動条件ビュー",
            "フェーズを選択 → 戦闘状況を入力 → 行動ごとの条件を確認",
            CharacterDebugLiveGui.ATTACK_COLOR);
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        DrawAssetSelection();
        if (!HasSelectedAsset())
        {
            EditorGUILayout.HelpBox("このフェーズの行動選択設定データを選択してください。", MessageType.Warning);
            EditorGUILayout.EndScrollView();
            return;
        }
        DrawScenarioInputs();
        DrawDecisionRows();
        EditorGUILayout.EndScrollView();
    }

    /// <summary>フェーズと計算元のScriptableDataを選択します。</summary>
    private void DrawAssetSelection()
    {
        CharacterDebugLiveGui.DrawSection("① フェーズと設定データ", CharacterDebugLiveGui.STATE_COLOR);
        m_phaseIndex = EditorGUILayout.Popup("フェーズ", m_phaseIndex, PHASE_LABELS);
        switch (m_phaseIndex)
        {
            case 0:
                m_phase1Asset = (S1P1BossDecisionParameterAsset)EditorGUILayout.ObjectField(
                    "行動選択設定", m_phase1Asset, typeof(S1P1BossDecisionParameterAsset), false);
                break;
            case 1:
                m_phase2Asset = (S1P2BossDecisionParameterAsset)EditorGUILayout.ObjectField(
                    "行動選択設定", m_phase2Asset, typeof(S1P2BossDecisionParameterAsset), false);
                break;
            default:
                m_phase3Asset = (S1P3BossDecisionParameterAsset)EditorGUILayout.ObjectField(
                    "行動選択設定", m_phase3Asset, typeof(S1P3BossDecisionParameterAsset), false);
                break;
        }
        if (GUILayout.Button("設定データをInspectorで開く", GUILayout.Width(210f)))
        {
            Object asset = GetSelectedAsset();
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
        }
    }

    /// <summary>フェーズに応じて必要な仮条件を入力します。</summary>
    private void DrawScenarioInputs()
    {
        CharacterDebugLiveGui.DrawSection("② 仮の戦闘状況", CharacterDebugLiveGui.MOVE_COLOR);
        EditorGUILayout.LabelField("入力値はプレビュー専用です。設定データと実行中のBossは変更されません。",
            EditorStyles.wordWrappedMiniLabel);
        m_playerDistance = Mathf.Max(0f, EditorGUILayout.FloatField("BossとPlayerの水平距離（m）", m_playerDistance));
        if (m_phaseIndex == 0)
        {
            m_nearStaySeconds = Mathf.Max(0f, EditorGUILayout.FloatField("踏みつけ範囲の連続滞在（秒）", m_nearStaySeconds));
            if (m_phase1Asset?.Stomp != null && m_playerDistance > m_phase1Asset.Stomp.Distance &&
                m_nearStaySeconds > 0f)
                EditorGUILayout.HelpBox("踏みつけ範囲の外では、実行時の連続滞在時間は0に戻ります。", MessageType.Info);
        }
        else if (m_phaseIndex == 1)
        {
            m_isOnBack = EditorGUILayout.ToggleLeft("PlayerがBossの背中にいる", m_isOnBack);
            m_tailDistance = Mathf.Max(0f, EditorGUILayout.FloatField("尻尾とPlayerの水平距離（m）", m_tailDistance));
        }
        else
        {
            m_isInMouth = EditorGUILayout.ToggleLeft("Playerが口内にいる", m_isInMouth);
            m_otherActionCount = Mathf.Max(0, EditorGUILayout.IntField("前回の突進後に選ばれた他行動の回数", m_otherActionCount));
            m_isStunnedRequested = EditorGUILayout.ToggleLeft("スタン要求が出ている", m_isStunnedRequested);
        }
        if (GUILayout.Button("仮の戦闘状況を初期値に戻す", GUILayout.Width(205f))) ResetScenario();
    }

    /// <summary>選択したフェーズの行動条件を設定値で評価します。</summary>
    private void DrawDecisionRows()
    {
        CharacterDebugLiveGui.DrawSection("③ 行動ごとの判定", CharacterDebugLiveGui.CHARGE_COLOR);
        EditorGUILayout.HelpBox("確率は各行動の条件が評価されたときの値です。行動同士の確率を合計した出現率ではありません。クールタイムのチェックは仮入力です。実行時の参照が揃っている前提で表示します。",
            MessageType.Info);
        if (GUILayout.Button("全行動のクールタイムを終了に戻す", GUILayout.Width(240f)))
            m_cooldownReady.Clear();
        switch (m_phaseIndex)
        {
            case 0: DrawPhase1(); break;
            case 1: DrawPhase2(); break;
            default: DrawPhase3(); break;
        }
    }

    /// <summary>フェーズ1の踏みつけ・排熱・ミサイル・旋回・移動を表示します。</summary>
    private void DrawPhase1()
    {
        var data = m_phase1Asset;
        if (data.Stomp != null)
        {
            bool withinRange = m_playerDistance <= data.Stomp.Distance;
            bool stayed = withinRange && m_nearStaySeconds >= data.Stomp.RequiredStayDuration;
            DrawAction("p1_stomp", "踏みつけ", stayed ? data.Stomp.NearProbability : data.Stomp.DefaultProbability,
                data.Stomp.CoolTime, true,
                stayed ? $"{data.Stomp.Distance:0.##}m以内に {data.Stomp.RequiredStayDuration:0.##}秒以上滞在"
                    : $"条件未達：{data.Stomp.Distance:0.##}m以内に {data.Stomp.RequiredStayDuration:0.##}秒滞在で近距離確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.HeatExhaust != null)
        {
            bool near = m_playerDistance <= data.HeatExhaust.Distance;
            DrawAction("p1_heat", "排熱攻撃", near ? data.HeatExhaust.NearProbability : data.HeatExhaust.DefaultProbability,
                data.HeatExhaust.CoolTime, true,
                near ? $"近距離：{data.HeatExhaust.Distance:0.##}m以内" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.Missile != null)
        {
            bool far = m_playerDistance >= data.Missile.Distance;
            DrawAction("p1_missile", "ミサイル", far ? data.Missile.FarProbability : data.Missile.DefaultProbability,
                data.Missile.CoolTime, true,
                far ? $"遠距離：{data.Missile.Distance:0.##}m以上" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.Turn != null)
        {
            bool far = m_playerDistance >= data.Turn.Distance;
            DrawAction("p1_turn", "旋回", far ? data.Turn.FarProbability : data.Turn.DefaultProbability,
                data.Turn.CoolTime, true,
                far ? $"遠距離：{data.Turn.Distance:0.##}m以上" : "通常距離の確率",
                CharacterDebugLiveGui.MOVE_COLOR, "p1_walk");
        }
        if (data.Walk != null)
            DrawAction("p1_walk", "移動", data.Walk.Probability, data.Walk.CoolTime, true,
                "距離に関係なく設定された確率を使用", CharacterDebugLiveGui.MOVE_COLOR);
    }

    /// <summary>フェーズ2の行動を背中判定と尻尾距離も含めて表示します。</summary>
    private void DrawPhase2()
    {
        var data = m_phase2Asset;
        if (data.Missile != null)
        {
            bool far = m_playerDistance >= data.Missile.Distance;
            float probability = m_isOnBack ? data.Missile.OnBackProbability :
                far ? data.Missile.FarProbability : data.Missile.DefaultProbability;
            DrawAction("p2_missile", "ミサイル", probability, data.Missile.CoolTime, true,
                m_isOnBack ? "背中にいる条件を優先" : far ? $"遠距離：{data.Missile.Distance:0.##}m以上" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.HeatExhaust != null)
        {
            bool near = m_playerDistance < data.HeatExhaust.Distance;
            float probability = m_isOnBack ? data.HeatExhaust.OnBackProbability :
                near ? data.HeatExhaust.NearProbability : data.HeatExhaust.DefaultProbability;
            DrawAction("p2_heat", "排熱攻撃", probability, data.HeatExhaust.CoolTime, true,
                m_isOnBack ? "背中にいる条件を優先" : near ? $"近距離：{data.HeatExhaust.Distance:0.##}m未満" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.Charge != null)
            DrawAction("p2_charge", "突進", data.Charge.Probability, data.Charge.CoolTime, true,
                "距離に関係なく設定された確率を使用", CharacterDebugLiveGui.ATTACK_COLOR);
        if (data.TailSlam != null)
        {
            bool nearTail = m_tailDistance <= data.TailSlam.Distance;
            DrawAction("p2_tail", "尻尾叩きつけ",
                nearTail ? data.TailSlam.NearProbability : data.TailSlam.DefaultProbability,
                data.TailSlam.CoolTime, true,
                nearTail ? $"尻尾から {data.TailSlam.Distance:0.##}m以内" : "尻尾から離れた場合の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.Move != null)
            DrawAction("p2_move", "移動", data.Move.Probability, 0f, false,
                "距離に関係なく設定された確率を使用", CharacterDebugLiveGui.MOVE_COLOR);
    }

    /// <summary>フェーズ3の口内・行動回数・距離による行動条件を表示します。</summary>
    private void DrawPhase3()
    {
        var data = m_phase3Asset;
        if (data.Bite != null)
            DrawAction("p3_bite", "噛み潰し", m_isInMouth ? data.Bite.InMouthProbability : data.Bite.DefaultProbability,
                data.Bite.CoolTime, false,
                m_isInMouth ? "Playerが口内にいる" : "Playerが口内にいない場合の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        if (data.Charge != null)
        {
            bool ready = m_otherActionCount >= data.Charge.RequiredOtherActionCount;
            DrawAction("p3_charge", "連続突進", ready ? data.Charge.ReadyProbability : data.Charge.DefaultProbability,
                data.Charge.CoolTime, true,
                ready ? $"他行動 {data.Charge.RequiredOtherActionCount}回以上" :
                    $"他行動 {data.Charge.RequiredOtherActionCount}回で高確率に切替（現在 {m_otherActionCount}回）",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.DreadAttack != null)
        {
            bool near = m_playerDistance < data.DreadAttack.Distance;
            DrawAction("p3_dread", "ドレッド攻撃",
                near ? data.DreadAttack.NearProbability : data.DreadAttack.DefaultProbability,
                data.DreadAttack.CoolTime, true,
                near ? $"近距離：{data.DreadAttack.Distance:0.##}m未満" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        if (data.EnergyCannon != null)
        {
            bool far = m_playerDistance > data.EnergyCannon.Distance;
            DrawAction("p3_cannon", "エネルギー砲",
                far ? data.EnergyCannon.FarProbability : data.EnergyCannon.DefaultProbability,
                data.EnergyCannon.CoolTime, true,
                far ? $"遠距離：{data.EnergyCannon.Distance:0.##}m超" : "通常距離の確率",
                CharacterDebugLiveGui.ATTACK_COLOR);
        }
        CharacterDebugLiveGui.DrawStatus(m_isStunnedRequested ? "スタン要求あり：スタン遷移条件が成立" :
            "スタン要求なし：スタン遷移条件は不成立", m_isStunnedRequested, false);
    }

    /// <summary>選択確率と使用可能状態を行動ごとに描画します。</summary>
    private void DrawAction(string key, string name, float probability, float coolTime,
        bool checksCooldown, string condition, Color color, string additionalReadyKey = null)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            bool ready = !checksCooldown || IsReady(key);
            bool additionalReady = additionalReadyKey == null || IsReady(additionalReadyKey);
            bool available = ready && additionalReady && probability > 0f;
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect accent = GUILayoutUtility.GetRect(5f, 19f, GUILayout.Width(5f));
                EditorGUI.DrawRect(accent, available ? color : CharacterDebugLiveGui.SOURCE_COLOR);
                GUILayout.Label(name, EditorStyles.boldLabel, GUILayout.Width(135f));
                GUILayout.Label($"設定確率 {Mathf.Clamp01(probability) * 100f:0.#}%", GUILayout.Width(135f));
                GUILayout.Label(!ready ? "クールタイム中" : !additionalReady ? "移動が使用不可" :
                    available ? "候補" : "確率0%", EditorStyles.boldLabel);
            }
            EditorGUILayout.LabelField(condition, EditorStyles.wordWrappedMiniLabel);
            if (checksCooldown)
            {
                bool selected = EditorGUILayout.ToggleLeft($"クールタイム終了（設定: {coolTime:0.##}秒）", ready);
                if (selected != ready) m_cooldownReady[key] = selected;
                if (additionalReadyKey != null)
                    EditorGUILayout.LabelField("旋回には移動のクールタイム終了も必要です。",
                        EditorStyles.wordWrappedMiniLabel);
            }
            else if (coolTime > 0f)
                EditorGUILayout.LabelField($"設定クールタイム {coolTime:0.##}秒（この行動の選択条件では判定なし）",
                    EditorStyles.wordWrappedMiniLabel);
        }
    }

    /// <summary>仮入力したクールタイム終了状態を返します。</summary>
    private bool IsReady(string key) => !m_cooldownReady.TryGetValue(key, out bool ready) || ready;

    /// <summary>仮入力した戦闘状況とクールタイム状態を初期値へ戻します。</summary>
    private void ResetScenario()
    {
        m_playerDistance = DEFAULT_PLAYER_DISTANCE;
        m_nearStaySeconds = 0f;
        m_tailDistance = DEFAULT_TAIL_DISTANCE;
        m_isOnBack = false;
        m_isInMouth = false;
        m_isStunnedRequested = false;
        m_otherActionCount = 0;
        m_cooldownReady.Clear();
    }

    /// <summary>現在選択中のフェーズに対応する設定があるか確認します。</summary>
    private bool HasSelectedAsset() => GetSelectedAsset() != null;

    /// <summary>現在選択中のフェーズの設定データを返します。</summary>
    private Object GetSelectedAsset() => m_phaseIndex switch
    {
        0 => m_phase1Asset,
        1 => m_phase2Asset,
        _ => m_phase3Asset
    };
}
