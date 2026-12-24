using OverGrind.EditorUI;
using UnityEditor;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>衝撃波Prefabの必須設定と検証結果を表示します。</summary>
[CustomEditor(typeof(GroundShockwave))]
public sealed class GroundShockwaveEditor : Editor
{
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>Prefabの設定と不備の理由を表示します。自動修復は行いません。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorUi.Title("地上衝撃波 Prefab", "独立したリング判定とVFXを設定します。");
        using (EditorUi.Card("必須設定", Tone.REFERENCE))
        {
            EditorUi.Property(serializedObject, "m_parameters", "波パラメータ");
        }

        // 省略可能な見た目の参照を分けて表示します。
        using (EditorUi.Card("エフェクト（任意）", Tone.DETAIL))
        {
            EditorUi.Property(serializedObject, "m_visual", "Visual 子Transform");
            EditorUi.Property(serializedObject, "m_visualReferenceRadius", "VFX基準半径");
            EditorUi.Property(serializedObject, "m_particles", "終了時に停止するParticle");
        }

        serializedObject.ApplyModifiedProperties();
        var wave = (GroundShockwave)target;
        if (!wave.TryValidate(out string error))
            EditorUi.Status(error, Tone.ERROR);
        else if (!wave.TryValidateDirectVisual(out string warning))
            EditorUi.Status(warning + " 実行時は生成メッシュへ切り替えます。", Tone.WARNING);
        else EditorUi.Status("Prefab設定OK", Tone.SUCCESS);

        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("設定方法", Tone.BASIC,
            "RootのLocal Scaleは(1, 1, 1)にします。",
            "VisualはRoot自身でなく子Transformを指定します。未設定でも生成メッシュへ切り替えて判定を生成します。",
            "GroundReferencesで生成メッシュや既存EffectEmitterを選択する場合、このPrefabは不要です。",
            "波パラメータAssetを選択すると形状・攻撃設定を編集できます。");
    }
}
