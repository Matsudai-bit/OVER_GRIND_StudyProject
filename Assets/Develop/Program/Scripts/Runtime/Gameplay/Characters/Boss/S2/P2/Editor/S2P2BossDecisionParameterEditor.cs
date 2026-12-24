using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>行動選択の条件付き確率、実効確率とクールタイムの編集画面です。</summary>
[CustomEditor(typeof(S2P2BossDecisionParameterAsset))]
public sealed class S2P2BossDecisionParameterEditor : Editor
{
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>確率とクールタイムをグループ別に編集します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 行動選択", "確率とクールタイムを管理するAsset。数値の変更は既存の意思決定処理に反映されます。");

        // 「地上行動」の設定項目を描画します。
        using (EditorUi.Card("地上行動", Tone.BASIC))
        {
            EditorUi.Percent(serializedObject.FindProperty("m_stompProbability"), "初回の踏みつけ");
            DrawGround("初回", "m_stompProbability");
            EditorUi.Percent(serializedObject.FindProperty("m_stompAfterWallProbability"), "壁行動後の踏みつけ");
            DrawGround("壁行動後", "m_stompAfterWallProbability");
            EditorUi.Note("踏みつけの連続使用は禁止。行動が利用できない場合は別候補または待機が選ばれます。");
        }

        // 「壁行動 · 順次抽選」の設定項目を描画します。
        using (EditorUi.Card("壁行動 · 順次抽選", Tone.DETAIL))
        {
            EditorUi.Percent(serializedObject.FindProperty("m_spiderProbability"), "子蜘蛛射出");
            EditorUi.Percent(serializedObject.FindProperty("m_wireShockwaveProbability"), "子蜘蛛が選ばれなかった場合の電撃波");
            float spider = ReadProbability("m_spiderProbability");
            float wave = (1f - spider) * ReadProbability("m_wireShockwaveProbability");
            EditorUi.Header("実効確率（全行動が使用可能）", Tone.REFERENCE);
            EditorUi.Distribution(new[] { "子蜘蛛射出", "電撃波", "突進" },
                new[] { spider, wave, 1f - spider - wave },
                new[] { Tone.BASIC, Tone.REFERENCE, Tone.DETAIL });
            EditorUi.Note("抽選順は子蜘蛛→電撃波→突進です。クールタイム等で使用できない行動がある場合は確率・選択結果が変わります。");
        }

        // 「クールタイム（秒）」の設定項目を描画します。
        using (EditorUi.Card("クールタイム（秒）", Tone.REFERENCE))
        {
            EditorUi.Number(serializedObject.FindProperty("m_stompCoolTime"), "踏みつけ (s)", 0f);
            EditorUi.Number(serializedObject.FindProperty("m_wallAttachCoolTime"), "壁張り付き (s)", 0f);
            EditorUi.Number(serializedObject.FindProperty("m_spiderCoolTime"), "子蜘蛛射出 (s)", 0f);
            EditorUi.Number(serializedObject.FindProperty("m_wireShockwaveCoolTime"), "電撃波 (s)", 0f);
            EditorUi.Number(serializedObject.FindProperty("m_chargeCoolTime"), "突進 (s)", 0f);
            EditorUi.Note("0秒はクールタイムなし。攻撃State本体は次工程で接続します。");
        }
        serializedObject.ApplyModifiedProperties();
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("調整手順", Tone.NEUTRAL,
            "スライダーで条件付き確率を変更します。バーは全行動が使える場合の理論値です。",
            "壁行動で突進が利用不可の場合、既存ロジックのフォールバックが適用されます。",
            "ProjectでAssetを選択し、変更後は通常のUnityの保存操作を行います。Undo/Redoが利用できます。");
    }

    /// <summary>確率のSerializedPropertyを安全に読み取ります。</summary>
    /// <param name="name">対象のプロパティ名。</param>
    /// <returns>0〜1に収めた確率。取得できなければ0。</returns>
    private float ReadProbability(string name)
    {
        // 処理対象の参照を取得します。
        var property = serializedObject.FindProperty(name);
        return property == null || float.IsNaN(property.floatValue) || float.IsInfinity(property.floatValue) ? 0f : Mathf.Clamp01(property.floatValue);
    }

    /// <summary>指定条件の踏みつけと壁張り付きの選択分布を描画します。</summary>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="property">踏みつけ確率を保持するSerializedPropertyの名前。</param>
    private void DrawGround(string label, string property)
    {
        float stomp = ReadProbability(property);

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Note(label + "・両行動が利用可能");
        EditorUi.Distribution(new[] { "踏みつけ", "壁張り付き" },
            new[] { stomp, 1f - stomp }, new[] { Tone.BASIC, Tone.REFERENCE });
    }
}
