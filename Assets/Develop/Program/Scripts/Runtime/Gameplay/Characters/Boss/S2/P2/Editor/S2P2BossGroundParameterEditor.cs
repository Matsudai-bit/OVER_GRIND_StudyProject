using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OverGrind.EditorUI;
using MotionCurves;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>地上行動を状態別のタブと区間別の折りたたみで編集します。</summary>
[CustomEditor(typeof(S2P2BossGroundParameterAsset))]
public sealed class S2P2BossGroundParameterEditor : Editor
{
    // 地上行動設定のタブ表示名。
    private static readonly string[] TABS = { "共通", "旋回", "接近", "踏みつけ", "ヘルプ" };
    // アニメーション区間の表示ラベル。
    private static readonly string[] PHASES = { "開始 · 0", "反復 · 1", "終了 · 2" };
    // 現在の設定タブ。
    private int m_tab;
    // 選択中の弱点破壊数。
    private int m_broken;
    // 選択中の踏みつけ脚。
    private int m_leg;
    // 検証用Controllerとレイヤー。アセットには保存しません。
    private RuntimeAnimatorController m_controller;
    private int m_layer;
    // Animator候補の選択支援。
    private readonly S2P2AnimatorSettingsEditorUtility m_choices = new();

    // Scene Viewの確認対象。Assetには保存しません。
    private S2P2BossGroundReferences m_previewTarget;

    /// <summary>Inspector開始時に対象候補を取得してScene描画を登録します。</summary>
    private void OnEnable()
    {
        FindPreviewTarget();
        SceneView.duringSceneGui += DrawScenePreview;
    }

    /// <summary>Inspector終了時にScene描画を解除します。</summary>
    private void OnDisable()
    {
        SceneView.duringSceneGui -= DrawScenePreview;
        SceneView.RepaintAll();
    }

    /// <summary>このAssetを使用するScene参照が一意の場合に自動選択します。</summary>
    private void FindPreviewTarget()
    {
        // Inspector開始時またはユーザー操作時のみ検索します。
        m_previewTarget = null;
        foreach (var ground in UnityEngine.Object.FindObjectsByType<S2P2BossGroundReferences>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (ground.Parameters != target || EditorUtility.IsPersistent(ground)) continue;
            if (m_previewTarget != null)
            {
                // 複数存在する場合はユーザー選択を優先します。
                m_previewTarget = null;
                return;
            }

            m_previewTarget = ground;
        }
    }

    /// <summary>選択されたScene参照の範囲を描画します。</summary>
    /// <param name="sceneView">描画対象Scene View。</param>
    private void DrawScenePreview(SceneView sceneView)
    {
        if (m_previewTarget != null && !EditorUtility.IsPersistent(m_previewTarget) &&
            m_previewTarget.Parameters == target && sceneView.drawGizmos)
            S2P2GroundRangeEditor.Draw(m_previewTarget);
    }

    /// <summary>地上行動の設定タブと検証結果を表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 地上行動", "クリップ単位で移動・回転・速度を調整します。");
        using (EditorUi.Card("Animator Controller · 任意の確認用", Tone.REFERENCE))
        {
            m_controller = (RuntimeAnimatorController)EditorGUILayout.ObjectField("検証用Controller",
                m_controller, typeof(RuntimeAnimatorController), false);
            m_layer = EditorGUILayout.IntField("検証Layer番号", m_layer);
            m_choices.Refresh(m_controller, m_layer);
        }

        DrawSceneTarget();
        m_tab = GUILayout.Toolbar(m_tab, TABS);
        switch (m_tab)
        {
            case 0: DrawCommon(); break;
            case 1: DrawTurn(); break;
            case 2: DrawApproach(); break;
            case 3: DrawStomp(); break;
            case 4: DrawHelp(); break;
        }
        if (serializedObject.ApplyModifiedProperties()) SceneView.RepaintAll();
        DrawValidation();
    }

    /// <summary>Scene Viewで確認するPhaseRootの選択欄を表示します。</summary>
    private void DrawSceneTarget()
    {
        using (EditorUi.Card("Scene View · 確認対象", Tone.REFERENCE))
        {
            EditorGUI.BeginChangeCheck();
            m_previewTarget = (S2P2BossGroundReferences)EditorGUILayout.ObjectField("Phase2Root",
                m_previewTarget, typeof(S2P2BossGroundReferences), true);
            bool changed = EditorGUI.EndChangeCheck();

            if (EditorUi.Button("このAssetを使用する対象を検索", Tone.BASIC))
            {
                FindPreviewTarget();
                changed = true;
            }

            if (m_previewTarget == null)
                EditorUi.Note("Scene側のGroundReferencesを指定してください。複数候補は手動で選択します。");
            else if (m_previewTarget.Parameters != target || EditorUtility.IsPersistent(m_previewTarget))
                EditorUi.Status("Scene上でこのAssetを使用するPhase2Rootを指定してください。", Tone.WARNING);
            else if (m_previewTarget.GetComponent<BossPhaseReferences>()?.Origin == null)
                EditorUi.Status("BossPhaseReferencesのOriginが未設定です。", Tone.ERROR);
            else EditorUi.Note("Scene ViewのGizmosをONにすると変更が即時反映されます。");

            if (changed) SceneView.RepaintAll();
        }
    }

    /// <summary>Animator共通設定と物理・NavMesh設定を描画します。</summary>
    private void DrawCommon()
    {
        // 「Animator」の設定項目を描画します。
        using (EditorUi.Card("Animator", Tone.BASIC))
        {
            EditorUi.Property(serializedObject, "m_phaseParameter", "PhaseのInt名");
            m_choices.DrawTrigger(serializedObject.FindProperty("m_advanceTrigger"), "区間更新Trigger");
            EditorUi.Number(serializedObject.FindProperty("m_segmentWatchdog"), "異常時上限 (s)", 0.1f);
            EditorUi.Note("通常の終了判定にはAnimatorの再生時刻を使用します。");
        }

        // 「NavMesh / 物理終端」の設定項目を描画します。
        using (EditorUi.Card("NavMesh / 物理終端", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_preflightSamples", "予測分割数");
            var tolerance = serializedObject.FindProperty("m_footprintTolerance");
            var sample = serializedObject.FindProperty("m_footprintSampleDistance");
            EditorUi.Number(tolerance, "Footprint水平許容誤差 (m)", 0f);
            EditorUi.Number(sample, "NavMesh探索半径 (m)", 0.1f);
            if (sample.floatValue < tolerance.floatValue)
                EditorUi.Status("実際の探索半径は水平許容誤差以上に補正されます。", Tone.WARNING);
            EditorUi.Note("各頂点の水平許容誤差であり、物理終端許容誤差とは別です。探索半径は上下を含みます。");
            EditorUi.Number(serializedObject.FindProperty("m_positionTolerance"), "位置許容誤差 (m)", 0.001f);
            EditorUi.Number(serializedObject.FindProperty("m_rotationTolerance"), "回転許容誤差 (°)", 0.001f);
        }

        // 移動試行のデバッグ設定をひとまとめに表示します。
        using (EditorUi.Card("移動予測デバッグ", Tone.DETAIL))
        {
            EditorUi.Property(serializedObject, "m_showMotionPrediction", "予測線を表示");
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("m_showMotionPrediction").boolValue &&
                !serializedObject.FindProperty("m_showRejectedPoint").boolValue))
            {
                EditorUi.Number(serializedObject.FindProperty("m_predictionDisplaySeconds"), "表示時間 (s)", 0.1f);
            }
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("m_showMotionPrediction").boolValue))
            {
                EditorUi.Property(serializedObject, "m_showPredictionFootprint", "Footprintも表示");
            }

            EditorUi.Note("Play中のScene / Gameビュー（GizmosをON）の試行ごとに表示します。");
            EditorUi.Note("緑：検証通過 / 赤：失敗箇所（×） / 黄：失敗後の未検証経路 / 水色：開始位置");
        }

        // 各表示を独立して調整できます。
        using (EditorUi.Card("Scene View · 範囲デバッグ", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_showStompRange", "黄：踏みつけ可能範囲");
            EditorUi.Property(serializedObject, "m_showStompAngle", "橙：踏みつけ可能角度");
            EditorUi.Property(serializedObject, "m_showPlayerDistance", "白：OriginからPlayerまでの水平距離");
            EditorUi.Property(serializedObject, "m_showFootprintOutline", "水色：Footprint底面輪郭");
            EditorUi.Property(serializedObject, "m_showFootprintTolerance", "緑/赤：頂点の水平許容誤差");
            EditorUi.Property(serializedObject, "m_showPositionTolerance", "紫：物理終端の位置許容誤差（Play中）");
            EditorUi.Property(serializedObject, "m_showRejectedPoint", "赤：NavMesh検証拒否地点（Play中）");
            EditorUi.Note("拒否地点は予測線OFFでも表示。表示時間は上の予測線設定と共通です。");
        }

        // ログは通常の進行と失敗理由を区別し、Consoleから絞り込めるようにします。
        using (EditorUi.Card("地上行動ログ", Tone.DETAIL))
        {
            EditorUi.Property(serializedObject, "m_enableGroundDiagnostics", "診断機能を有効にする");
            bool enabled = serializedObject.FindProperty("m_enableGroundDiagnostics").boolValue;
            using (new EditorGUI.DisabledScope(!enabled))
            {
                EditorUi.Property(serializedObject, "m_showGroundActionLog", "Consoleへ出力");
                EditorUi.Property(serializedObject, "m_recordGroundActionLog", "直近の実行ログを記録");
                EditorUi.Property(serializedObject, "m_diagnosticCategories", "詳細診断カテゴリ");
            }

            EditorUi.Note("Consoleと記録は独立します。通常の状態変化に加えて、カテゴリで詳細診断を選択できます。");
            EditorUi.Note("通常Buildでは追加診断を実行しません。既存の必須エラー・安全検証は診断OFFでも維持されます。");

            DrawLatestLogExport();
        }
    }

    /// <summary>直近1回のPlay Modeログの状態と出力操作を表示します。</summary>
    private static void DrawLatestLogExport()
    {
        // 記録中・出力可能・未記録を区別し、操作できない理由を表示します。
        bool isPlaying = EditorApplication.isPlayingOrWillChangePlaymode || S2P2GroundLogRecorder.IsCapturing;
        bool canExport = !isPlaying && S2P2GroundLogRecorder.HasCompletedRun;
        if (isPlaying)
        {
            EditorUi.Status("Play Mode中：記録ONの対象を保持します。停止後に出力できます。", Tone.REFERENCE);
        }
        else if (canExport)
        {
            int count = S2P2GroundLogRecorder.EntryCount;
            EditorUi.Status($"直前の実行：{count}件 / 開始 {S2P2GroundLogRecorder.StartTime}",
                count > 0 ? Tone.SUCCESS : Tone.WARNING);
            if (count == 0)
                EditorUi.Note("対象ログがありません。地上行動ログの設定とP2の実行状況を確認してください。");
            if (S2P2GroundLogRecorder.DroppedEntries > 0)
                EditorUi.Status($"保持上限により古いログ {S2P2GroundLogRecorder.DroppedEntries} 件を省略しています。", Tone.WARNING);
        }
        else
        {
            EditorUi.Status("未記録：一度Play Modeで再現して停止してください。", Tone.REFERENCE);
        }

        // ファイル保存はボタン操作時のみ実行します。
        using (new EditorGUI.DisabledScope(!canExport))
        {
            if (EditorUi.Button("直前のログを出力 (.txt)", Tone.BASIC))
                ExportLatestLog();
        }

        EditorUi.Note("次回Play開始時に前回分を破棄します。Unityを閉じる前に必要なログを出力してください。");
    }

    /// <summary>保存先を選択して、直近1回のPlay Modeログをテキストファイルへ出力します。</summary>
    private static void ExportLatestLog()
    {
        // 記録中に実行されないよう、操作直前にも確認します。
        if (EditorApplication.isPlayingOrWillChangePlaymode || !S2P2GroundLogRecorder.HasCompletedRun)
            return;

        // 保存先はユーザーが選択します。キャンセル時は何も書き込みません。
        string fileName = $"S2P2_GroundTrace_{DateTime.Now:yyyyMMdd_HHmmss}";
        string path = EditorUtility.SaveFilePanel("直前の地上行動ログを出力",
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), fileName, "txt");
        if (string.IsNullOrEmpty(path)) return;

        // 日本語をWindowsでも読み取りやすいUTF-8 BOM付きで保存します。
        try
        {
            File.WriteAllText(path, S2P2GroundLogRecorder.CreateReport(), new UTF8Encoding(true));
        }
        catch (Exception exception)
        {
            EditorUtility.DisplayDialog("ログ出力失敗", exception.Message, "閉じる");
            return;
        }

        // 成功後に保存先を確認できるようにします。
        if (EditorUtility.DisplayDialog("ログ出力完了", $"保存先:\n{path}", "保存先を表示", "閉じる"))
            EditorUtility.RevealInFinder(path);
    }

    /// <summary>左右旋回のクリップと回転量関連設定を描画します。</summary>
    private void DrawTurn()
    {
        using (EditorUi.Card("方向転換", Tone.BASIC))
        {
            EditorUi.Property(serializedObject, "m_maxTurnLoops", "最大反復回数");
            EditorUi.Percent(serializedObject.FindProperty("m_maxTurnReduction"), "回転角の最大縮小率");
            EditorUi.Note("基本角度・許容角度は既存のStateParametersに設定します。");
            DrawSegment(serializedObject.FindProperty("m_turnLeftStart"), "左 · 開始", true);
            DrawSegment(serializedObject.FindProperty("m_turnLeftLoop"), "左 · 反復");
            DrawSegment(serializedObject.FindProperty("m_turnRightStart"), "右 · 開始", true);
            DrawSegment(serializedObject.FindProperty("m_turnRightLoop"), "右 · 反復");
        }
    }

    /// <summary>弱点破壊本数別の接近設定を描画します。</summary>
    private void DrawApproach()
    {
        using (EditorUi.Card("踏みつけ接近", Tone.DETAIL))
        {
            EditorUi.Number(serializedObject.FindProperty("m_stompRange"), "攻撃可能距離 (m)", 0.1f);
            EditorUi.Property(serializedObject, "m_maxApproachLoops", "最大反復回数");
            m_broken = GUILayout.Toolbar(m_broken, new[] { "0本", "1本", "2本", "3本" });
            DrawSet(serializedObject.FindProperty("m_approach" + m_broken));
        }
    }

    /// <summary>左右前脚の踏みつけ設定を描画します。</summary>
    private void DrawStomp()
    {
        using (EditorUi.Card("左右の踏みつけ", Tone.REFERENCE))
        {
            m_leg = GUILayout.Toolbar(m_leg, new[] { "左前脚 FL", "右前脚 FR" });
            DrawSet(serializedObject.FindProperty(m_leg == 0 ? "m_stompFL" : "m_stompFR"));
            EditorUi.Note("開始クリップの着地イベントで足裏判定と独立波を発生させます。静止区間では曲線を省略できます。");
        }
    }

    /// <summary>モーションセットの速度倍率と3区間を描画します。</summary>
    /// <param name="property">モーションセットのSerializedProperty。</param>
    private void DrawSet(SerializedProperty property)
    {
        // 現在の設定と操作用コントロールを描画します。
        EditorGUILayout.PropertyField(property.FindPropertyRelative("m_speedMultiplier"), new GUIContent("全区間の速度倍率"));
        DrawSegment(property.FindPropertyRelative("m_start"), PHASES[0], true);
        DrawSegment(property.FindPropertyRelative("m_loop"), PHASES[1]);
        DrawSegment(property.FindPropertyRelative("m_end"), PHASES[2]);
    }

    /// <summary>区間のアニメーション、変位、曲線設定を描画します。</summary>
    /// <param name="segment">区間データのSerializedProperty。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="isStart">行動の開始区間か。</param>
    private void DrawSegment(SerializedProperty segment, string label, bool isStart = false)
    {
        // 区間ごとに折りたたみできるInspectorを表示します。
        segment.isExpanded = EditorGUILayout.Foldout(segment.isExpanded, label, true);
        if (!segment.isExpanded) return;
        using (new EditorGUI.IndentLevelScope())
        {
            // アニメーションと移動・回転カーブの設定をまとめて編集します。
            if (isStart)
            {
                m_choices.DrawTrigger(segment.FindPropertyRelative("m_startTrigger"), "開始Trigger");
            }
            else
            {
                EditorUi.Note("ActionPhaseと共通の区間更新Triggerで遷移します。");
            }
            m_choices.DrawState(segment.FindPropertyRelative("m_stateIdentifier"), "監視State / Tag");
            DrawField(segment, "m_speed", "区間速度倍率");
            DrawField(segment, "m_curve", "位置・回転曲線");
            DrawField(segment, "m_translation", "移動量 XYZ (m)");
            DrawField(segment, "m_euler", "回転量 XYZ (°)");
            DrawField(segment, "m_positionExcursionScale", "位置往復変位倍率");
            DrawField(segment, "m_rotationExcursionScale", "回転往復変位倍率");

            // カーブの参照変位を必要に応じて区間の移動量・回転量へコピーします。
            var curve = segment.FindPropertyRelative("m_curve").objectReferenceValue as MotionCurveAsset;
            using (new EditorGUI.DisabledScope(curve == null))
            {
                if (EditorUi.Button("Maya / 曲線の参照変位を反映", Tone.REFERENCE) && curve != null)
                {
                    segment.FindPropertyRelative("m_translation").vector3Value = curve.ReferenceTranslation;
                    segment.FindPropertyRelative("m_euler").vector3Value = curve.ReferenceEuler;
                }
            }
        }
    }

    /// <summary>子プロパティを指定したラベルで描画します。</summary>
    /// <param name="parent">表示する子項目を持つSerializedProperty。</param>
    /// <param name="name">対象のプロパティ名。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    private static void DrawField(SerializedProperty parent, string name, string label) =>
        EditorGUILayout.PropertyField(parent.FindPropertyRelative(name), new GUIContent(label));

    /// <summary>地上行動の各区間を検証し不足項目を集約して表示します。</summary>
    private void DrawValidation()
    {
        var asset = (S2P2BossGroundParameterAsset)target;
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(asset.PhaseParameter) || string.IsNullOrWhiteSpace(asset.AdvanceTrigger))
        {
            errors.Add("共通: Phase名または区間更新Triggerが未設定");
        }

        Validate(asset.GetTurn(false, true), "左旋回開始", true, errors, true);
        Validate(asset.GetTurn(false, false), "左旋回反復", true, errors);
        Validate(asset.GetTurn(true, true), "右旋回開始", true, errors, true);
        Validate(asset.GetTurn(true, false), "右旋回反復", true, errors);
        for (int i = 0; i < 4; ++i) ValidateSet(asset.GetApproach(i), $"破壊{i}本移動", true, errors);
        ValidateSet(asset.GetStomp(S2P2WeakCableId.FL), "左踏みつけ", false, errors);
        ValidateSet(asset.GetStomp(S2P2WeakCableId.FR), "右踏みつけ", false, errors);

        // 必要な参照と処理条件を確認します。
        if (errors.Count == 0) EditorUi.Status("全区間の必須データ設定済み（Animator/Sceneの実接続は別途確認）", Tone.SUCCESS);
        else
        {
            EditorUi.Status($"未設定・無効な区間 {errors.Count} 件", Tone.WARNING);

            // 大量の警告は下部の折りたたみで確認できます。
            m_showErrors = EditorGUILayout.Foldout(m_showErrors, "設定不足の詳細", true);
            if (m_showErrors)
                foreach (string error in errors) EditorGUILayout.HelpBox(error, MessageType.Warning);
        }
    }

    // 検証エラーの表示状態。
    private bool m_showErrors;

    /// <summary>モーションセットの有効性と各区間の設定を検証します。</summary>
    /// <param name="set">検証するモーションセット。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="requireCurve">MotionCurveの登録を必須とするか。</param>
    /// <param name="errors">検証中に見つけたエラーを追加する一覧。</param>
    private static void ValidateSet(S2P2GroundMotionSet set, string label, bool requireCurve, List<string> errors)
    {
        // 必要な参照と処理条件を確認します。
        if (set == null) { errors.Add(label + ": 未設定"); return; }
        if (!MotionCurveAxis.IsFinite(set.SpeedMultiplier) || set.SpeedMultiplier <= 0f)
            errors.Add(label + ": 速度倍率が無効");
        Validate(set.Start, label + " / 開始", requireCurve, errors, true);
        Validate(set.Loop, label + " / 反復", requireCurve, errors);
        Validate(set.End, label + " / 終了", requireCurve, errors);
    }

    /// <summary>指定区間の設定有無とデータの有効性を検証します。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="requireCurve">MotionCurveの登録を必須とするか。</param>
    /// <param name="errors">検証中に見つけたエラーを追加する一覧。</param>
    /// <param name="isStart">開始Triggerを必要とする区間か。</param>
    private static void Validate(S2P2GroundMotionSegment segment, string label, bool requireCurve, List<string> errors, bool isStart = false)
    {
        // 必要な参照と処理条件を確認します。
        if (segment == null) { errors.Add(label + ": 未設定"); return; }
        if (isStart && string.IsNullOrWhiteSpace(segment.StartTrigger))
            errors.Add(label + ": 開始Triggerが未設定");
        if (!segment.TryValidate(segment.Euler, requireCurve, out string error)) errors.Add(label + ": " + error);
    }

    /// <summary>地上行動パラメータの設定手順と調整時の注意を描画します。</summary>
    private static void DrawHelp()
    {
        // 現在の設定と操作用コントロールを描画します。
        EditorUi.ManualSection("設定手順", Tone.BASIC,
            "Phase2RootにGroundReferencesを追加してこのAssetを登録します。",
            "AnimatorにInt ActionPhase・開始Trigger・ActionAdvance Triggerを作成し、監視State名/Tagを登録します。",
            "全区間のLoop TimeをOFFにし、区間遷移はActionAdvanceとPhaseを条件にします。Has Exit TimeはOFF（末端はコードで待機）。",
            "MotionCurveEditorからフレーム/秒単位で編集・プレビューしたAssetを登録します。");
        EditorUi.ManualSection("Scene Viewで距離・許容誤差を調整", Tone.REFERENCE,
            "確認対象にこのAssetを使用するPhase2Rootを指定し、Scene ViewのGizmosをONにします。Phase2Rootを直接選択しても確認できます。",
            "共通タブでFootprint水平許容誤差を調整します。緑は範囲内、赤は範囲外または投影不能、灰色は未評価です。",
            "接近タブの攻撃可能距離はOriginを基準とした水平距離です。正面角度は既存StateParametersを参照します。",
            "Play中は再生要求済みの物理目標に位置許容誤差の球、経路検証の拒否地点に赤い円と立ち上がり線を表示します。",
            "許容誤差1.5m、探索半径5mから調整してください。NavMesh境界や穴のRaycastは維持します。");
        EditorUi.ManualSection("ログのファイル出力", Tone.REFERENCE,
            "共通タブで診断機能と直近の実行ログ記録をONにし、Play Modeで問題を再現します。Console出力は必要な場合だけONにできます。",
            "Play Mode停止後、直前のログを出力ボタンから保存先を選びます。自動保存は行いません。",
            "次回のPlay開始で前回分は破棄されます。必要なログは先に保存してください。");
        EditorUi.ManualSection("調整時の注意", Tone.WARNING,
            "旋回LoopのY回転は既存StateParametersの基本角度から計算されます。",
            "接近の1Loop移動量はアニメーションの歩幅に合わせます。途中で縮小・打ち切りません。",
            "踏みつけの初期距離などは仮値です。実素材・ステージに合わせて調整してください。");
    }
}
