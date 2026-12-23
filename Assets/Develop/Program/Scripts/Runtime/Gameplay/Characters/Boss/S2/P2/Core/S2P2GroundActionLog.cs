using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>P2地上行動の経過・中止理由をConsoleへ出力します。行動の制御は行いません。</summary>
internal static class S2P2GroundActionLog
{
    // Consoleで地上行動のログを絞り込むための共通識別子。
    private const string PREFIX = "[S2P2 GroundTrace]";

    /// <summary>状態変化・判定結果を通知します。</summary>
    /// <param name="owner">対象ボス。参照不足時はnullでも出力します。</param>
    /// <param name="source">出力元のStateまたは機能。</param>
    /// <param name="message">現在の状態と判定内容。</param>
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Info(BossController owner, string source, string message)
    {
        if (IsEnabled(owner))
        {
            Debug.Log(Format(owner, source, message), owner);
        }
    }

    /// <summary>失敗・中止・要求拒否の理由を通知します。</summary>
    /// <param name="owner">対象ボス。参照不足時はnullでも出力します。</param>
    /// <param name="source">出力元のStateまたは機能。</param>
    /// <param name="message">失敗箇所と理由。</param>
    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void Warn(BossController owner, string source, string message)
    {
        if (IsEnabled(owner))
        {
            Debug.LogWarning(Format(owner, source, message), owner);
        }
    }

    /// <summary>対象ボスのログ出力設定を確認します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <returns>true：出力ON、または設定参照を取得できません。false：出力OFFです。</returns>
    private static bool IsEnabled(BossController owner)
    {
        // 参照不足そのものを調査できるよう、設定が取得できない場合は表示します。
        if (owner == null || owner.PhaseController == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<S2P2BossGroundReferences>(out var ground) ||
            ground == null || ground.Parameters == null)
        {
            return true;
        }

        return ground.Parameters.ShowGroundActionLog;
    }

    /// <summary>対象・フレーム・出力元を含むメッセージを構成します。</summary>
    /// <param name="owner">対象ボス。</param>
    /// <param name="source">出力元。</param>
    /// <param name="message">通知内容。</param>
    /// <returns>Console用のメッセージ。</returns>
    private static string Format(BossController owner, string source, string message)
    {
        // 複数個体・繰り返し試行でも時系列を追える形式に統一します。
        string boss = owner != null ? $"{owner.name}#{owner.GetInstanceID()}" : "Boss未取得";
        return $"{PREFIX} [{boss}] [Frame={Time.frameCount}] [{source}] {message}";
    }
}
