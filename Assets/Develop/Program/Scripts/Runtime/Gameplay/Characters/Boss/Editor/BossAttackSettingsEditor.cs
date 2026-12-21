using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static BossAttackSettingsEditorUtility;

/// <summary>ステージ・フェーズ共通の攻撃ID設定Inspectorです。</summary>
[CustomEditor(typeof(BossAttackSettingsBase), true)]
public sealed class BossAttackSettingsEditor : Editor
{
    // 作業中の検索と説明表示（Assetには保存しません）
    private string m_filter = "";
    // 設定ガイドの表示状態。
    private bool m_showManual;
    // 検証結果の表示状態。
    private bool m_showValidation;
    // 検証対象のボスコントローラ。
    private RuntimeAnimatorController m_controller;

    /// <summary>攻撃種類・ID・Animator Triggerを用途別に編集します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        DrawScript(serializedObject);

        // 処理対象の参照を取得します。
        var list = serializedObject.FindProperty(ATTACK_SETTINGS);

        // 必要な参照と処理条件を確認します。
        if (list == null) { DrawDefaultInspector(); return; }

        var settings = (BossAttackSettingsBase)target;

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("攻撃設定", "攻撃種類とAttackIdentifierを関連付けます。");
        if (!settings.RequiresAnimationTrigger)
            EditorUi.Note("AnimatorはState側が管理します。Triggerは未設定で構いません。");

        // 任意のAnimator Controllerから候補と存在チェックを提供します。
        using (EditorUi.Card("Animator 設定確認", EditorUi.Tone.DETAIL))
        {
            m_controller = (RuntimeAnimatorController)EditorGUILayout.ObjectField("Controller (検証用)",
                m_controller, typeof(RuntimeAnimatorController), false);
            EditorUi.Note("任意。実際のAnimatorに割り当てたControllerを指定してください。設定は保存されません。");
        }
        HashSet<string> triggers = GetTriggers(m_controller);
        var report = BossAttackSettingsEditorValidator.ValidateAttacks(list, settings.RequiresAnimationTrigger, triggers);
        m_showValidation = EditorGUILayout.Foldout(m_showValidation, $"登録 {list.arraySize}件・検証詳細", true);
        report.Draw(m_showValidation);

        m_filter = EditorGUILayout.TextField("攻撃を検索", m_filter);
        if (!string.IsNullOrEmpty(m_filter) && GUILayout.Button("検索を解除")) m_filter = "";
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            EditorUi.Note("Play Mode中は設定値の編集を無効にしています。");

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawList(list, "＋ 攻撃設定を追加", EditorUi.Tone.BASIC,
                p => GetEnumName(p.FindPropertyRelative(ATTACK_TYPE)) + " / " + GetAttackName(p),
                p => DrawAttack(p, settings.RequiresAnimationTrigger, triggers), Initialize, m_filter);
            DrawPropertiesExcluding(serializedObject, "m_Script", ATTACK_SETTINGS);
        }
        serializedObject.ApplyModifiedProperties();
        m_showManual = EditorGUILayout.Foldout(m_showManual, "マニュアル", true);
        if (m_showManual)
        {
            EditorUi.ManualSection("設定手順", EditorUi.Tone.BASIC,
                "攻撃設定を追加し、攻撃種類・AttackIdentifierを指定する。",
                "ボス1ではAnimatorのTrigger名を指定する。ボス2はState側で再生する。",
                "同一フェーズのProviderに同じAttackIdentifierのグループを登録する。");
            EditorUi.ManualSection("警告と注意", EditorUi.Tone.WARNING,
                "攻撃種類の重複やID未設定は実行時の取得失敗につながる。",
                "検証用ControllerはInspectorの確認用で、Animatorに書き込まない。");
        }
    }

    /// <summary>攻撃の種類・ID・Trigger設定を分類します。</summary>
    /// <param name="element">描画・初期化するリストの要素。</param>
    /// <param name="requiresTrigger">攻撃設定でAnimator Triggerを必須とするか。</param>
    /// <param name="triggers">Animatorで利用可能なTrigger名の集合。</param>
    private static void DrawAttack(SerializedProperty element, bool requiresTrigger, HashSet<string> triggers)
    {
        // 「攻撃種類」の設定項目を描画します。
        using (EditorUi.Card("攻撃種類", EditorUi.Tone.BASIC))
            DrawField(element.FindPropertyRelative(ATTACK_TYPE), "種類");

        // 「AttackIdentifier」の設定項目を描画します。
        using (EditorUi.Card("AttackIdentifier", EditorUi.Tone.REFERENCE))
            DrawField(element.FindPropertyRelative(ATTACK_ID), "攻撃ID", typeof(AttackIdentifier));
        using (EditorUi.Card(requiresTrigger ? "Animator Trigger" : "Animator Trigger（任意）", EditorUi.Tone.DETAIL))
        {
            var trigger = element.FindPropertyRelative(TRIGGER);
            DrawField(trigger, "Trigger名");
            if (triggers != null && trigger != null)
            {
                var options = new List<string>(triggers);
                options.Sort(System.StringComparer.Ordinal);
                options.Insert(0, "候補から選択...");
                int selection = EditorGUILayout.Popup("Trigger候補", 0, options.ToArray());
                if (selection > 0) trigger.stringValue = options[selection];
            }
        }
    }

    /// <summary>追加直後の攻撃設定要素を初期値へ戻します。</summary>
    /// <param name="element">描画・初期化するリストの要素。</param>
    private static void Initialize(SerializedProperty element)
    {
        ResetEnum(element, ATTACK_TYPE);
        ResetObject(element, ATTACK_ID);
        element.FindPropertyRelative(TRIGGER).stringValue = "";
    }

    /// <summary>Override Controllerも元ControllerのTrigger一覧を取得します。</summary>
    /// <param name="controller">StateやTriggerを取得するAnimator Controller。</param>
    /// <returns>ControllerのTrigger名の集合。取得できなければnull。</returns>
    private static HashSet<string> GetTriggers(RuntimeAnimatorController controller)
    {
        var visited = new HashSet<RuntimeAnimatorController>();
        while (controller is AnimatorOverrideController overridden && visited.Add(controller))
            controller = overridden.runtimeAnimatorController;

        // 必要な参照と処理条件を確認します。
        if (!(controller is AnimatorController animatorController)) return null;
        var triggers = new HashSet<string>();
        foreach (var parameter in animatorController.parameters)
            if (parameter.type == AnimatorControllerParameterType.Trigger) triggers.Add(parameter.name);

        // 処理結果を呼び出し元へ返します。
        return triggers;
    }
}
