using System;
using System.Collections.Generic;
using MotionCurves;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>保存済みScene/Assetに変更を加えず、地上行動のデータ契約を検証します。</summary>
public static class S2P2GroundCheckEditor
{
    // Editorでのメニュー登録先。
    private const string MENU = "Tools/OVER GRIND/Boss2/P2/Run Ground Action Checks";

    /// <summary>地上行動チェックのレポートウィンドウを開きます。</summary>
    [MenuItem(MENU)]
    private static void RunChecks() => EditorCheckReportEditor.Open("Boss2 P2 Ground Action Checks", Collect);

    /// <summary>Play Mode外でチェックを実行できるか確認します。</summary>
    /// <returns>true：Play Modeへの移行中でも実行中でもありません。false：実行を許可しない状態です。</returns>
    [MenuItem(MENU, true)]
    private static bool CanRunChecks() => !EditorApplication.isPlayingOrWillChangePlaymode;

    /// <summary>各検証項目を実行し個別の結果を収集します。</summary>
    /// <returns>実行した各検証の結果一覧。</returns>
    private static List<EditorCheckReportEditor.Result> Collect()
    {
        var results = new List<EditorCheckReportEditor.Result>();
        EditorCheckReportEditor.Check(results, "アニメーション区間値と足裏イベントID", CheckIds);
        EditorCheckReportEditor.Check(results, "Triggerの再生開始・同一State反復の判定", CheckTriggerEntry);
        EditorCheckReportEditor.Check(results, "弱点数・踏みつけ脚別モーション設定", CheckMotionSets);
        EditorCheckReportEditor.Check(results, "地上行動履歴と連続踏みつけ禁止", CheckHistory);
        EditorCheckReportEditor.Check(results, "リングの未設定・不正値検証", CheckWaveParameters);

        // 処理結果を呼び出し元へ返します。
        return results;
    }

    /// <summary>アニメーション区間値と足裏攻撃識別子の契約を検証します。</summary>
    private static void CheckIds()
    {
        Require((int)S2P2GroundAnimationPhase.START == 0 &&
            (int)S2P2GroundAnimationPhase.LOOP == 1 && (int)S2P2GroundAnimationPhase.END == 2, "Phase値");
        for (int i = 0; i < 4; ++i)
            Require(S2P2GroundAttackSession.IsFootAttack((S2P2BossAttackType)i), "足裏ID");
        Require(!S2P2GroundAttackSession.IsFootAttack(S2P2BossAttackType.STOMP_FL) &&
            !S2P2GroundAttackSession.IsFootAttack(S2P2BossAttackType.CHARGE), "攻撃種類を混在させない");
    }

    /// <summary>Trigger要求前の終了済みStateを、新しい反復と誤認しないことを検証します。</summary>
    private static void CheckTriggerEntry()
    {
        // 遷移先が一致しない間や、旧Stateが末端に残っている間は開始待ちです。
        Require(!AnimatorTriggerPlayback.IsNewEntry(false, true, false, 0.1f, 1f), "別Stateでは開始しない");
        Require(!AnimatorTriggerPlayback.IsNewEntry(true, false, true, 1.1f, 1f), "終了済みStateを再利用しない");

        // 同一Stateでも、自己遷移開始または時刻リセットを確認できれば新しい区間です。
        Require(AnimatorTriggerPlayback.IsNewEntry(true, true, true, 0.1f, 1f), "自己遷移の開始");
        Require(AnimatorTriggerPlayback.IsNewEntry(true, false, true, 0.1f, 1f), "再生時刻のリセット");
        Require(AnimatorTriggerPlayback.IsNewEntry(true, false, false, 0.1f, 1f), "別Stateからの新規再生");
        Require(!AnimatorTriggerPlayback.HasParameter(null, "Idle", AnimatorControllerParameterType.Trigger),
            "Animator未設定を拒否");
    }

    /// <summary>弱点破壊数別の独立した設定と未設定データの拒否を検証します。</summary>
    private static void CheckMotionSets()
    {
        var asset = ScriptableObject.CreateInstance<S2P2BossGroundParameterAsset>();
        try
        {
            // デフォルトの共通遷移パラメータと独立したモーションセットを確認します。
            Require(asset.PhaseParameter == "ActionPhase" && asset.AdvanceTrigger == "ActionAdvance", "区間遷移パラメータ");
            var sets = new HashSet<S2P2GroundMotionSet>();
            for (int i = 0; i < 4; ++i)
            {
                var set = asset.GetApproach(i);
                Require(set != null && sets.Add(set) && set.SpeedMultiplier == 1f, "弱点数別の独立した設定");
                Require(set.Start != set.Loop && set.Loop != set.End, "区間ごとの独立した設定");
            }
            Require(asset.GetApproach(4) == null, "全破壊時には接近しない");
            Require(asset.GetStomp(S2P2WeakCableId.FL) != asset.GetStomp(S2P2WeakCableId.FR), "左右の独立設定");
            Require(!asset.GetTurn(false, true).TryValidate(Vector3.zero, true, out _), "未設定の曲線を拒否");
        }
        finally { Object.DestroyImmediate(asset); }
    }

    /// <summary>地上行動の履歴と連続踏みつけ禁止を検証します。</summary>
    private static void CheckHistory()
    {
        var decision = ScriptableObject.CreateInstance<S2P2BossDecisionParameterAsset>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = new GameObject("Ground History Check");
            SceneManager.MoveGameObjectToScene(go, scene);
            var refs = go.AddComponent<S2P2BossGroundReferences>();
            Require(refs.LastGroundAction == S2P2BossActionId.NONE, "初期状態");
            refs.RecordStomp(S2P2WeakCableId.FL);
            Require(refs.PreviousStompLeg == S2P2WeakCableId.FL &&
                S2P2BossDecision.SelectGround(decision, refs.LastGroundAction, true, true, 0f)
                    == S2P2BossActionId.WALL_ATTACH, "連続踏みつけ禁止");
            refs.RecordWallAttach();
            Require(S2P2BossDecision.SelectGround(decision, refs.LastGroundAction, true, true, 0.79f)
                == S2P2BossActionId.STOMP, "壁行動後の確率");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(decision);
        }
    }

    /// <summary>波の攻撃参照と中空リング形状の有効性を検証します。</summary>
    private static void CheckWaveParameters()
    {
        var asset = ScriptableObject.CreateInstance<GroundShockwaveParameterAsset>();
        var id = ScriptableObject.CreateInstance<AttackIdentifier>();
        try
        {
            Require(!asset.TryValidate(out _), "未設定の攻撃を拒否");
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_attackIdentifier").objectReferenceValue = id;
            serialized.FindProperty("m_damage").intValue = 1;
            serialized.FindProperty("m_targetLayers").intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Require(asset.TryValidate(out _), "正常なリング設定");
            serialized.FindProperty("m_width").floatValue = asset.StartRadius;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Require(!asset.TryValidate(out _), "中空でない開始リングを拒否");
        }
        finally
        {
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(id);
        }
    }

    /// <summary>検証条件が満たされない場合に例外を送出します。</summary>
    /// <param name="condition">検証する条件。</param>
    /// <param name="message">表示・記録するメッセージ。</param>
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
