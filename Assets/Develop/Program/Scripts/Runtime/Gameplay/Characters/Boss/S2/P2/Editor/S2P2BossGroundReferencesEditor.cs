using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>シーン側の追加参照と実行中の履歴を表示します。</summary>
[CustomEditor(typeof(S2P2BossGroundReferences))]
public sealed class S2P2BossGroundReferencesEditor : Editor
{
    // 操作ガイドの開閉状態。
    private bool m_help;
    /// <summary>地上行動の必須参照、実行中の履歴、設定手順を表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 地上行動参照", "Phase2Rootに登録する追加コンポーネントです。");

        // 「必須設定」の設定項目を描画します。
        using (EditorUi.Card("必須設定", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_parameters", "地上行動パラメータ");
            EditorUi.Property(serializedObject, "m_stompWavePrefab", "踏みつけ波Prefab");
            EditorUi.Property(serializedObject, "m_eventReceiver", "AnimatorのEvent Receiver");
        }
        serializedObject.ApplyModifiedProperties();
        var refs = (S2P2BossGroundReferences)target;

        // 必要な参照と処理条件を確認します。
        if (refs.Parameters == null || refs.StompWavePrefab == null || refs.EventReceiver == null)
            EditorUi.Status("必須参照が未設定です。", Tone.WARNING);
        else if (!refs.StompWavePrefab.TryValidate(out string error))
            EditorUi.Status("波Prefab: " + error, Tone.ERROR);
        else EditorUi.Status("追加参照を登録済み", Tone.SUCCESS);
        if (Application.isPlaying)
        {
            using (EditorUi.Card("実行中の履歴", Tone.DETAIL))
            {
                EditorGUILayout.LabelField("前回の地上行動", refs.LastGroundAction.ToString());
                EditorGUILayout.LabelField("前回の踏みつけ脚", refs.PreviousStompLeg.ToString());
                EditorGUILayout.LabelField("独立波", refs.HasActiveWave ? "発生中" : "なし");
            }
        }
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("接続方法", Tone.BASIC,
            "既存のP2 References、Attack Settings、WeakCableObjectiveはそのまま使用します。",
            "Event Receiverは実際にアニメーションを再生するAnimatorと同じGameObjectに追加します。",
            "詳しくはDocs/Boss2/P2_GroundActions_Setup.mdを確認してください。");
    }
}
