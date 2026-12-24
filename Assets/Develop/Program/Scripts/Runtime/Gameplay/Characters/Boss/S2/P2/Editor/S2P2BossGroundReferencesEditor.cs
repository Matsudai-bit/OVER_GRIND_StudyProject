using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>シーン側の追加参照と実行中の履歴を表示します。</summary>
[CustomEditor(typeof(S2P2BossGroundReferences))]
public sealed class S2P2BossGroundReferencesEditor : Editor
{
    // 表示方式の選択肢。GroundShockwaveVisualModeの値順に対応。
    private static readonly string[] WAVE_MODE_LABELS =
    {
        "Prefab（直接制御・半径同期）",
        "生成メッシュ（Prefab不要）",
        "Prefab（既存EffectEmitter）"
    };
    // 操作ガイドの開閉状態。
    private bool m_help;
    /// <summary>PhaseRoot選択中にScene Viewで判定範囲を表示します。</summary>
    private void OnSceneGUI()
    {
        if (SceneView.currentDrawingSceneView != null && SceneView.currentDrawingSceneView.drawGizmos)
            S2P2GroundRangeEditor.Draw((S2P2BossGroundReferences)target);
    }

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
            EditorUi.Property(serializedObject, "m_eventReceiver", "AnimatorのEvent Receiver");
        }
        DrawWaveSettings();
        serializedObject.ApplyModifiedProperties();
        var refs = (S2P2BossGroundReferences)target;

        // 必要な参照と処理条件を確認します。
        var phase = refs.GetComponent<BossPhaseReferences>();
        if (refs.Parameters == null || refs.EventReceiver == null)
            EditorUi.Status("地上行動パラメータまたはEvent Receiverが未設定です。", Tone.ERROR);
        else if (phase == null || phase.Origin == null)
            EditorUi.Status("BossPhaseReferencesのOriginを登録してください。地上行動の距離・方向判定に必須です。", Tone.ERROR);
        else if (!refs.TryValidateStompWave(phase != null ? phase.EffectEmitter : null, out string error, out string warning))
            EditorUi.Status("波の必須設定: " + error, Tone.ERROR);
        else if (!string.IsNullOrEmpty(warning))
            EditorUi.Status(warning + " 攻撃時は生成メッシュに切り替えます。", Tone.WARNING);
        else EditorUi.Status("追加参照を登録済み", Tone.SUCCESS);
        if (Application.isPlaying)
        {
            using (EditorUi.Card("実行中の履歴", Tone.DETAIL))
            {
                EditorGUILayout.LabelField("前回の地上行動", refs.LastGroundAction.ToString());
                EditorGUILayout.LabelField("前回の踏みつけ脚", refs.PreviousStompLeg.ToString());
                EditorGUILayout.LabelField("独立波", refs.HasActiveWave ? "発生中" : "なし");
                if (refs.HasActiveWave)
                    EditorGUILayout.LabelField("実際の表示方式", refs.ActiveWaveVisualMode.ToString());
            }
        }
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("接続方法", Tone.BASIC,
            "既存のP2 References、Attack Settings、WeakCableObjectiveはそのまま使用します。",
            "Originを登録し、Scene ViewのGizmosをONにすると設定Assetのデバッグ範囲を表示できます。",
            "Event Receiverは実際にアニメーションを再生するAnimatorと同じGameObjectに追加します。",
            "生成メッシュでは波パラメータAssetのみ必須。Prefab・Materialはなくても波を表示できます。",
            "Prefab直接制御は半径とXZスケールを同期します。既存EffectEmitter方式は素材側で拡大時間を設定します。",
            "表示設定が不足しても波は生成メッシュへ切り替わります。攻撃・形状設定の不備は実行前に検出します。",
            "詳しくはDocs/Boss2/P2_GroundActions_Setup.mdを確認してください。");
    }

    /// <summary>波の表示方式と、その方式に必要な設定だけを描画します。</summary>
    private void DrawWaveSettings()
    {
        using (EditorUi.Card("踏みつけ波 · 表示方式", Tone.BASIC))
        {
            var mode = serializedObject.FindProperty("m_stompWaveVisualMode");
            EditorGUI.BeginChangeCheck();
            int selected = EditorGUILayout.Popup("表示方式", mode.intValue, WAVE_MODE_LABELS);
            if (EditorGUI.EndChangeCheck()) mode.intValue = selected;

            var parameters = serializedObject.FindProperty("m_stompWaveParameters");
            EditorUi.Property(serializedObject, "m_stompWaveParameters", "波パラメータAsset（直接指定）");
            if (mode.intValue == (int)GroundShockwaveVisualMode.DIRECT_PREFAB)
            {
                EditorUi.Property(serializedObject, "m_stompWavePrefab", "波Prefab（直接制御）");
                EditorUi.Note("Prefabを実際の半径で拡大します。Visual未設定の場合は生成メッシュになります。");
            }
            else
            {
                // パラメータAsset直接指定時は古いPrefab参照の表示が不要です。
                if (parameters.objectReferenceValue == null)
                    EditorUi.Property(serializedObject, "m_stompWavePrefab", "既存Prefab（Asset引継ぎ用・任意）");

                if (mode.intValue == (int)GroundShockwaveVisualMode.EFFECT_FRAMEWORK)
                {
                    EditorUi.Property(serializedObject, "m_stompWaveEffectId", "エフェクトID");
                    EditorUi.Note("BossPhaseReferencesのEffectEmitterからPlayAtで再生。EffectCatalog登録と素材側の拡大時間を確認してください。");
                }
                else EditorUi.Note("Prefabを生成せず、判定と同じリングメッシュを表示します。");
            }

            EditorUi.Note("直接指定した波パラメータを優先します。未設定なら旧PrefabのAssetを引き継ぎます。");
        }

        using (EditorUi.Card("生成メッシュ・フォールバック", Tone.DETAIL))
        {
            EditorUi.Property(serializedObject, "m_stompWaveMeshMaterial", "表示Material（任意）");
            EditorUi.Note("未設定時は内蔵の橙色Unlitを使用します。Prefabまたは既存EffectEmitterが使えない場合もこの表示になります。");
        }
    }
}
