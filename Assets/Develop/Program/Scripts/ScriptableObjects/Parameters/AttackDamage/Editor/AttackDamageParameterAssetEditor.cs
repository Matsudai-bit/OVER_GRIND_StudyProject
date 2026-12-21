using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using static BossAttackSettingsEditorUtility;

/// <summary>攻撃・Hitbox別ダメージの編集と検証を提供します。</summary>
[CustomEditor(typeof(AttackDamageParameterAssetBase), true)]
public sealed class AttackDamageParameterAssetEditor : Editor
{
    // 作業中の検索・ヘルプ
    private string m_filter = "";
    private bool m_showManual;
    private bool m_showValidation;

    /// <summary>攻撃ごとのダメージ設定をカード形式で描画します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        DrawScript(serializedObject);

        // 処理対象の参照を取得します。
        var parameters = serializedObject.FindProperty(PARAMETERS);

        // 必要な参照と処理条件を確認します。
        if (parameters == null) { DrawDefaultInspector(); return; }

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("攻撃ダメージ設定", "攻撃IDとHitbox IDごとにダメージを指定します。");
        m_showValidation = EditorGUILayout.Foldout(m_showValidation, $"攻撃 {parameters.arraySize}件・検証詳細", true);
        BossAttackSettingsEditorValidator.ValidateDamage(parameters).Draw(m_showValidation);
        m_filter = EditorGUILayout.TextField("攻撃名を検索", m_filter);
        if (!string.IsNullOrEmpty(m_filter) && GUILayout.Button("検索を解除")) m_filter = "";

        if (EditorApplication.isPlayingOrWillChangePlaymode)
            EditorUi.Note("Play Mode中はAssetの編集を無効にしています。");
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawList(parameters, "＋ 攻撃を追加", EditorUi.Tone.BASIC, GetAttackName,
                DrawAttack, InitializeAttack, m_filter);
            DrawPropertiesExcluding(serializedObject, "m_Script", PARAMETERS);
        }
        serializedObject.ApplyModifiedProperties();

        m_showManual = EditorGUILayout.Foldout(m_showManual, "マニュアル", true);
        if (m_showManual)
        {
            EditorUi.ManualSection("ダメージ設定", EditorUi.Tone.DETAIL,
                "AttackIdentifierを指定し、Hitboxごとのダメージを登録する。",
                "数値は0以上。同一攻撃内でHitbox IDを重複させない。",
                "Providerの概要でHitbox対応とダメージを照合する。");
            EditorUi.ManualSection("注意点", EditorUi.Tone.WARNING,
                "共有Assetの値を変更すると参照する全フェーズに影響する。",
                "初期値0の新規行は意図したダメージ量へ調整する。");
        }
    }

    /// <summary>攻撃IDと判定ごとのダメージ設定を描画します。</summary>
    /// <param name="attack">描画する攻撃設定のSerializedProperty。</param>
    private static void DrawAttack(SerializedProperty attack)
    {
        // 「AttackIdentifier」の設定項目を描画します。
        using (EditorUi.Card("AttackIdentifier", EditorUi.Tone.REFERENCE))
            DrawField(attack.FindPropertyRelative(ATTACK_ID), "攻撃ID", typeof(AttackIdentifier));

        // 現在の設定と操作用コントロールを描画します。
        DrawList(attack.FindPropertyRelative(DAMAGES), "＋ Hitbox別ダメージを追加", EditorUi.Tone.DETAIL,
            p => GetEnumName(p.FindPropertyRelative(HITBOX_ID)) + " / " + p.FindPropertyRelative(DAMAGE).intValue + " Damage",
            p =>
            {
                DrawField(p.FindPropertyRelative(HITBOX_ID), "Hitbox ID");
                DrawField(p.FindPropertyRelative(DAMAGE), "ダメージ");
            },
            p =>
            {
                ResetEnum(p, HITBOX_ID);
                p.FindPropertyRelative(DAMAGE).intValue = 0;
            });
    }

    /// <summary>追加された攻撃設定のIDとダメージ一覧を初期化します。</summary>
    /// <param name="attack">初期化する攻撃設定のSerializedProperty。</param>
    private static void InitializeAttack(SerializedProperty attack)
    {
        ResetObject(attack, ATTACK_ID);
        ResetList(attack, DAMAGES);
    }
}
