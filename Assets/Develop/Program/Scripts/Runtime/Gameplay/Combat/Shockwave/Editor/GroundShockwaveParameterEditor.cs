using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>独立衝撃波の物理・拡大・ダメージの調整用Inspector。</summary>
[CustomEditor(typeof(GroundShockwaveParameterAsset))]
public sealed class GroundShockwaveParameterEditor : Editor
{
    // 操作ガイドの開閉状態。
    private bool m_help;
    /// <summary>リング形状、拡大、攻撃設定および検証結果を表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("地上衝撃波", "見た目のVFXとは独立したリング判定を設定します。");

        // 「形状」の設定項目を描画します。
        using (EditorUi.Card("形状", Tone.BASIC))
        {
            EditorUi.Number(serializedObject.FindProperty("m_startRadius"), "開始外半径 (m)", 0.01f);
            EditorUi.Number(serializedObject.FindProperty("m_maxRadius"), "最大外半径 (m)", 0.01f);
            EditorUi.Number(serializedObject.FindProperty("m_width"), "リング幅 (m)", 0.01f);
            EditorUi.Number(serializedObject.FindProperty("m_height"), "判定高さ (m)", 0.01f);
            EditorUi.Property(serializedObject, "m_segmentCount", "Convex分割数");
        }

        // 「拡大・エフェクト」の設定項目を描画します。
        using (EditorUi.Card("拡大・エフェクト", Tone.DETAIL))
        {
            EditorUi.Number(serializedObject.FindProperty("m_speed"), "拡大速度 (m/s)", 0.01f);
            EditorUi.Number(serializedObject.FindProperty("m_effectTailSeconds"), "余韻 (s)", 0f);
        }

        // 「攻撃」の設定項目を描画します。
        using (EditorUi.Card("攻撃", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_damage", "ダメージ");
            EditorUi.Property(serializedObject, "m_attackIdentifier", "Attack Identifier");
            EditorUi.Property(serializedObject, "m_targetLayers", "攻撃対象Layer");
            var layer = serializedObject.FindProperty("m_hitboxLayer");
            layer.intValue = EditorGUILayout.LayerField("判定自身のLayer", layer.intValue);
        }
        serializedObject.ApplyModifiedProperties();
        var asset = (GroundShockwaveParameterAsset)target;

        // 必要な参照と処理条件を確認します。
        if (asset.TryValidate(out string error))
        {
            EditorUi.Status("設定済み", Tone.SUCCESS);
            EditorUi.Note($"拡大時間の目安: {(asset.MaxRadius - asset.StartRadius) / asset.Speed:F2}秒 + 余韻 {asset.EffectTailSeconds:F2}秒");
        }
        else EditorUi.Status(error, Tone.ERROR);
        m_help = EditorGUILayout.Foldout(m_help, "ヘルプ", true);
        if (m_help) EditorUi.ManualSection("使い方", Tone.BASIC,
            "GroundShockwave付きのPrefabにこのAssetを登録してください。",
            "内側に穴が残るよう、開始半径はリング幅より大きく設定します。",
            "プレイヤーのHurtbox LayerとPhysicsの衝突マトリクスを確認してください。",
            "再ヒットは受け手の無敵時間に委ねます。波独自の再ヒットタイマーはありません。");
    }
}
