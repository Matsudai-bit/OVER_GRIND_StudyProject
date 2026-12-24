using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>ステージ固定地点、ワイヤー、弱点の設定を分類し、参照不足・重複を可視化します。</summary>
[CustomEditor(typeof(S2P2BossReferences))]
public sealed class S2P2BossReferencesEditor : Editor
{
    // 壁張り付きスロットのシリアライズ名。
    private static readonly string[] WALL_FIELDS = { "m_attachPose", "m_wireAnchor", "m_downLandingPose", "m_chargeFallbackPose" };
    // 壁張り付きスロットの表示名。
    private static readonly string[] WALL_LABELS = { "壁到着姿勢", "太ワイヤーアンカー", "ダウン着地姿勢", "突進代替着地姿勢" };
    // ワイヤースロットのシリアライズ名。
    private static readonly string[] WIRE_FIELDS = { "m_launchOrigin", "m_groundAnchor" };
    // ワイヤースロットの表示名。
    private static readonly string[] WIRE_LABELS = { "モデル側射出口", "ステージ側アンカー" };
    // 弱点スロットのシリアライズ名。
    private static readonly string[] WEAK_FIELDS = { "m_part", "m_effectAnchor" };
    // 弱点スロットの表示名。
    private static readonly string[] WEAK_LABELS = { "破壊可能部位", "エフェクトアンカー（後続工程）" };
    // アンカーの表示ラベル。
    private static readonly string[] SLOT_LABELS = { "01", "02", "03", "04" };
    // 脚の表示ラベル。
    private static readonly string[] LEG_LABELS = { "FL / 左前", "FR / 右前", "RL / 左後", "RR / 右後" };

    // 壁設定欄の開閉状態。
    private bool m_wallOpen;
    // ワイヤー設定欄の開閉状態。
    private bool m_wireOpen;
    // 弱点設定欄の開閉状態。
    private bool m_weakOpen = true;
    // モデル参照欄の開閉状態。
    private bool m_modelOpen;
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>参照の編集はSerializedProperty経由で行い、Prefab OverrideとUndoを維持します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 参照設定", "必須項目と後続工程の参照を分けて表示します。シーン固定地点とボス追従点を混同しないように設定してください。");

        // 「パラメータAsset · 必須」の設定項目を描画します。
        using (EditorUi.Card("パラメータAsset · 必須", Tone.BASIC))
        {
            DrawReference("m_decisionParameters", "行動選択", true);
            DrawReference("m_stateParameters", "状態パラメータ", true);
            DrawReference("m_animationParameters", "アニメーション", true);
        }
        bool weakReady = DrawSlots("m_weakCableSlots", "弱点ケーブル (必須)", WEAK_FIELDS, WEAK_LABELS,
            LEG_LABELS, Tone.REFERENCE, ref m_weakOpen, true);

        // 現在の設定と操作用コントロールを描画します。
        DrawSlots("m_wallSlots", "壁地点 (後続工程)", WALL_FIELDS, WALL_LABELS,
            SLOT_LABELS, Tone.DETAIL, ref m_wallOpen, false);

        // 踏みつけは両脚が選ばれるため、発生地点を必須として表示します。
        using (EditorUi.Card("踏みつけ波発生地点 · 必須", Tone.REFERENCE))
        {
            DrawReference("m_stompWaveOriginFL", "左前踏みつけ波（FL）", true);
            DrawReference("m_stompWaveOriginFR", "右前踏みつけ波（FR）", true);
        }

        // 「ステージ固定地点 · 後続工程」の設定項目を描画します。
        using (EditorUi.Card("ステージ固定地点 · 後続工程", Tone.REFERENCE))
        {
            DrawReference("m_dropLandingPose", "飛び降り着地姿勢", false);
            DrawReference("m_childSpiderLandingArea", "子蜘蛛着地範囲", false);
        }

        // 「ワイヤー射出 · 後続工程」の設定項目を描画します。
        using (EditorUi.Card("ワイヤー射出 · 後続工程", Tone.DETAIL))
            DrawReference("m_wireThickLaunchOrigin", "太ワイヤー射出口", false);

        // 現在の設定と操作用コントロールを描画します。
        DrawSlots("m_wireSlots", "細ワイヤー (後続工程)", WIRE_FIELDS, WIRE_LABELS,
            SLOT_LABELS, Tone.DETAIL, ref m_wireOpen, false);

        // 「ボス側の演出・射出地点 · 後続工程」の設定項目を描画します。
        using (EditorUi.Card("ボス側の演出・射出地点 · 後続工程", Tone.REFERENCE))
        {
            m_modelOpen = EditorGUILayout.Foldout(m_modelOpen, "設定項目を表示", true);
            if (m_modelOpen)
            {
                DrawReference("m_childSpiderLaunchOrigin", "子蜘蛛射出口", false);
                DrawReference("m_fangImpactPoint", "挟角先端", false);
                DrawReference("m_downFxOrigin", "ダウン演出位置", false);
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

    /// <summary>単一の参照項目を表示し必須設定の不足を通知します。</summary>
    /// <param name="propertyName">編集対象のSerializedProperty名。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="required">参照の設定不足をエラーとして扱うか。</param>
    private void DrawReference(string propertyName, string label, bool required)
    {
        // 処理対象の参照を取得します。
        SerializedProperty property = serializedObject.FindProperty(propertyName);

        // 必要な参照と処理条件を確認します。
        if (property == null) return;

        // 現在の設定と操作用コントロールを描画します。
        EditorGUILayout.PropertyField(property, new GUIContent(label));

        // 必要な参照と処理条件を確認します。
        if (property.objectReferenceValue == null)
            EditorGUILayout.HelpBox(label + "：未設定" + (required ? "（必須）" : "（後続工程）"),
                required ? MessageType.Error : MessageType.Warning);
    }

    /// <summary>配列の要素数、IDの重複、必須参照を確認しながら編集します。</summary>
    /// <param name="name">対象のプロパティ名。</param>
    /// <param name="title">見出しの表示文字列。</param>
    /// <param name="fields">要素内で検証・描画するプロパティ名の一覧。</param>
    /// <param name="labels">各項目の表示名の一覧。</param>
    /// <param name="ids">識別IDに対応する表示名の一覧。</param>
    /// <param name="tone">用途に応じたEditorの配色種別。</param>
    /// <param name="expanded">折りたたみ欄の開閉状態（表示結果を反映）。</param>
    /// <param name="required">参照の設定不足をエラーとして扱うか。</param>
    /// <returns>true：要素数・ID・必須参照が有効です。false：未設定、不正または重複があります。</returns>
    private bool DrawSlots(string name, string title, string[] fields, string[] labels,
        string[] ids, Tone tone, ref bool expanded, bool required)
    {
        // 処理対象の参照を取得します。
        var array = serializedObject.FindProperty(name);

        // 必要な参照と処理条件を確認します。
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

        // 処理結果を呼び出し元へ返します。
        return valid;
    }
}
