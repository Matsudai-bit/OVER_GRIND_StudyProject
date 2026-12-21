using OverGrind.EditorUI;
using UnityEditor;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>状態パラメータを用途と単位で分類して表示します。</summary>
[CustomEditor(typeof(S2P2BossStateParameterAsset))]
public sealed class S2P2BossStateParameterEditor : Editor
{
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>状態ごとの設定編集欄を描画します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 状態パラメータ", "秒・度などの単位を確認しながらボスの動作を調整します。");

        // 「待機 · Idle」の設定項目を描画します。
        using (EditorUi.Card("待機 · Idle", Tone.BASIC))
        {
            EditorUi.Number(serializedObject.FindProperty("m_idleDuration"), "再評価待機 (s)", 0f);
            EditorUi.Note("次の地上行動を再評価するまでの時間。");
        }

        // 「方向転換 · Turn」の設定項目を描画します。
        using (EditorUi.Card("方向転換 · Turn", Tone.DETAIL))
        {
            EditorUi.Number(serializedObject.FindProperty("m_turnTolerance"), "正面許容角・片側 (°)", 0f, 180f);
            EditorUi.Number(serializedObject.FindProperty("m_turnAnglePerLoop"), "1ループ回転量 (°)", 0.01f);
            EditorUi.Note("例：40°/Loop。通常はアニメーション区間の終端まで再生します。");
        }

        // 「ダウン · Down（次工程）」の設定項目を描画します。
        using (EditorUi.Card("ダウン · Down（次工程）", Tone.REFERENCE))
        {
            EditorUi.Number(serializedObject.FindProperty("m_downDuration"), "着地後のダウン時間 (s)", 0f);
        }

        // 「安全装置 · Recoil」の設定項目を描画します。
        using (EditorUi.Card("安全装置 · Recoil", Tone.WARNING))
        {
            EditorUi.Number(serializedObject.FindProperty("m_recoilWatchdogSeconds"), "異常時タイムアウト (s)", 0.1f);
            EditorUi.Note("アニメーションの異常や設定ミスに備える上限です。通常のけ反りの再生時間を指定する項目ではありません。");
        }
        serializedObject.ApplyModifiedProperties();
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("設定手順", Tone.NEUTRAL,
            "Phase2RootのS2P2BossReferencesにこのAssetを登録します。",
            "待機とのけ反りは工程1、方向転換は工程3から利用します。ダウン本体は工程6で接続予定です。",
            "変更はUnity標準のUndo/Redoに対応します。");
    }
}
