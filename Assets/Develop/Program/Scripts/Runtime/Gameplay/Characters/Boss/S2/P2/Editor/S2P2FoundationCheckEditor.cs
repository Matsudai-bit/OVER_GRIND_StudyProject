using System;
using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;

/// <summary>シーンやAssetを変更せずに、P2の基盤ロジックを確認するEditorチェックです。</summary>
public static class S2P2FoundationCheckEditor
{
    // Editorでのメニュー登録先。
    private const string MENU_PATH = "Tools/OVER GRIND/Boss2/P2/Run Foundation Checks";

    /// <summary>既定値で行動選択、優先度、ランダム候補の一巡を確認します。</summary>
    [MenuItem(MENU_PATH)]
    private static void RunChecks()
    {
        EditorCheckReportEditor.Open("Boss2 P2 Foundation Checks", CollectChecks);
    }

    /// <summary>各項目を独立して実行し、結果を返します。</summary>
    /// <returns>各チェックの成功・失敗と詳細をまとめた一覧。</returns>
    private static List<EditorCheckReportEditor.Result> CollectChecks()
    {
        var results = new List<EditorCheckReportEditor.Result>();
        var parameters = ScriptableObject.CreateInstance<S2P2BossDecisionParameterAsset>();
        try
        {
            EditorCheckReportEditor.Check(results, "地上行動選択", () => CheckGround(parameters));
            EditorCheckReportEditor.Check(results, "壁行動選択・フォールバック", () => CheckWall(parameters));
            EditorCheckReportEditor.Check(results, "割り込み優先度", CheckPriority);
            EditorCheckReportEditor.Check(results, "ShuffleBag 一巡抽選", CheckShuffleBag);
        }
        finally { UnityEngine.Object.DestroyImmediate(parameters); }

        // 処理結果を呼び出し元へ返します。
        return results;
    }

    /// <summary>地上行動の確率と連続踏みつけ禁止を確認します。</summary>
    /// <param name="parameters">行動に使用するパラメータアセット。</param>
    private static void CheckGround(S2P2BossDecisionParameterAsset parameters)
    {
        Require(S2P2BossDecision.SelectGround(parameters, S2P2BossActionId.NONE, true, true, 0.39f)
            == S2P2BossActionId.STOMP, "初回踏みつけ40%未満");
        Require(S2P2BossDecision.SelectGround(parameters, S2P2BossActionId.NONE, true, true, 0.4f)
            == S2P2BossActionId.WALL_ATTACH, "初回踏みつけ40%以上");
        Require(S2P2BossDecision.SelectGround(parameters, S2P2BossActionId.STOMP, true, true, 0f)
            == S2P2BossActionId.WALL_ATTACH, "踏みつけ連続禁止");
        Require(S2P2BossDecision.SelectGround(parameters, S2P2BossActionId.STOMP, true, false, 0f)
            == S2P2BossActionId.IDLE, "踏みつけ後に壁行動不可");
        Require(S2P2BossDecision.SelectGround(parameters, S2P2BossActionId.WALL_ATTACH, true, true, 0.79f)
            == S2P2BossActionId.STOMP, "壁行動後80%未満");
    }

    /// <summary>壁行動の順次抽選と全候補不可時のフォールバックを確認します。</summary>
    /// <param name="parameters">行動に使用するパラメータアセット。</param>
    private static void CheckWall(S2P2BossDecisionParameterAsset parameters)
    {
        Require(S2P2BossDecision.SelectWall(parameters, true, true, true, 0.3f, 0.9f, 0.5f)
            == S2P2BossActionId.CHILD_SPIDER_LAUNCH, "子蜘蛛が最優先抽選");
        Require(S2P2BossDecision.SelectWall(parameters, true, true, true, 0.5f, 0.64f, 0.5f)
            == S2P2BossActionId.WIRE_SHOCKWAVE, "電撃波が後続抽選");
        Require(S2P2BossDecision.SelectWall(parameters, true, true, true, 0.5f, 0.7f, 0.5f)
            == S2P2BossActionId.CHARGE, "突進が最後の候補");
        Require(S2P2BossDecision.SelectWall(parameters, false, true, false, 0.5f, 0.9f, 0.5f)
            == S2P2BossActionId.WIRE_SHOCKWAVE, "利用可能な残存行動");
        Require(S2P2BossDecision.SelectWall(parameters, false, false, false, 0f, 0f, 0f)
            == S2P2BossActionId.DROP, "全候補利用不可");
    }

    /// <summary>優先度の競合と同フレームの再要求を確認します。</summary>
    private static void CheckPriority()
    {
        Require(S2P2BossRequestPolicy.CanReplace(S2P2BossRequestPriority.NORMAL,
            S2P2BossRequestPriority.RECOIL, true), "Recoil > Normal");
        Require(S2P2BossRequestPolicy.CanReplace(S2P2BossRequestPriority.RECOIL,
            S2P2BossRequestPriority.DOWN, false), "Down > Recoil");
        Require(S2P2BossRequestPolicy.CanReplace(S2P2BossRequestPriority.DOWN,
            S2P2BossRequestPriority.PHASE_COMPLETION, true), "Completion > Down");
        Require(!S2P2BossRequestPolicy.CanReplace(S2P2BossRequestPriority.DOWN,
            S2P2BossRequestPriority.RECOIL, true), "Down中のRecoil抑止");
        Require(S2P2BossRequestPolicy.CanReplace(S2P2BossRequestPriority.RECOIL,
            S2P2BossRequestPriority.RECOIL, true), "同フレーム最後のRecoil");
    }

    /// <summary>シャッフルバッグが一巡するまで候補を重複しないことを確認します。</summary>
    private static void CheckShuffleBag()
    {
        var bag = new ShuffleBag<int>(new[] { 0, 1, 2, 3 }, new System.Random(42));
        for (int cycle = 0; cycle < 5; ++cycle)
        {
            var selected = new HashSet<int>();
            for (int index = 0; index < 4; ++index)
            {
                Require(bag.TryDraw(out int value) && selected.Add(value), "周回内候補重複なし");
            }
            Require(bag.RemainingCount == 0, "周回末端");
        }
        var empty = new ShuffleBag<int>(Array.Empty<int>());
        Require(!empty.TryDraw(out _), "候補なし");
    }

    /// <summary>不成立時は検証を停止し、項目を明示します。</summary>
    /// <param name="condition">成立条件。</param>
    /// <param name="message">検証内容。</param>
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[S2P2 Foundation] " + message);
    }
}
