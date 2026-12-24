using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>ステージ設定を使い、仮のクリア時間と区間計画から評価ランクを試算します。</summary>
public sealed class StageRankTrialWindow : EditorWindow
{
    private const double CENTISECOND = 0.01d;
    private const double MAX_INPUT_SECONDS = 59.99d;
    private static readonly StageRank[] TARGET_RANKS =
        { StageRank.S_PLUS, StageRank.S, StageRank.A, StageRank.B, StageRank.C };
    private static readonly string[] TARGET_LABELS =
        { "S+", "S", "A", "B", "C" };

    private readonly List<StageDefinitionAsset> m_definitions = new();
    private readonly List<TimeSegment> m_segments = new();
    private StageDefinitionAsset m_definition;
    private int m_minutes = 1;
    private double m_seconds = 45d;
    private int m_targetIndex = 1;
    private bool m_useSegments;
    private Vector2 m_scroll;

    /// <summary>区間名と想定所要時間を保持します。</summary>
    private sealed class TimeSegment
    {
        public string Name { get; set; }
        public double Seconds { get; set; }

        /// <summary>区間を作成します。</summary>
        public TimeSegment(string name, double seconds)
        {
            Name = name;
            Seconds = seconds;
        }
    }

    /// <summary>Toolsメニューから試算ウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/ステージ時間・ランク試算")]
    public static void Open()
    {
        GetWindow<StageRankTrialWindow>("ステージランク試算").Show();
    }

    /// <summary>ステージ定義を収集し、最初の試算対象を設定します。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(640f, 520f);
        RefreshDefinitions();
        if (m_segments.Count == 0)
            m_segments.Add(new TimeSegment("全体", GetManualSeconds()));
    }

    /// <summary>ステージ定義アセットの一覧を更新します。</summary>
    private void RefreshDefinitions()
    {
        m_definitions.Clear();
        foreach (string guid in AssetDatabase.FindAssets("t:StageDefinitionAsset"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            StageDefinitionAsset definition = AssetDatabase.LoadAssetAtPath<StageDefinitionAsset>(path);
            if (definition != null) m_definitions.Add(definition);
        }
        m_definitions.Sort((left, right) =>
        {
            int byNumber = left.StageNumber.CompareTo(right.StageNumber);
            return byNumber != 0 ? byNumber : string.Compare(left.name, right.name, StringComparison.Ordinal);
        });
        if (m_definitions.Contains(m_definition) || m_definitions.Count == 0) return;
        m_definition = m_definitions.Find(item => item.StageNumber == 1) ?? m_definitions[0];
    }

    /// <summary>入力、試算結果、評価基準を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("ステージ時間・ランク試算",
            "ステージを選択 → 想定時間を入力 → ランクと目標との差を確認",
            CharacterDebugLiveGui.STATE_COLOR);
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        DrawStageSelection();

        StageSettingsAsset settings = m_definition != null ? m_definition.StageSettings : null;
        if (settings == null)
        {
            EditorGUILayout.HelpBox("ステージ定義と、その中の時間・ランク設定を確認してください。", MessageType.Warning);
            EditorGUILayout.EndScrollView();
            return;
        }

        DrawTimeInput();
        double trialSeconds = m_useSegments ? GetSegmentTotal() : GetManualSeconds();
        DrawResult(settings, trialSeconds);
        DrawRankRanges(settings, trialSeconds);
        EditorGUILayout.EndScrollView();
    }

    /// <summary>ステージ一覧と参照元アセットを表示します。</summary>
    private void DrawStageSelection()
    {
        CharacterDebugLiveGui.DrawSection("① ステージを選ぶ", CharacterDebugLiveGui.STATE_COLOR);
        if (m_definitions.Count == 0)
        {
            EditorGUILayout.HelpBox("StageDefinitionAsset が見つかりません。", MessageType.Warning);
            if (GUILayout.Button("一覧を再取得", GUILayout.Width(120f))) RefreshDefinitions();
            return;
        }

        string[] labels = new string[m_definitions.Count];
        for (int index = 0; index < m_definitions.Count; index++)
        {
            StageDefinitionAsset definition = m_definitions[index];
            labels[index] = $"{definition.StageNumber}: {definition.StageName}（{definition.name}）";
        }
        int current = Mathf.Max(0, m_definitions.IndexOf(m_definition));
        int selected = EditorGUILayout.Popup("ステージ", current, labels);
        if (selected != current) m_definition = m_definitions[selected];
        if (GUILayout.Button("ステージ一覧を再取得", GUILayout.Width(160f))) RefreshDefinitions();

        EditorGUILayout.LabelField("参照元の設定", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField("ステージ定義", m_definition, typeof(StageDefinitionAsset), false);
            EditorGUILayout.ObjectField("時間・ランク設定",
                m_definition != null ? m_definition.StageSettings : null, typeof(StageSettingsAsset), false);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("ステージ定義を選択", GUILayout.Width(145f))) SelectAsset(m_definition);
            if (m_definition != null && m_definition.StageSettings != null &&
                GUILayout.Button("時間・ランク設定を選択", GUILayout.Width(175f)))
                SelectAsset(m_definition.StageSettings);
        }
    }

    /// <summary>全体時間と任意の区間別時間を入力できるようにします。</summary>
    private void DrawTimeInput()
    {
        CharacterDebugLiveGui.DrawSection("② 想定クリア時間を入れる", CharacterDebugLiveGui.MOVE_COLOR);
        bool useSegments = EditorGUILayout.ToggleLeft("区間ごとの時間を合計して試算する", m_useSegments);
        if (useSegments != m_useSegments)
        {
            if (useSegments)
            {
                m_segments.Clear();
                m_segments.Add(new TimeSegment("全体", GetManualSeconds()));
            }
            else SetManualSeconds(GetSegmentTotal());
            m_useSegments = useSegments;
        }

        if (m_useSegments)
        {
            EditorGUILayout.LabelField("区間名と所要時間を入力してください。秒数の合計でランクを試算します。",
                EditorStyles.wordWrappedMiniLabel);
            DrawSegments();
            CharacterDebugLiveGui.DrawValue("区間の合計", FormatTime(GetSegmentTotal()));
        }
        else
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                m_minutes = Math.Max(0, EditorGUILayout.IntField("分", m_minutes));
                m_seconds = Math.Min(MAX_INPUT_SECONDS,
                    NormalizeSeconds(EditorGUILayout.DoubleField("秒", m_seconds)));
            }
        }
        m_targetIndex = EditorGUILayout.Popup("目標ランク", m_targetIndex, TARGET_LABELS);
    }

    /// <summary>区間を追加・編集・削除します。</summary>
    private void DrawSegments()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("区間名", GUILayout.MinWidth(130f));
            GUILayout.Label("所要時間", GUILayout.Width(112f));
        }
        for (int index = 0; index < m_segments.Count; index++)
        {
            TimeSegment segment = m_segments[index];
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                segment.Name = EditorGUILayout.TextField(segment.Name, GUILayout.MinWidth(130f));
                segment.Seconds = NormalizeSeconds(
                    EditorGUILayout.DoubleField(segment.Seconds, GUILayout.Width(90f)));
                GUILayout.Label("秒", GUILayout.Width(22f));
                if (m_segments.Count > 1 && GUILayout.Button("削除", GUILayout.Width(48f)))
                {
                    m_segments.RemoveAt(index);
                    break;
                }
            }
        }
        if (GUILayout.Button("区間を追加", GUILayout.Width(110f)))
            m_segments.Add(new TimeSegment($"区間{m_segments.Count + 1}", 0d));
    }

    /// <summary>ゲーム本体と同じランク判定で試算結果を表示します。</summary>
    private void DrawResult(StageSettingsAsset settings, double trialSeconds)
    {
        CharacterDebugLiveGui.DrawSection("③ 試算結果", CharacterDebugLiveGui.CHARGE_COLOR);
        StageRank rank = settings.EvaluateRank(trialSeconds);
        bool overLimit = trialSeconds > settings.TimeLimitSeconds;
        CharacterDebugLiveGui.DrawStatus(
            $"想定クリア時間 {FormatTime(trialSeconds)}　→　予想ランク {GetRankName(rank)}",
            !overLimit, overLimit);
        CharacterDebugLiveGui.DrawValue("制限時間", FormatTime(settings.TimeLimitSeconds));
        CharacterDebugLiveGui.DrawValue("制限時間までの余裕",
            overLimit ? $"{FormatTime(trialSeconds - settings.TimeLimitSeconds)} 超過"
                : FormatTime(settings.TimeLimitSeconds - trialSeconds));

        StageRank targetRank = TARGET_RANKS[m_targetIndex];
        double targetTime = GetLatestTargetTime(settings, targetRank);
        string condition = targetRank == StageRank.C
            ? $"{FormatTime(settings.TimeLimitSeconds)} 以内"
            : $"{FormatTime(GetRankBoundary(settings, targetRank))} 未満";
        CharacterDebugLiveGui.DrawValue($"{GetRankName(targetRank)} の条件", condition);
        if (targetTime < 0d)
        {
            EditorGUILayout.HelpBox("このランクの時間基準は0秒以下のため、到達できません。", MessageType.Warning);
            return;
        }
        double difference = Math.Round(trialSeconds - targetTime, 2);
        CharacterDebugLiveGui.DrawValue("目標まで", difference > 0d
            ? $"あと {FormatTime(difference)} 短縮"
            : $"達成中（{FormatTime(-difference)} の余裕）",
            "時間は0.01秒単位で試算します。「未満」の境界ちょうどは次のランクです。");

        Rect bar = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
        float progress = settings.TimeLimitSeconds > 0d
            ? (float)Math.Min(1d, trialSeconds / settings.TimeLimitSeconds) : 0f;
        EditorGUI.ProgressBar(bar, progress,
            overLimit ? "制限時間を超過" : $"制限時間の {progress * 100f:0.#}% を使用");
    }

    /// <summary>保存された各ランクの境界と、試算したランクを一覧にします。</summary>
    private static void DrawRankRanges(StageSettingsAsset settings, double trialSeconds)
    {
        CharacterDebugLiveGui.DrawSection("評価ランクの基準", CharacterDebugLiveGui.HEALTH_COLOR);
        EditorGUILayout.LabelField("S+～B は表示時刻より短い場合に獲得します。境界ちょうどは次のランクです。",
            EditorStyles.wordWrappedMiniLabel);
        StageRank current = settings.EvaluateRank(trialSeconds);
        double lower = 0d;
        foreach (StageRank rank in TARGET_RANKS)
        {
            double boundary = GetRankBoundary(settings, rank);
            string condition = rank == StageRank.C
                ? $"{FormatTime(lower)} ～ {FormatTime(boundary)} 以内"
                : $"{FormatTime(lower)} ～ {FormatTime(boundary)} 未満";
            CharacterDebugLiveGui.DrawValue(
                GetRankName(rank) + (current == rank ? "　◀ 今回" : string.Empty), condition);
            lower = boundary;
        }
    }

    /// <summary>指定ランクの境界時刻を取得します。</summary>
    private static double GetRankBoundary(StageSettingsAsset settings, StageRank rank) => rank switch
    {
        StageRank.S_PLUS => settings.SPlusTimeSeconds,
        StageRank.S => settings.STimeSeconds,
        StageRank.A => settings.ATimeSeconds,
        StageRank.B => settings.BTimeSeconds,
        _ => settings.TimeLimitSeconds
    };

    /// <summary>0.01秒単位で指定ランクを満たす最も遅い時刻を返します。</summary>
    private static double GetLatestTargetTime(StageSettingsAsset settings, StageRank rank)
    {
        double boundary = GetRankBoundary(settings, rank);
        if (rank == StageRank.C) return boundary;
        return Math.Ceiling(boundary / CENTISECOND) * CENTISECOND - CENTISECOND;
    }

    /// <summary>手入力した時間を秒で返します。</summary>
    private double GetManualSeconds() => m_minutes * 60d + m_seconds;

    /// <summary>区間の合計を秒で返します。</summary>
    private double GetSegmentTotal()
    {
        double total = 0d;
        foreach (TimeSegment segment in m_segments) total += segment.Seconds;
        return Math.Round(total, 2);
    }

    /// <summary>時間入力を0.01秒単位の有効な数値へ整えます。</summary>
    private static double NormalizeSeconds(double seconds) =>
        double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0d : Math.Max(0d, Math.Round(seconds, 2));

    /// <summary>手入力欄を合計秒数に合わせます。</summary>
    private void SetManualSeconds(double total)
    {
        m_minutes = (int)(total / 60d);
        m_seconds = Math.Round(total - m_minutes * 60d, 2);
    }

    /// <summary>時刻を分・秒で読みやすく表示します。</summary>
    private static string FormatTime(double seconds)
    {
        double rounded = Math.Round(Math.Max(0d, seconds), 2);
        int minutes = (int)(rounded / 60d);
        return $"{minutes}:{rounded - minutes * 60d:00.00}";
    }

    /// <summary>ランク名を日本語の画面で使う表記にします。</summary>
    private static string GetRankName(StageRank rank) => rank switch
    {
        StageRank.S_PLUS => "S+",
        StageRank.S => "S",
        StageRank.A => "A",
        StageRank.B => "B",
        StageRank.C => "C",
        _ => "評価なし"
    };

    /// <summary>参照元アセットをProjectとInspectorで選択します。</summary>
    private static void SelectAsset(UnityEngine.Object asset)
    {
        if (asset == null) return;
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
    }
}
