using System.Collections.Generic;
using OverGrind.EditorUI;
using MotionCurves;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>地上行動を状態別のタブと区間別の折りたたみで編集します。</summary>
[CustomEditor(typeof(S2P2BossGroundParameterAsset))]
public sealed class S2P2BossGroundParameterEditor : Editor
{
    private static readonly string[] TABS = { "共通", "旋回", "接近", "踏みつけ", "ヘルプ" };
    private static readonly string[] PHASES = { "開始 · 0", "反復 · 1", "終了 · 2" };
    private int m_tab;
    private int m_broken;
    private int m_leg;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorUi.Title("P2 地上行動", "クリップ単位で移動・回転・速度を調整します。");
        m_tab = GUILayout.Toolbar(m_tab, TABS);
        switch (m_tab)
        {
            case 0: DrawCommon(); break;
            case 1: DrawTurn(); break;
            case 2: DrawApproach(); break;
            case 3: DrawStomp(); break;
            case 4: DrawHelp(); break;
        }
        serializedObject.ApplyModifiedProperties();
        DrawValidation();
    }

    private void DrawCommon()
    {
        using (EditorUi.Card("Animator", Tone.BASIC))
        {
            EditorUi.Property(serializedObject, "m_phaseParameter", "PhaseのInt名");
            EditorUi.Number(serializedObject.FindProperty("m_segmentWatchdog"), "異常時上限 (s)", 0.1f);
            EditorUi.Note("通常の終了判定にはAnimatorの再生時刻を使用します。");
        }
        using (EditorUi.Card("NavMesh / 物理終端", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_preflightSamples", "予測分割数");
            EditorUi.Number(serializedObject.FindProperty("m_positionTolerance"), "位置許容誤差 (m)", 0.001f);
            EditorUi.Number(serializedObject.FindProperty("m_rotationTolerance"), "回転許容誤差 (°)", 0.001f);
        }
    }

    private void DrawTurn()
    {
        using (EditorUi.Card("方向転換", Tone.BASIC))
        {
            EditorUi.Property(serializedObject, "m_maxTurnLoops", "最大反復回数");
            EditorUi.Percent(serializedObject.FindProperty("m_maxTurnReduction"), "回転角の最大縮小率");
            EditorUi.Note("基本角度・許容角度は既存のStateParametersに設定します。");
            DrawSegment(serializedObject.FindProperty("m_turnLeftStart"), "左 · 開始");
            DrawSegment(serializedObject.FindProperty("m_turnLeftLoop"), "左 · 反復");
            DrawSegment(serializedObject.FindProperty("m_turnRightStart"), "右 · 開始");
            DrawSegment(serializedObject.FindProperty("m_turnRightLoop"), "右 · 反復");
        }
    }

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

    private void DrawStomp()
    {
        using (EditorUi.Card("左右の踏みつけ", Tone.REFERENCE))
        {
            m_leg = GUILayout.Toolbar(m_leg, new[] { "左前脚 FL", "右前脚 FR" });
            DrawSet(serializedObject.FindProperty(m_leg == 0 ? "m_stompFL" : "m_stompFR"));
            EditorUi.Note("開始クリップの着地イベントで足裏判定と独立波を発生させます。静止区間では曲線を省略できます。");
        }
    }

    private static void DrawSet(SerializedProperty property)
    {
        EditorGUILayout.PropertyField(property.FindPropertyRelative("m_speedMultiplier"), new GUIContent("全区間の速度倍率"));
        DrawSegment(property.FindPropertyRelative("m_start"), PHASES[0]);
        DrawSegment(property.FindPropertyRelative("m_loop"), PHASES[1]);
        DrawSegment(property.FindPropertyRelative("m_end"), PHASES[2]);
    }

    private static void DrawSegment(SerializedProperty segment, string label)
    {
        segment.isExpanded = EditorGUILayout.Foldout(segment.isExpanded, label, true);
        if (!segment.isExpanded) return;
        using (new EditorGUI.IndentLevelScope())
        {
            DrawField(segment, "m_statePath", "Animator State フルパス");
            DrawField(segment, "m_speed", "区間速度倍率");
            DrawField(segment, "m_curve", "位置・回転曲線");
            DrawField(segment, "m_translation", "移動量 XYZ (m)");
            DrawField(segment, "m_euler", "回転量 XYZ (°)");
            DrawField(segment, "m_positionExcursionScale", "位置往復変位倍率");
            DrawField(segment, "m_rotationExcursionScale", "回転往復変位倍率");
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

    private static void DrawField(SerializedProperty parent, string name, string label) =>
        EditorGUILayout.PropertyField(parent.FindPropertyRelative(name), new GUIContent(label));

    private void DrawValidation()
    {
        var asset = (S2P2BossGroundParameterAsset)target;
        var errors = new List<string>();
        Validate(asset.GetTurn(false, true), "左旋回開始", true, errors);
        Validate(asset.GetTurn(false, false), "左旋回反復", true, errors);
        Validate(asset.GetTurn(true, true), "右旋回開始", true, errors);
        Validate(asset.GetTurn(true, false), "右旋回反復", true, errors);
        for (int i = 0; i < 4; ++i) ValidateSet(asset.GetApproach(i), $"破壊{i}本移動", true, errors);
        ValidateSet(asset.GetStomp(S2P2WeakCableId.FL), "左踏みつけ", false, errors);
        ValidateSet(asset.GetStomp(S2P2WeakCableId.FR), "右踏みつけ", false, errors);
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

    private bool m_showErrors;

    private static void ValidateSet(S2P2GroundMotionSet set, string label, bool requireCurve, List<string> errors)
    {
        if (set == null) { errors.Add(label + ": 未設定"); return; }
        if (!MotionCurveAxis.IsFinite(set.SpeedMultiplier) || set.SpeedMultiplier <= 0f)
            errors.Add(label + ": 速度倍率が無効");
        Validate(set.Start, label + " / 開始", requireCurve, errors);
        Validate(set.Loop, label + " / 反復", requireCurve, errors);
        Validate(set.End, label + " / 終了", requireCurve, errors);
    }

    private static void Validate(S2P2GroundMotionSegment segment, string label, bool requireCurve, List<string> errors)
    {
        if (segment == null) { errors.Add(label + ": 未設定"); return; }
        if (!segment.TryValidate(segment.Euler, requireCurve, out string error)) errors.Add(label + ": " + error);
    }

    private static void DrawHelp()
    {
        EditorUi.ManualSection("設定手順", Tone.BASIC,
            "Phase2RootにGroundReferencesを追加してこのAssetを登録します。",
            "AnimatorにInt Phaseを作成し、各区間のStateフルパスを登録します。",
            "全区間のLoop TimeをOFFにし、State間の自動Transitionは設定しません。",
            "MotionCurveEditorからフレーム/秒単位で編集・プレビューしたAssetを登録します。");
        EditorUi.ManualSection("調整時の注意", Tone.WARNING,
            "旋回LoopのY回転は既存StateParametersの基本角度から計算されます。",
            "接近の1Loop移動量はアニメーションの歩幅に合わせます。途中で縮小・打ち切りません。",
            "踏みつけの初期距離などは仮値です。実素材・ステージに合わせて調整してください。");
    }
}
