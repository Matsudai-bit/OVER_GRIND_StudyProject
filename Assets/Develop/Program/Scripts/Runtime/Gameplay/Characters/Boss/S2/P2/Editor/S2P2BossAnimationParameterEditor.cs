using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>待機・のけ反りのTriggerと監視Stateを分類して設定します。</summary>
[CustomEditor(typeof(S2P2BossAnimationParameterAsset))]
public sealed class S2P2BossAnimationParameterEditor : Editor
{
    // 候補の検証に使用するController。Assetには保存しません。
    private RuntimeAnimatorController m_controller;
    // Trigger・監視State選択の共通描画。
    private readonly S2P2AnimatorSettingsEditorUtility m_choices = new();
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>Animation Parametersの設定と候補選択を表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 検証用Controllerと対象レイヤーを選択します。
        EditorUi.Title("P2 アニメーション設定", "Triggerで再生し、State名またはTagで実際の再生を監視します。");
        using (EditorUi.Card("Animator Controller · 任意の確認用", Tone.REFERENCE))
        {
            m_controller = (RuntimeAnimatorController)EditorGUILayout.ObjectField("検証用Controller",
                m_controller, typeof(RuntimeAnimatorController), false);
            EditorUi.Property(serializedObject, "m_layerIndex", "Layer番号", "0 = Base Layer");
            m_choices.Refresh(m_controller, serializedObject.FindProperty("m_layerIndex").intValue);
            EditorUi.Note("Controllerを指定すると実際のTrigger・State・Tagの候補を選択できます。");
        }

        // 待機と脚別リアクションを分けて表示します。
        using (EditorUi.Card("待機 · Idle", Tone.BASIC))
        {
            m_choices.DrawTrigger(serializedObject.FindProperty("m_idleTrigger"), "開始Trigger");
            m_choices.DrawState(serializedObject.FindProperty("m_idleStateIdentifier"), "監視State / Tag");
        }

        using (EditorUi.Card("脚別のけ反り · Recoil", Tone.DETAIL))
        {
            DrawRecoil("FL", "左前");
            DrawRecoil("FR", "右前");
            DrawRecoil("RL", "左後");
            DrawRecoil("RR", "右後");
        }

        serializedObject.ApplyModifiedProperties();

        // 設定の役割とアニメーション遷移の作り方を表示します。
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help)
        {
            EditorUi.ManualSection("Animator接続", Tone.NEUTRAL,
                "Triggerは遷移の要求、監視State名/Tagは再生確認にのみ使用します。",
                "IdleのLoop TimeはON、RecoilはOFFにします。",
                "Recoilが終了したら次のStateがTriggerを発行します。自動で途中離脱しない設定にしてください。",
                "旧フルパスは監視に使用できます。Controllerの実際の遷移はPlay Modeで確認してください。");
        }
    }

    /// <summary>指定した脚のTrigger・監視State設定を描画します。</summary>
    /// <param name="id">脚の短縮ID。</param>
    /// <param name="label">脚の表示名。</param>
    private void DrawRecoil(string id, string label)
    {
        EditorGUILayout.LabelField(id + " / " + label, EditorStyles.boldLabel);
        m_choices.DrawTrigger(serializedObject.FindProperty("m_recoilTrigger" + id), "開始Trigger");
        m_choices.DrawState(serializedObject.FindProperty("m_recoil" + id), "監視State / Tag");
        EditorGUILayout.Space();
    }
}
