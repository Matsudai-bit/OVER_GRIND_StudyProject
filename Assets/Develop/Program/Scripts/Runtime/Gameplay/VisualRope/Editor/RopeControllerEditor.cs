// RopeControllerEditor.cs
// Visual Rope / Unity 6.3
// 接続状態・パラメータ編集・実行時の計測値を表示します。

using UnityEditor;
using UnityEngine;

/// <summary>
/// ロープの設定と実行中の診断情報を表示します。
/// </summary>
[CustomEditor(typeof(RopeController))]
public sealed class RopeControllerEditor : Editor
{
    // タブの分類と表示名
    private enum ControllerTab { SETUP, PARAMETERS, MONITOR }
    private static readonly string[] TAB_LABELS = { "接続設定", "パラメータ", "状態監視" };
    // 距離比較の許容誤差 (m)
    private const float DISTANCE_EPSILON = 0.001f;
    // 百分率への変換係数
    private const float PERCENT_SCALE = 100f;

    // 接続設定のSerializedProperty参照
    private SerializedProperty m_anchor;
    private SerializedProperty m_attachment;
    private SerializedProperty m_parameters;
    private SerializedProperty m_renderer;
    private SerializedProperty m_drawGizmos;
    // 現在のタブと埋め込みアセットEditor
    private ControllerTab m_selectedTab;
    private Editor m_parameterEditor;

    /// <summary>既存コンポーネントの設定項目を取得します。</summary>
    private void OnEnable()
    {
        m_anchor = serializedObject.FindProperty("m_anchor");
        m_attachment = serializedObject.FindProperty("m_attachment");
        m_parameters = serializedObject.FindProperty("m_parameters");
        m_renderer = serializedObject.FindProperty("m_renderer");
        m_drawGizmos = serializedObject.FindProperty("m_drawGizmos");
    }

    /// <summary>埋め込みEditorを破棄します。</summary>
    private void OnDisable()
    {
        if (m_parameterEditor != null) DestroyImmediate(m_parameterEditor);
    }

    /// <summary>Play中の状態監視タブを継続更新します。</summary>
    /// <returns>true：再描画が必要です。false：通常の再描画のみです。</returns>
    public override bool RequiresConstantRepaint()
    {
        return EditorApplication.isPlaying && m_selectedTab == ControllerTab.MONITOR;
    }

    /// <summary>ロープ設定・共有アセット編集・状態監視を表示します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("VISUAL ROPE / CONTROLLER", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("両端追従・描画専用ロープ", EditorStyles.wordWrappedMiniLabel);
        }
        m_selectedTab = (ControllerTab)GUILayout.Toolbar((int)m_selectedTab, TAB_LABELS);
        EditorGUILayout.Space();

        if (m_selectedTab == ControllerTab.SETUP)
        {
            DrawSetup();
            serializedObject.ApplyModifiedProperties();
        }
        else if (m_selectedTab == ControllerTab.PARAMETERS)
        {
            DrawParameters();
        }
        else
        {
            DrawMonitor((RopeController)target);
        }
    }

    /// <summary>接続点と描画コンポーネントの設定を編集します。</summary>
    private void DrawSetup()
    {
        EditorGUILayout.LabelField("接続点", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(m_anchor, new GUIContent("始点 / Anchor"));
        EditorGUILayout.PropertyField(m_attachment, new GUIContent("終点 / Attachment"));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("リソースとデバッグ", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(m_parameters, new GUIContent("パラメータアセット"));
        EditorGUILayout.PropertyField(m_renderer, new GUIContent("ロープ描画"));
        EditorGUILayout.PropertyField(m_drawGizmos, new GUIContent("Gizmosを表示"));

        bool missing = m_anchor.objectReferenceValue == null || m_attachment.objectReferenceValue == null ||
            m_parameters.objectReferenceValue == null || m_renderer.objectReferenceValue == null;
        if (missing)
            EditorGUILayout.HelpBox("始点・終点・パラメータ・描画の全てを設定してください。", MessageType.Warning);
        else if (m_anchor.objectReferenceValue == m_attachment.objectReferenceValue)
            EditorGUILayout.HelpBox("始点と終点が同一Transformです。意図した設定か確認してください。", MessageType.Warning);
        else
            EditorGUILayout.HelpBox("必要な参照が設定されています。Play Modeで形状を確認できます。", MessageType.Info);
    }

    /// <summary>共有パラメータの専用Inspectorを埋め込みます。</summary>
    private void DrawParameters()
    {
        var parameters = m_parameters.objectReferenceValue as RopeParameterAsset;
        if (parameters == null)
        {
            EditorGUILayout.HelpBox("接続設定タブでRopeParameterAssetを指定してください。", MessageType.Warning);
            return;
        }
        if (GUILayout.Button("Projectでアセットを確認")) EditorGUIUtility.PingObject(parameters);
        CreateCachedEditor(parameters, typeof(RopeParameterAssetEditor), ref m_parameterEditor);
        if (m_parameterEditor != null) m_parameterEditor.OnInspectorGUI();
    }

    /// <summary>現在の接続距離・余長・描画形状の計測値を表示します。</summary>
    /// <param name="controller">監視対象のロープ。</param>
    private void DrawMonitor(RopeController controller)
    {
        if (m_anchor.objectReferenceValue == null || m_attachment.objectReferenceValue == null ||
            m_parameters.objectReferenceValue == null)
        {
            EditorGUILayout.HelpBox("接続点とパラメータが必要です。", MessageType.Warning);
            return;
        }

        float distance = controller.AttachmentDistance;
        float rest = controller.RestLength;
        float maximum = controller.MaxDistance;
        float slack = rest - distance;
        bool playing = EditorApplication.isPlaying;
        EditorGUILayout.LabelField("接続状態", EditorStyles.boldLabel);
        if (controller.IsOutOfRange)
            EditorGUILayout.HelpBox("範囲超過：最大接続距離を超えています。現在の実装は直線表示し、ボスは補正しません。", MessageType.Error);
        else if (slack > DISTANCE_EPSILON)
            EditorGUILayout.HelpBox("余長あり：たわみが生じる余地があります。実際の形状は拘束と重力に依存します。", MessageType.Info);
        else if (slack < -DISTANCE_EPSILON)
            EditorGUILayout.HelpBox("伸長域：自然長を超えています。最大距離以内です。", MessageType.Info);
        else
            EditorGUILayout.HelpBox("自然長付近：張った形状になりやすい状態です。", MessageType.Info);

        // 自然長からの余長と、最大距離までの余裕を分けて表示する。
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("接続点間距離", $"{distance:0.###} m");
            EditorGUILayout.LabelField("有効な自然長", $"{rest:0.###} m");
            EditorGUILayout.LabelField("最大接続距離", $"{maximum:0.###} m");
            EditorGUILayout.LabelField("余長 (自然長 − 距離)", $"{slack:0.###} m");
            EditorGUILayout.LabelField("最大距離までの余裕", $"{maximum - distance:0.###} m");
            float ratio = maximum > 0f ? distance / maximum : 0f;
            Rect bar = GUILayoutUtility.GetRect(1f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
            EditorGUI.ProgressBar(bar, Mathf.Clamp01(ratio), $"最大距離に対する使用率 {ratio * PERCENT_SCALE:0.0}%");
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("実行時の形状", EditorStyles.boldLabel);
        if (!playing)
        {
            EditorGUILayout.HelpBox("Edit Modeでは距離のみ確認できます。XPBDとメッシュの更新はPlay Modeで行います。", MessageType.Info);
            return;
        }
        if (!controller.isActiveAndEnabled || m_renderer.objectReferenceValue == null)
        {
            EditorGUILayout.HelpBox("コンポーネントが無効、または描画参照がありません。計測値を取得できません。", MessageType.Warning);
            return;
        }
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("XPBD中心線長", $"{controller.SimulatedLength:0.###} m");
            EditorGUILayout.LabelField("描画中心線長", $"{controller.RenderedLength:0.###} m");
            EditorGUILayout.LabelField("描画中心線長 − 直線距離", $"{controller.RenderedLength - distance:0.###} m");
        }
        EditorGUILayout.LabelField("計測値は直前のロープ更新結果です。たわみの深さや物理的な張力を直接示す値ではありません。", EditorStyles.wordWrappedMiniLabel);
        if (GUILayout.Button("シミュレーションを再初期化")) controller.ResetSimulation();
        if (EditorApplication.isPaused)
            EditorGUILayout.HelpBox("一時停止中です。再初期化や設定変更は次回の実行時更新で反映されます。", MessageType.Info);
    }
}
