// RopeParameterAssetEditor.cs
// Visual Rope / Unity 6.3
// ロープの共有パラメータを用途別に調整するInspectorです。

using UnityEditor;
using UnityEngine;

/// <summary>
/// 描画用ロープのパラメータをタブ別に編集します。
/// </summary>
[CustomEditor(typeof(RopeParameterAsset))]
public sealed class RopeParameterAssetEditor : Editor
{
    // タブの分類
    private enum ParameterTab
    {
        BASIC,
        PHYSICS,
        SOLVER,
        VISUAL
    }

    // タブの表示名
    private static readonly string[] TAB_LABELS = { "基本", "物理", "品質", "演出" };
    // 伸長率の百分率変換係数
    private const float PERCENT_SCALE = 100f;
    // 直径への変換係数
    private const float DIAMETER_SCALE = 2f;
    // Runtimeの公開設定範囲と合わせる
    private const float MIN_POSITIVE_VALUE = 0.001f;
    private const int MIN_SEGMENTS = 2;
    private const int MAX_SEGMENTS = 256;
    private const int MIN_SOLVER_COUNT = 1;
    private const int MAX_SOLVER_COUNT = 16;

    // 現在選択中のタブ
    private ParameterTab m_selectedTab;
    // タブ内のSerializedProperty参照
    private SerializedProperty m_restLength;
    private SerializedProperty m_radius;
    private SerializedProperty m_linearDensity;
    private SerializedProperty m_maxStretchRatio;
    private SerializedProperty m_stretchCompliance;
    private SerializedProperty m_useBendConstraint;
    private SerializedProperty m_bendCompliance;
    private SerializedProperty m_damping;
    private SerializedProperty m_gravityScale;
    private SerializedProperty m_segmentCount;
    private SerializedProperty m_substepCount;
    private SerializedProperty m_solverIterations;
    private SerializedProperty m_useTetherConstraints;
    private SerializedProperty m_straightenWhenTaut;
    private SerializedProperty m_teleportDistance;

    /// <summary>既存アセットのシリアライズ項目を取得します。</summary>
    private void OnEnable()
    {
        m_restLength = serializedObject.FindProperty("m_restLength");
        m_radius = serializedObject.FindProperty("m_radius");
        m_linearDensity = serializedObject.FindProperty("m_linearDensity");
        m_maxStretchRatio = serializedObject.FindProperty("m_maxStretchRatio");
        m_stretchCompliance = serializedObject.FindProperty("m_stretchCompliance");
        m_useBendConstraint = serializedObject.FindProperty("m_useBendConstraint");
        m_bendCompliance = serializedObject.FindProperty("m_bendCompliance");
        m_damping = serializedObject.FindProperty("m_damping");
        m_gravityScale = serializedObject.FindProperty("m_gravityScale");
        m_segmentCount = serializedObject.FindProperty("m_segmentCount");
        m_substepCount = serializedObject.FindProperty("m_substepCount");
        m_solverIterations = serializedObject.FindProperty("m_solverIterations");
        m_useTetherConstraints = serializedObject.FindProperty("m_useTetherConstraints");
        m_straightenWhenTaut = serializedObject.FindProperty("m_straightenWhenTaut");
        m_teleportDistance = serializedObject.FindProperty("m_teleportDistance");
    }

    /// <summary>用途ごとのパラメータ調整画面を描画します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawTitle();
        m_selectedTab = (ParameterTab)GUILayout.Toolbar((int)m_selectedTab, TAB_LABELS);
        EditorGUILayout.Space();

        // タブに応じて必要な設定のみ表示する。
        switch (m_selectedTab)
        {
            case ParameterTab.BASIC: DrawBasicTab(); break;
            case ParameterTab.PHYSICS: DrawPhysicsTab(); break;
            case ParameterTab.SOLVER: DrawSolverTab(); break;
            case ParameterTab.VISUAL: DrawVisualTab(); break;
        }

        serializedObject.ApplyModifiedProperties();
        DrawSummary();
    }

    /// <summary>ツールの目的と共有アセットの注意事項を表示します。</summary>
    private static void DrawTitle()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("VISUAL ROPE / XPBD", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("長さ・たわみ・揺れ・描画品質の調整", EditorStyles.wordWrappedMiniLabel);
        }
        EditorGUILayout.HelpBox("共有アセットです。同じ設定を参照する全ロープに反映されます。Play中のアセット変更も終了後に残る場合があります。", MessageType.Info);
    }

    /// <summary>自然長・太さ・伸長上限を編集します。</summary>
    private void DrawBasicTab()
    {
        EditorGUILayout.LabelField("形状と移動可能範囲", EditorStyles.boldLabel);
        DrawField(m_restLength, "自然長 (m)", "余長が増えるほど、たわみが発生する余地が増えます。");
        DrawField(m_radius, "描画半径 (m)", "描画専用。物理演算には影響しません。");
        DrawField(m_maxStretchRatio, "最大伸長率", "0.05 = 5%。接続点間の最大許容距離に使用します。");
        EditorGUILayout.HelpBox("吊り下がり中は接続点間距離を自然長付近に設定し、着地後に余長が生まれるようにすると自然です。", MessageType.None);
    }

    /// <summary>伸縮・曲げ・揺れの特性を編集します。</summary>
    private void DrawPhysicsTab()
    {
        EditorGUILayout.LabelField("素材・たわみ", EditorStyles.boldLabel);
        DrawField(m_linearDensity, "線密度 (kg/m)", "単位長さあたりの質量。拘束補正にも影響します。");
        DrawField(m_stretchCompliance, "伸長コンプライアンス", "小さいほど伸縮しにくくなります。0は硬い距離拘束です。");
        DrawField(m_useBendConstraint, "曲げ拘束を使用", "急な折れを緩和する簡易曲げ拘束です。");
        using (new EditorGUI.DisabledScope(!m_useBendConstraint.boolValue))
        {
            DrawField(m_bendCompliance, "曲げコンプライアンス", "大きいほど曲がりやすくなります。分割数を変えると再調整が必要です。");
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("揺れ・外力", EditorStyles.boldLabel);
        DrawField(m_damping, "減衰率 (1/s)", "大きいほど揺れが早く収まります。");
        DrawField(m_gravityScale, "重力倍率", "UnityのPhysics.gravityに対する倍率です。");
        EditorGUILayout.HelpBox("コンプライアンスは剛性と逆方向の調整値です。値を大きくするほど拘束が柔らかくなります。", MessageType.Info);
    }

    /// <summary>拘束の収束品質と計算負荷を調整します。</summary>
    private void DrawSolverTab()
    {
        EditorGUILayout.LabelField("ソルバ品質", EditorStyles.boldLabel);
        DrawField(m_segmentCount, "区間数", "粒子数は区間数+1。変更時にシミュレーションが初期化されます。");
        DrawField(m_substepCount, "最小サブステップ数", "実際の分割数はフレーム時間に応じて増える場合があります。");
        DrawField(m_solverIterations, "拘束反復数 / step", "各サブステップの反復回数です。");
        DrawField(m_useTetherConstraints, "補助距離拘束を使用", "両端からの距離上限で長いロープの過剰な伸びを抑えます。");
        EditorGUILayout.HelpBox("区間数・サブステップ数・反復数を増やすとCPU負荷が増加します。品質と見た目をPlay中に比較してください。", MessageType.None);
    }

    /// <summary>物理結果とは独立した描画補正を編集します。</summary>
    private void DrawVisualTab()
    {
        EditorGUILayout.LabelField("描画補正・安定化", EditorStyles.boldLabel);
        DrawField(m_straightenWhenTaut, "張り時の直線化", "最大伸長距離へ近づくほど、描画だけを直線に寄せます。");
        DrawField(m_teleportDistance, "再初期化距離 (m/frame)", "接続点が1フレームで指定距離以上動くと再初期化します。0で無効です。");
        EditorGUILayout.HelpBox("直線化を無効にすると範囲内ではXPBDの形状をそのまま確認できます。最大距離超過時は設定に関わらず直線表示されます。", MessageType.Info);
    }

    /// <summary>項目名と用途を表示します。</summary>
    /// <param name="property">対象のシリアライズ項目。</param>
    /// <param name="label">表示名。</param>
    /// <param name="description">用途・調整方向。</param>
    private static void DrawField(SerializedProperty property, string label, string description)
    {
        // 上下配置にして、幅の狭いInspectorでも数値欄を確保する。
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(new GUIContent(label, description), EditorStyles.boldLabel);
            // 属性のRange・Minを維持しつつ標準のHeaderとの重複を避ける。
            if (property.propertyType == SerializedPropertyType.Boolean)
                property.boolValue = EditorGUILayout.Toggle("有効", property.boolValue);
            else if (property.propertyType == SerializedPropertyType.Integer)
            {
                int minimum = property.name == "m_segmentCount" ? MIN_SEGMENTS : MIN_SOLVER_COUNT;
                int maximum = property.name == "m_segmentCount" ? MAX_SEGMENTS : MAX_SOLVER_COUNT;
                property.intValue = EditorGUILayout.IntSlider(property.intValue, minimum, maximum);
            }
            else
            {
                bool requiresPositive = property.name == "m_restLength" || property.name == "m_radius" || property.name == "m_linearDensity";
                float minimum = requiresPositive ? MIN_POSITIVE_VALUE : 0f;
                // 小さなコンプライアンスも直接入力できるよう、線形スライダーは使用しない。
                property.floatValue = Mathf.Max(minimum, EditorGUILayout.FloatField(property.floatValue));
            }
            EditorGUILayout.LabelField(description, EditorStyles.wordWrappedMiniLabel);
        }
    }

    /// <summary>設定から導出される長さと計算量の目安を表示します。</summary>
    private void DrawSummary()
    {
        var parameters = (RopeParameterAsset)target;
        EditorGUILayout.Space();
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("設定サマリー", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("最大接続距離", $"{parameters.RestLength * (1f + parameters.MaxStretchRatio):0.###} m");
            EditorGUILayout.LabelField("許容伸長率", $"{parameters.MaxStretchRatio * PERCENT_SCALE:0.##}%");
            EditorGUILayout.LabelField("描画直径", $"{parameters.Radius * DIAMETER_SCALE:0.###} m");
            EditorGUILayout.LabelField("粒子数", (parameters.SegmentCount + 1).ToString());
            EditorGUILayout.LabelField("最小拘束走査回数 / frame", (parameters.SubstepCount * parameters.SolverIterations).ToString());
        }
    }
}
