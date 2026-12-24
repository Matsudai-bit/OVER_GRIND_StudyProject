using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// P2の診断ログを直近1回のPlay Mode分だけ保持します。
/// ファイル保存やInspectorの描画は担当しません。
/// </summary>
[InitializeOnLoad]
internal static class S2P2GroundLogRecorder
{
    // ドメインリロード中に最新の実行だけを復元するためのEditor Sessionキー。
    private const string SESSION_KEY = "OverGrind.Boss2.P2.LatestGroundLog.v1";
    // 長時間のデバッグでメモリを使いすぎないための保持上限。
    private const int MAX_ENTRIES = 10000;
    private const int MAX_BUFFER_CHARACTERS = 2000000;
    private const int MAX_ENTRY_CHARACTERS = 16384;
    // 日時を読みやすく、タイムゾーンと合わせて記録する書式。
    private const string DATE_FORMAT = "yyyy-MM-dd HH:mm:ss.fff zzz";

    // 出力順を維持するログバッファ。
    private static readonly Queue<string> m_entries = new();
    // バッファ内の文字数と、上限によって省略した件数。
    private static int m_bufferCharacters;
    private static int m_droppedEntries;
    // 直近の実行情報。
    private static bool m_isCapturing;
    private static string m_startTime = string.Empty;
    private static string m_endTime = string.Empty;
    private static string m_scene = string.Empty;

    /// <summary>直近のPlay Modeの記録中か。</summary>
    public static bool IsCapturing => m_isCapturing;
    /// <summary>停止済みの実行があり、出力可能か。</summary>
    public static bool HasCompletedRun => !m_isCapturing && !string.IsNullOrEmpty(m_endTime);
    /// <summary>保持しているログ件数。</summary>
    public static int EntryCount => m_entries.Count;
    /// <summary>記録上限によって省略されたログ件数。</summary>
    public static int DroppedEntries => m_droppedEntries;
    /// <summary>直近の実行の開始日時。</summary>
    public static string StartTime => m_startTime;

    /// <summary>ドメインリロード前の記録を復元し、Editorのイベントを登録します。</summary>
    static S2P2GroundLogRecorder()
    {
        RestoreSession();

        // ログ受信はメインスレッドのイベントを使用します。
        Application.logMessageReceived += OnLogReceived;
        S2P2GroundActionLog.Recorded += OnDiagnosticReceived;
        SceneManager.sceneLoaded += OnSceneLoaded;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        AssemblyReloadEvents.beforeAssemblyReload += SaveSession;
    }

    /// <summary>Play Modeの開始・終了に合わせて保持対象を切り替えます。</summary>
    /// <param name="change">EditorのPlay Mode状態変化。</param>
    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        // Awake・Startのログも拾えるよう、Playに入る前から記録を始めます。
        if (change == PlayModeStateChange.ExitingEditMode)
        {
            BeginRun();
        }
        else if (change == PlayModeStateChange.EnteredPlayMode)
        {
            // 実行中の実際の参照とAnimator構成を一度記録します。
            if (!m_isCapturing) BeginRun();
            S2P2GroundSettingsSnapshotEditor.Capture();
        }
        else if (change == PlayModeStateChange.EnteredEditMode && m_isCapturing)
        {
            // OnDisable等の終了ログも含め、Edit Modeへ戻った時点で記録を終了します。
            m_isCapturing = false;
            m_endTime = DateTimeOffset.Now.ToString(DATE_FORMAT);
            SaveSession();
        }
    }

    /// <summary>前回分を破棄して、新しい実行の記録を開始します。</summary>
    private static void BeginRun()
    {
        // 実行単位でバッファとメタデータを初期化します。
        S2P2GroundSettingsSnapshotEditor.Reset();
        m_entries.Clear();
        m_bufferCharacters = 0;
        m_droppedEntries = 0;
        m_isCapturing = true;
        m_startTime = DateTimeOffset.Now.ToString(DATE_FORMAT);
        m_endTime = string.Empty;

        // 開始シーンを記録します。ログ本体と合わせて原因調査に使用します。
        var scene = SceneManager.GetActiveScene();
        m_scene = string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;

        // 入場時にドメインリロードが発生しても前回分を復元しないようにします。
        SaveSession();
    }

    /// <summary>Play中に発生した対象ログを時系列で保持します。</summary>
    /// <param name="message">ログ本文。</param>
    /// <param name="stackTrace">スタックトレース。</param>
    /// <param name="type">Unityのログ種別。</param>
    private static void OnLogReceived(string message, string stackTrace, LogType type)
    {
        // Play Mode以外のログと関係のないログは保存しません。
        if (!m_isCapturing || !IsRelevantLog(message, stackTrace, type)) return;
        if (!S2P2GroundSettingsSnapshotEditor.HasRecordingTarget()) return;

        OnDiagnosticReceived(message, stackTrace, type);
    }

    /// <summary>Console設定に依存せず、記録対象の診断を保持します。</summary>
    /// <param name="message">ログ本文。</param>
    /// <param name="stackTrace">スタックトレース。</param>
    /// <param name="type">ログ種別。</param>
    private static void OnDiagnosticReceived(string message, string stackTrace, LogType type)
    {
        if (!m_isCapturing) return;

        // 元のメッセージ・時刻・重要度を保持し、警告以上は呼び出し元も記録します。
        string entry = $"[{DateTimeOffset.Now:HH:mm:ss.fff}] [{type}] {message}";
        if (type != LogType.Log && !string.IsNullOrEmpty(stackTrace))
            entry += Environment.NewLine + stackTrace;

        // 1件が極端に長い場合も保持量を制限します。
        if (entry.Length > MAX_ENTRY_CHARACTERS)
            entry = entry.Substring(0, MAX_ENTRY_CHARACTERS) + Environment.NewLine + "[長文ログの末尾を省略]";

        AddEntry(entry);
    }

    /// <summary>調査対象のログか判定します。</summary>
    /// <param name="message">ログ本文。</param>
    /// <param name="stackTrace">スタックトレース。</param>
    /// <param name="type">Unityのログ種別。</param>
    /// <returns>true：P2関連ログです。false：対象外です。</returns>
    private static bool IsRelevantLog(string message, string stackTrace, LogType type)
    {
        // 明示的な診断は専用イベントで記録するため、Consoleからは重複記録しません。
        if (!string.IsNullOrEmpty(message) && message.StartsWith(S2P2GroundActionLog.PREFIX, StringComparison.Ordinal))
            return false;

        // 診断以外の既存の警告・エラーを補完します。
        if (type == LogType.Log) return false;
        if (!string.IsNullOrEmpty(message) && (message.StartsWith("[S2P2", StringComparison.Ordinal) ||
            message.StartsWith("[GroundShockwave]", StringComparison.Ordinal)))
            return true;

        // 共通基盤がタグなしで出力した関連エラーや例外も取り込みます。
        if (type == LogType.Log || string.IsNullOrEmpty(stackTrace)) return false;

        return stackTrace.Contains("S2P2") || stackTrace.Contains("BossActionStateBase") ||
            stackTrace.Contains("BossController") || stackTrace.Contains("MotionCurves");
    }

    /// <summary>Play中に追加でロードされたシーンの設定を記録します。</summary>
    /// <param name="scene">ロードされたシーン。</param>
    /// <param name="mode">シーンロード方式。</param>
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (m_isCapturing && EditorApplication.isPlaying)
            S2P2GroundSettingsSnapshotEditor.Capture(scene);
    }

    /// <summary>バッファへ1件追加し、上限を超えた古いログを省略します。</summary>
    /// <param name="entry">保存するログ1件。</param>
    private static void AddEntry(string entry)
    {
        // 新しいログを末尾へ追加します。
        m_entries.Enqueue(entry);
        m_bufferCharacters += entry.Length;

        // 最新の失敗理由が残るように古いログから削除します。
        while (m_entries.Count > MAX_ENTRIES || m_bufferCharacters > MAX_BUFFER_CHARACTERS)
        {
            m_bufferCharacters -= m_entries.Dequeue().Length;
            ++m_droppedEntries;
        }
    }

    /// <summary>停止済みの最新実行を、書き出し用のテキストとして構成します。</summary>
    /// <returns>メタデータと時系列ログ。</returns>
    public static string CreateReport()
    {
        // 記録された実行の範囲と、上限により省略された情報を明記します。
        var report = new StringBuilder();
        report.AppendLine("OVER GRIND / Boss2 P2 地上行動診断ログ");
        report.AppendLine($"Unity: {Application.unityVersion}");
        report.AppendLine($"開始日時: {m_startTime}");
        report.AppendLine($"終了日時: {m_endTime}");
        report.AppendLine($"開始シーン: {m_scene}");
        report.AppendLine($"保持件数: {m_entries.Count}");
        report.AppendLine($"省略件数: {m_droppedEntries}");
        report.AppendLine("対象: 有効なP2診断の直接記録（Consoleとは独立）および関連警告／エラー");
        report.AppendLine();

        // ConsoleのCollapseやClearとは独立して、記録順に出力します。
        if (m_entries.Count == 0)
            report.AppendLine("対象ログなし。GroundParametersの診断有効・実行ログ記録の設定とPhase2の実行状況を確認してください。");

        foreach (string entry in m_entries)
        {
            report.AppendLine(entry);
            report.AppendLine();
        }

        return report.ToString();
    }

    /// <summary>Editorのドメインリロードに備え、直近の記録をSessionStateに退避します。</summary>
    private static void SaveSession()
    {
        // 自動的に出力用ファイルを作らず、Editorセッション内だけに退避します。
        try
        {
            var snapshot = new Snapshot(m_entries.ToArray(), m_droppedEntries, m_isCapturing,
                m_startTime, m_endTime, m_scene);
            SessionState.SetString(SESSION_KEY, JsonUtility.ToJson(snapshot));
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Boss2 Log Export] 記録の一時退避に失敗しました: {exception.Message}");
        }
    }

    /// <summary>ドメインリロード前の直近実行を復元します。</summary>
    private static void RestoreSession()
    {
        // 初回起動時は未記録のまま待機します。
        string json = SessionState.GetString(SESSION_KEY, string.Empty);
        if (string.IsNullOrEmpty(json)) return;

        // 退避データから状態とログの順序を復元します。
        try
        {
            var snapshot = JsonUtility.FromJson<Snapshot>(json);
            if (snapshot == null) return;

            m_droppedEntries = snapshot.DroppedEntries;
            m_isCapturing = snapshot.IsCapturing;
            m_startTime = snapshot.StartTime;
            m_endTime = snapshot.EndTime;
            m_scene = snapshot.Scene;
            if (snapshot.Entries == null) return;

            foreach (string entry in snapshot.Entries)
            {
                if (!string.IsNullOrEmpty(entry)) AddEntry(entry);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Boss2 Log Export] 記録の復元に失敗しました: {exception.Message}");
        }
    }

    /// <summary>SessionStateへ退避する直近1回の実行データです。</summary>
    [Serializable]
    private sealed class Snapshot
    {
        // 時系列のログと記録メタデータ。
        [SerializeField] private string[] m_entries;
        [SerializeField] private int m_droppedEntries;
        [SerializeField] private bool m_isCapturing;
        [SerializeField] private string m_startTime;
        [SerializeField] private string m_endTime;
        [SerializeField] private string m_scene;

        /// <summary>保持ログ。</summary>
        public string[] Entries => m_entries;
        /// <summary>省略件数。</summary>
        public int DroppedEntries => m_droppedEntries;
        /// <summary>記録中か。</summary>
        public bool IsCapturing => m_isCapturing;
        /// <summary>開始日時。</summary>
        public string StartTime => m_startTime;
        /// <summary>終了日時。</summary>
        public string EndTime => m_endTime;
        /// <summary>開始シーン。</summary>
        public string Scene => m_scene;

        /// <summary>直近実行の退避データを生成します。</summary>
        /// <param name="entries">時系列のログ。</param>
        /// <param name="droppedEntries">省略件数。</param>
        /// <param name="isCapturing">記録中か。</param>
        /// <param name="startTime">開始日時。</param>
        /// <param name="endTime">終了日時。</param>
        /// <param name="scene">開始シーン。</param>
        public Snapshot(string[] entries, int droppedEntries, bool isCapturing,
            string startTime, string endTime, string scene)
        {
            m_entries = entries;
            m_droppedEntries = droppedEntries;
            m_isCapturing = isCapturing;
            m_startTime = startTime;
            m_endTime = endTime;
            m_scene = scene;
        }
    }
}
