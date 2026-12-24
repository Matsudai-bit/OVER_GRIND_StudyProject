#if UNITY_EDITOR

using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Prefab Variant移行ツールのデバッグログを管理します。
/// </summary>
internal static class PrefabVariantMigrationLogEditor
{
    private const string LOG_DIRECTORY_NAME = "PrefabMigrationLogs";

    // 現在のログセッション
    private static StringBuilder s_builder;

    // 現在の処理名
    private static string s_operationName = string.Empty;

    // 現在の対象Prefab Path
    private static string s_sourcePath = string.Empty;

    // 最新ログファイルPath
    private static string s_lastLogFilePath = string.Empty;

    /// <summary>
    /// ログセッションが有効か取得します。
    /// </summary>
    internal static bool IsActive =>
        s_builder != null;

    /// <summary>
    /// 最新ログファイルPathを取得します。
    /// </summary>
    internal static string LastLogFilePath =>
        !string.IsNullOrWhiteSpace(s_lastLogFilePath)
            ? s_lastLogFilePath
            : FindLatestLogFilePath();

    /// <summary>
    /// ログ保存フォルダPathを取得します。
    /// </summary>
    internal static string LogDirectoryPath =>
        GetLogDirectoryPath();

    /// <summary>
    /// 新しいログセッションを開始します。
    /// </summary>
    /// <param name="operationName">処理名。</param>
    /// <param name="sourcePath">対象Prefab Path。</param>
    internal static void BeginSession(
        string operationName,
        string sourcePath)
    {
        s_operationName =
            string.IsNullOrWhiteSpace(operationName)
                ? "UnknownOperation"
                : operationName.Trim();

        s_sourcePath =
            sourcePath ?? string.Empty;

        s_builder =
            new StringBuilder(4096);

        s_builder.AppendLine(
            "Prefab Variant Migration Tool - Debug Log");

        s_builder.AppendLine(
            "============================================================");

        s_builder.AppendLine(
            $"Timestamp     : {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");

        s_builder.AppendLine(
            $"Unity Version : {Application.unityVersion}");

        s_builder.AppendLine(
            $"Operation     : {s_operationName}");

        s_builder.AppendLine(
            $"Source Prefab : {s_sourcePath}");

        s_builder.AppendLine(
            "============================================================");

        s_builder.AppendLine();
    }

    /// <summary>
    /// 情報ログを追加します。
    /// </summary>
    /// <param name="category">カテゴリ。</param>
    /// <param name="message">内容。</param>
    internal static void Info(
        string category,
        string message)
    {
        Append(
            "INFO",
            category,
            message);
    }

    /// <summary>
    /// 警告ログを追加します。
    /// </summary>
    /// <param name="category">カテゴリ。</param>
    /// <param name="message">内容。</param>
    internal static void Warning(
        string category,
        string message)
    {
        Append(
            "WARN",
            category,
            message);
    }

    /// <summary>
    /// エラーログを追加します。
    /// </summary>
    /// <param name="category">カテゴリ。</param>
    /// <param name="message">内容。</param>
    internal static void Error(
        string category,
        string message)
    {
        Append(
            "ERROR",
            category,
            message);
    }

    /// <summary>
    /// 例外内容をログへ追加します。
    /// </summary>
    /// <param name="exception">例外。</param>
    internal static void WriteException(
        Exception exception)
    {
        if (exception == null)
        {
            return;
        }

        Error(
            "Exception",
            exception.ToString());
    }

    /// <summary>
    /// 現在のログをテキストファイルへ保存します。
    /// </summary>
    /// <param name="isSuccess">処理成功状態。</param>
    /// <param name="summary">処理結果概要。</param>
    /// <returns>保存したログファイルPath。</returns>
    internal static string EndSession(
        bool isSuccess,
        string summary)
    {
        if (s_builder == null)
        {
            return string.Empty;
        }

        s_builder.AppendLine();
        s_builder.AppendLine(
            "============================================================");

        s_builder.AppendLine(
            $"Result        : {(isSuccess ? "SUCCESS" : "FAILED")}");

        if (!string.IsNullOrWhiteSpace(summary))
        {
            s_builder.AppendLine(
                $"Summary       : {summary}");
        }

        s_builder.AppendLine(
            "============================================================");

        string logDirectory =
            GetLogDirectoryPath();

        Directory.CreateDirectory(
            logDirectory);

        string sourceName =
            string.IsNullOrWhiteSpace(s_sourcePath)
                ? "NoSource"
                : Path.GetFileNameWithoutExtension(s_sourcePath);

        string fileName =
            $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_"
            + $"{SanitizeFileName(s_operationName)}_"
            + $"{SanitizeFileName(sourceName)}.txt";

        string logFilePath =
            Path.Combine(
                logDirectory,
                fileName);

        File.WriteAllText(
            logFilePath,
            s_builder.ToString(),
            new UTF8Encoding(true));

        s_lastLogFilePath =
            logFilePath;

        s_builder =
            null;

        s_operationName =
            string.Empty;

        s_sourcePath =
            string.Empty;

        return logFilePath;
    }

    /// <summary>
    /// 現在のログセッションを破棄します。
    /// </summary>
    internal static void CancelSession()
    {
        s_builder =
            null;

        s_operationName =
            string.Empty;

        s_sourcePath =
            string.Empty;
    }

    /// <summary>
    /// ログ保存フォルダをExplorer/Finderで表示します。
    /// </summary>
    internal static void RevealLogDirectory()
    {
        string directory =
            GetLogDirectoryPath();

        Directory.CreateDirectory(
            directory);

        EditorUtility.RevealInFinder(
            directory);
    }

    /// <summary>
    /// 最新ログファイルをExplorer/Finderで表示します。
    /// </summary>
    internal static void RevealLastLogFile()
    {
        string latestLogFilePath =
            LastLogFilePath;

        if (string.IsNullOrWhiteSpace(
            latestLogFilePath)
            || !File.Exists(
                latestLogFilePath))
        {
            return;
        }

        EditorUtility.RevealInFinder(
            latestLogFilePath);
    }

    /// <summary>
    /// 1行のログを追加します。
    /// </summary>
    private static void Append(
        string level,
        string category,
        string message)
    {
        if (s_builder == null)
        {
            return;
        }

        string safeCategory =
            string.IsNullOrWhiteSpace(category)
                ? "General"
                : category.Trim();

        string safeMessage =
            message ?? string.Empty;

        s_builder.Append(
            $"[{DateTime.Now:HH:mm:ss.fff}] ");

        s_builder.Append(
            $"[{level}] ");

        s_builder.Append(
            $"[{safeCategory}] ");

        s_builder.AppendLine(
            safeMessage);
    }

    /// <summary>
    /// ログ保存フォルダPathを作成します。
    /// </summary>
    private static string GetLogDirectoryPath()
    {
        DirectoryInfo assetsDirectory =
            new DirectoryInfo(
                Application.dataPath);

        DirectoryInfo projectDirectory =
            assetsDirectory.Parent;

        if (projectDirectory == null)
        {
            return Path.Combine(
                Application.dataPath,
                LOG_DIRECTORY_NAME);
        }

        return Path.Combine(
            projectDirectory.FullName,
            LOG_DIRECTORY_NAME);
    }

    /// <summary>
    /// 保存済みログから最新ファイルを取得します。
    /// </summary>
    /// <returns>最新ログファイルPath。</returns>
    private static string FindLatestLogFilePath()
    {
        string directory =
            GetLogDirectoryPath();

        if (!Directory.Exists(directory))
        {
            return string.Empty;
        }

        string[] files =
            Directory.GetFiles(
                directory,
                "*.txt",
                SearchOption.TopDirectoryOnly);

        if (files.Length <= 0)
        {
            return string.Empty;
        }

        string latestFile =
            files[0];

        DateTime latestWriteTime =
            File.GetLastWriteTimeUtc(
                latestFile);

        for (int i = 1;
            i < files.Length;
            i++)
        {
            DateTime writeTime =
                File.GetLastWriteTimeUtc(
                    files[i]);

            if (writeTime <= latestWriteTime)
            {
                continue;
            }

            latestFile =
                files[i];

            latestWriteTime =
                writeTime;
        }

        return latestFile;
    }

    /// <summary>
    /// ファイル名に使用できない文字を置換します。
    /// </summary>
    private static string SanitizeFileName(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Unknown";
        }

        char[] invalidChars =
            Path.GetInvalidFileNameChars();

        StringBuilder builder =
            new StringBuilder(value.Length);

        for (int i = 0;
            i < value.Length;
            i++)
        {
            char character =
                value[i];

            bool isInvalid =
                false;

            for (int invalidIndex = 0;
                invalidIndex < invalidChars.Length;
                invalidIndex++)
            {
                if (character == invalidChars[invalidIndex])
                {
                    isInvalid =
                        true;

                    break;
                }
            }

            builder.Append(
                isInvalid
                    ? '_'
                    : character);
        }

        return builder.ToString();
    }
}

#endif
