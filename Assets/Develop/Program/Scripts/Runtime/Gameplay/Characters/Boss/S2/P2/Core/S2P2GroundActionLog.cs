using System;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>P2地上行動の診断をConsoleとEditor記録へ独立して通知します。</summary>
public static class S2P2GroundActionLog
{
    /// <summary>診断ログの共通識別子。</summary>
    public const string PREFIX = "[S2P2 GroundTrace]";

    /// <summary>記録を有効にした診断ログを通知します。Consoleの状態には依存しません。</summary>
    public static event Action<string, string, LogType> Recorded;

    /// <summary>状態変化・判定結果を通知します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <param name="source">出力元。</param>
    /// <param name="message">判定内容。</param>
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Info(BossController owner, string source, string message)
    {
        Emit(FindSettings(owner), owner, source, message, LogType.Log);
    }

    /// <summary>失敗・中止・要求拒否の理由を通知します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <param name="source">出力元。</param>
    /// <param name="message">失敗箇所と理由。</param>
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Warn(BossController owner, string source, string message)
    {
        Emit(FindSettings(owner), owner, source, message, LogType.Warning);
    }

    /// <summary>指定カテゴリの詳細診断を使用するか。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <param name="category">確認するカテゴリ。</param>
    /// <returns>true：診断可能。false：無効または設定なし。</returns>
    public static bool IsDetailEnabled(BossController owner, S2P2GroundDiagnosticCategory category)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        return IsDetailEnabled(FindSettings(owner), category);
#else
        return false;
#endif
    }

    /// <summary>指定の設定で詳細診断を使用するか。</summary>
    /// <param name="settings">地上行動設定。</param>
    /// <param name="category">確認するカテゴリ。</param>
    /// <returns>true：診断可能。false：無効または設定なし。</returns>
    public static bool IsDetailEnabled(S2P2BossGroundParameterAsset settings, S2P2GroundDiagnosticCategory category)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        return settings != null && settings.EnableGroundDiagnostics &&
            (settings.ShowGroundActionLog || settings.RecordGroundActionLog) &&
            (settings.DiagnosticCategories & category) != 0;
#else
        return false;
#endif
    }

    /// <summary>カテゴリを選択した詳細情報を通知します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <param name="category">診断カテゴリ。</param>
    /// <param name="source">出力元。</param>
    /// <param name="message">詳細内容。</param>
    /// <param name="warning">true：警告。false：通常ログ。</param>
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Detail(BossController owner, S2P2GroundDiagnosticCategory category, string source,
        string message, bool warning = false)
    {
        var settings = FindSettings(owner);
        if (IsDetailEnabled(settings, category))
            Emit(settings, owner, source, message, warning ? LogType.Warning : LogType.Log);
    }

    /// <summary>Editorで取得した実際の設定とController構成を通知します。</summary>
    /// <param name="settings">対象の地上行動設定。</param>
    /// <param name="context">Inspectorで選択できる対象。</param>
    /// <param name="message">構成情報。</param>
    /// <param name="warning">設定不備の警告か。</param>
    [Conditional("UNITY_EDITOR")]
    public static void Snapshot(S2P2BossGroundParameterAsset settings, UnityEngine.Object context,
        string message, bool warning = false)
    {
        if (IsDetailEnabled(settings, S2P2GroundDiagnosticCategory.SETTINGS))
            Emit(settings, context, "Settings", message, warning ? LogType.Warning : LogType.Log);
    }

    /// <summary>現在のPhaseまたは未初期化のボス階層から設定を取得します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <returns>設定Asset。未取得時はnull。</returns>
    private static S2P2BossGroundParameterAsset FindSettings(BossController owner)
    {
        if (owner == null) return null;

        // PhaseRoot初期化前でも設定を参照します。
        if (owner.PhaseController != null &&
            owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) &&
            ground != null && ground.Parameters != null)
            return ground.Parameters;

        return owner.GetComponentInChildren<S2P2BossGroundReferences>(true)?.Parameters;
    }

    /// <summary>有効な出力先へ同一の診断を配信します。</summary>
    /// <param name="settings">地上行動設定。</param>
    /// <param name="context">対象ボスまたは設定の参照。</param>
    /// <param name="source">出力元。</param>
    /// <param name="message">診断内容。</param>
    /// <param name="type">重大度。</param>
    private static void Emit(S2P2BossGroundParameterAsset settings, UnityEngine.Object context,
        string source, string message, LogType type)
    {
        // 設定未取得の基本診断は従来通りConsoleに残します。
        if (settings != null && !settings.EnableGroundDiagnostics) return;
        bool console = settings == null || settings.ShowGroundActionLog;
        bool record = settings != null && settings.RecordGroundActionLog;

        if (!console && !record) return;

        // フレームと対象を共通の形式で通知し、Console経由の二重記録を防ぎます。
        string target = context != null ? $"{context.name}#{context.GetInstanceID()}" : "Boss未取得";
        string formatted = $"{PREFIX} [{target}] [Frame={Time.frameCount}] [{source}] {message}";
#if UNITY_EDITOR
        if (record && Recorded != null)
            Recorded.Invoke(formatted, type == LogType.Log ? string.Empty : StackTraceUtility.ExtractStackTrace(), type);
#endif
        if (console)
        {
            if (type == LogType.Warning) Debug.LogWarning(formatted, context);
            else Debug.Log(formatted, context);
        }
    }
}
