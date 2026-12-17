using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>ステージ固定地点、ワイヤー、弱点の設定を分類し、参照不足・重複を可視化します。</summary>
[CustomEditor(typeof(S2P2BossReferences))]
public sealed class S2P2BossReferencesEditor : Editor
{
    private static readonly string[] WALL_FIELDS = { "m_attachPose", "m_wireAnchor", "m_downLandingPose", "m_chargeFallbackPose" };
    private static readonly string[] WALL_LABELS = { "壁到着姿勢", "太ワイヤーアンカー", "ダウン着地姿勢", "突進代替着地姿勢" };
    private static readonly string[] WIRE_FIELDS = { "m_launchOrigin", "m_groundAnchor" };
    private static readonly string[] WIRE_LABELS = { "モデル側射出口", "ステージ側アンカー" };
    private static readonly string[] WEAK_FIELDS = { "m_part", "m_effectAnchor" };
    private static readonly string[] WEAK_LABELS = { "破壊可能部位", "エフェクトアンカー（後続工程）" };
    private static readonly string[] SLOT_LABELS = { "01", "02", "03", "04" };
    private static readonly string[] LEG_LABELS = { "FL / 左前", "FR / 右前", "RL / 左後", "RR / 右後" };

    private bool m_wallOpen;
    private bool m_wireOpen;
    private bool m_weakOpen = true;
    private bool m_modelOpen;
    private bool m_help;

    /// <summary>参照の編集はSerializedProperty経由で行い、Prefab OverrideとUndoを維持します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorUi.Title("P2 参照設定", "必須項目と後続工程の参照を分けて表示します。シーン固定地点とボス追従点を混同しないように設定してください。");
        using (EditorUi.Card("パラメータAsset · 必須", Tone.BASIC))
        {
            DrawReference("m_decisionParameters", "行動選択", true);
            DrawReference("m_stateParameters", "状態パラメータ", true);
            DrawReference("m_animationParameters", "アニメーション", true);
        }
        bool weakReady = DrawSlots("m_weakCableSlots", "弱点ケーブル (必須)", WEAK_FIELDS, WEAK_LABELS,
            LEG_LABELS, Tone.REFERENCE, ref m_weakOpen, true);
        DrawSlots("m_wallSlots", "壁地点 (後続工程)", WALL_FIELDS, WALL_LABELS,
            SLOT_LABELS, Tone.DETAIL, ref m_wallOpen, false);
        using (EditorUi.Card("ステージ固定地点 · 後続工程", Tone.REFERENCE))
        {
            DrawReference("m_dropLandingPose", "飛び降り着地姿勢", false);
            DrawReference("m_childSpiderLandingArea", "子蜘蛛着地範囲", false);
        }
        using (EditorUi.Card("ワイヤー射出 · 後続工程", Tone.DETAIL))
            DrawReference("m_wireThickLaunchOrigin", "太ワイヤー射出口", false);
        DrawSlots("m_wireSlots", "細ワイヤー (後続工程)", WIRE_FIELDS, WIRE_LABELS,
            SLOT_LABELS, Tone.DETAIL, ref m_wireOpen, false);
        using (EditorUi.Card("ボス側の演出・射出地点 · 後続工程", Tone.REFERENCE))
        {
            m_modelOpen = EditorGUILayout.Foldout(m_modelOpen, "設定項目を表示", true);
            if (m_modelOpen)
            {
                DrawReference("m_childSpiderLaunchOrigin", "子蜘蛛射出口", false);
                DrawReference("m_fangImpactPoint", "挟角先端", false);
                DrawReference("m_downFxOrigin", "ダウン演出位置", false);
                DrawReference("m_stompWaveOriginFL", "左前踏みつけ波", false);
                DrawReference("m_stompWaveOriginFR", "右前踏みつけ波", false);
            }
        }
        serializedObject.ApplyModifiedProperties();
        if (target is S2P2BossReferences references)
        {
            bool valid = references.DecisionParameters != null && references.StateParameters != null &&
                references.AnimationParameters != null && weakReady && references.ValidateWeakCables();
            EditorUi.Status(valid ? "✓ 第1段階の必須参照は設定済み" : "必須設定を確認してください（Asset・弱点4本）",
                valid ? Tone.SUCCESS : Tone.ERROR);
        }
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("参照設定", Tone.NEUTRAL,
            "壁地点・細ワイヤー・弱点のIDは別グループです。同じグループ内で重複しないようにしてください。",
            "ステージ固定地点はBossRootの配下に置かず、射出口・演出点はボスモデル側に設定します。",
            "弱点4本はFL/FR/RL/RRの別々のBossBreakablePartに接続します。",
            "未設定の後続工程の参照は黄色の警告です。自動補完や上書きは行いません。");
    }

    private void DrawReference(string propertyName, string label, bool required)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property == null) return;
        EditorGUILayout.PropertyField(property, new GUIContent(label));
        if (property.objectReferenceValue == null)
            EditorGUILayout.HelpBox(label + "：未設定" + (required ? "（必須）" : "（後続工程）"),
                required ? MessageType.Error : MessageType.Warning);
    }

    /// <summary>配列の要素数、IDの重複、必須参照を確認しながら編集します。</summary>
    private bool DrawSlots(string name, string title, string[] fields, string[] labels,
        string[] ids, Tone tone, ref bool expanded, bool required)
    {
        var array = serializedObject.FindProperty(name);
        if (array == null || !array.isArray) return false;
        int count = array.arraySize;
        var used = new HashSet<int>();
        var usedParts = new HashSet<int>();
        int complete = 0;
        bool valid = count == S2P2BossReferences.SLOT_COUNT;
        using (EditorUi.Card(title, tone))
        {
            // 折りたたみ中でも不足数・重複を確認する。
            for (int index = 0; index < count; ++index)
            {
                var item = array.GetArrayElementAtIndex(index);
                var id = item.FindPropertyRelative("m_id");
                int value = id == null ? -1 : id.intValue;
                bool idValid = value >= 0 && value < ids.Length && used.Add(value);
                bool refsValid = true;
                for (int field = 0; field < fields.Length; ++field)
                {
                    // 弱点エフェクトアンカーは次工程。破壊部位だけが必須。
                    if (required && field > 0) continue;
                    var prop = item.FindPropertyRelative(fields[field]);
                    Object obj = prop == null ? null : prop.objectReferenceValue;
                    refsValid &= obj != null;
                    if (required && field == 0 && obj != null) refsValid &= usedParts.Add(obj.GetInstanceID());
                }
                if (idValid && refsValid) complete++;
                else valid = false;
            }
            if (valid && complete == S2P2BossReferences.SLOT_COUNT)
                EditorUi.Status($"✓ {complete}/4 設定済み", Tone.SUCCESS);
            else EditorGUILayout.HelpBox($"{complete}/4 設定済み / 要素数 {count}。未設定またはID・部位の重複を確認してください。",
                required ? MessageType.Error : MessageType.Warning);
            expanded = EditorGUILayout.Foldout(expanded, "地点・IDを編集", true);
            if (!expanded) return valid;
            if (count != S2P2BossReferences.SLOT_COUNT &&
                EditorUi.Button("要素数を4に変更", Tone.WARNING) &&
                EditorUtility.DisplayDialog("要素数変更", "4要素に変更します。5番目以降は削除されます。既存IDは自動変更しません。", "変更", "キャンセル"))
            {
                array.arraySize = S2P2BossReferences.SLOT_COUNT;
                return false;
            }
            using (new EditorGUI.DisabledScope(count != S2P2BossReferences.SLOT_COUNT))
                if (EditorUi.Button("IDを01〜04 / FL〜RRの順に設定", Tone.DETAIL) &&
                    EditorUtility.DisplayDialog("IDを振り直す", "配列順でIDを振り直します。Transform・部位は変更しません。", "設定", "キャンセル"))
                {
                    for (int i = 0; i < array.arraySize; ++i)
                        array.GetArrayElementAtIndex(i).FindPropertyRelative("m_id").intValue = i;
                    return false;
                }
            var displayed = new HashSet<int>();
            for (int index = 0; index < array.arraySize; ++index)
            {
                var item = array.GetArrayElementAtIndex(index);
                SerializedProperty id = item.FindPropertyRelative("m_id");
                if (id == null) continue;
                int value = id.intValue;
                bool validId = value >= 0 && value < ids.Length && displayed.Add(value);
                string idLabel = value >= 0 && value < ids.Length ? ids[value] : "不正ID";
                EditorUi.Header($"{index + 1}  {idLabel}", validId ? tone : Tone.ERROR);
                EditorGUILayout.PropertyField(id, new GUIContent("識別ID"));
                if (!validId) EditorGUILayout.HelpBox("不正または重複したIDです。", MessageType.Error);
                for (int field = 0; field < fields.Length; ++field)
                {
                    var prop = item.FindPropertyRelative(fields[field]);
                    if (prop == null) continue;
                    EditorGUILayout.PropertyField(prop, new GUIContent(labels[field]));
                    if (prop.objectReferenceValue == null)
                        EditorUi.Note("未設定" + (required && field == 0 ? "（必須）" : "（後続工程）"));
                }
            }
        }
        return valid;
    }
}
