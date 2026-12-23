#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// BoneTargetIkController の Inspector と Scene ビュー操作をわかりやすく拡張します。
/// </summary>
[CustomEditor(typeof(BoneTargetIkController))]
public class BoneTargetIkControllerEditor : Editor
{
    // SerializedProperty 参照群
    private SerializedProperty m_targetTransformProp = null;
    private SerializedProperty m_targetFollowSpeedProp = null;
    private SerializedProperty m_solveModeProp = null;
    private SerializedProperty m_rootBoneTransformProp = null;
    private SerializedProperty m_tipTransformProp = null;
    private SerializedProperty m_localAimAxisProp = null;
    private SerializedProperty m_boneSettingsProp = null;
    private SerializedProperty m_ikWeightProp = null;
    private SerializedProperty m_poseSourceModeProp = null;
    private SerializedProperty m_iterationsProp = null;
    private SerializedProperty m_positionToleranceProp = null;
    private SerializedProperty m_aimAngleToleranceProp = null;
    private SerializedProperty m_previewInEditModeProp = null;
    private SerializedProperty m_drawDebugGizmosProp = null;
    private SerializedProperty m_showSceneTargetHandleProp = null;

    // 最後に発生したセットアップエラーメッセージ
    private string m_lastSetupMessage = string.Empty;

    // 最後のメッセージがエラーかどうか
    private bool m_isLastSetupError = false;

    /// <summary>
    /// 各 SerializedProperty を取得します。
    /// </summary>
    private void OnEnable()
    {
        m_targetTransformProp = serializedObject.FindProperty("m_targetTransform");
        m_targetFollowSpeedProp = serializedObject.FindProperty("m_targetFollowSpeed");
        m_solveModeProp = serializedObject.FindProperty("m_solveMode");
        m_rootBoneTransformProp = serializedObject.FindProperty("m_rootBoneTransform");
        m_tipTransformProp = serializedObject.FindProperty("m_tipTransform");
        m_localAimAxisProp = serializedObject.FindProperty("m_localAimAxis");
        m_boneSettingsProp = serializedObject.FindProperty("m_boneSettings");
        m_ikWeightProp = serializedObject.FindProperty("m_ikWeight");
        m_poseSourceModeProp = serializedObject.FindProperty("m_poseSourceMode");
        m_iterationsProp = serializedObject.FindProperty("m_iterations");
        m_positionToleranceProp = serializedObject.FindProperty("m_positionTolerance");
        m_aimAngleToleranceProp = serializedObject.FindProperty("m_aimAngleTolerance");
        m_previewInEditModeProp = serializedObject.FindProperty("m_previewInEditMode");
        m_drawDebugGizmosProp = serializedObject.FindProperty("m_drawDebugGizmos");
        m_showSceneTargetHandleProp = serializedObject.FindProperty("m_showSceneTargetHandle");
    }

    /// <summary>
    /// わかりやすい手順形式のカスタム Inspector を描画します。
    /// </summary>
    public override void OnInspectorGUI()
    {
        BoneTargetIkController controller = (BoneTargetIkController)target;
        serializedObject.Update();

        // 現在の動作ステータスと設定ガイドを表示
        DrawStatusBanner(controller);

        EditorGUILayout.Space(4.0f);

        // ステップ 1：ターゲット設定
        DrawTargetSection(controller);

        EditorGUILayout.Space(6.0f);

        // ステップ 2：ボーンと先端のかんたん設定
        DrawBoneSetupSection(controller);

        EditorGUILayout.Space(6.0f);

        // ステップ 3：IK 調整と詳細設定
        DrawIkAdjustmentSection();

        EditorGUILayout.Space(6.0f);

        // ステップ 4：シーンビュープレビューと基準ポーズ操作
        DrawPreviewAndPoseSection(controller);

        bool hasChanged = serializedObject.ApplyModifiedProperties();
        if (hasChanged && !Application.isPlaying)
        {
            // プレビュー OFF に切り替えた直後に基準ポーズへ戻す
            if (!controller.PreviewInEditMode)
            {
                controller.RestoreInitialPose();
            }

            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// Scene ビュー上でターゲットを直接ドラッグ移動できるハンドルを描画します。
    /// </summary>
    private void OnSceneGUI()
    {
        BoneTargetIkController controller = (BoneTargetIkController)target;
        if (controller == null || !controller.ShowSceneTargetHandle || controller.TargetTransform == null)
        {
            return;
        }

        Transform targetTransform = controller.TargetTransform;

        // ターゲット名のラベルを表示
        Handles.Label(
            targetTransform.position + (Vector3.up * 0.1f),
            $"IK Target ({targetTransform.name})");

        // ターゲットの位置を直接ドラッグできるハンドルを表示
        EditorGUI.BeginChangeCheck();
        Vector3 newPosition = Handles.PositionHandle(targetTransform.position, Quaternion.identity);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(targetTransform, "Move IK Target");
            targetTransform.position = newPosition;
            EditorUtility.SetDirty(targetTransform);
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// 現在の動作状態や未設定項目の案内バナーを描画します。
    /// </summary>
    private void DrawStatusBanner(BoneTargetIkController controller)
    {
        if (controller.TargetTransform == null)
        {
            EditorGUILayout.HelpBox(
                "ターゲットオブジェクトが未設定です。「1. ターゲット設定」で割り当てるか、「ターゲットを自動作成」ボタンを押してください。",
                MessageType.Warning);
            return;
        }

        if (controller.BoneSettings.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "制御ボーンが未設定です。「2. ボーン・先端設定」で開始ボーンと先端ボーンを指定し、「ボーンチェーンを自動取得」を押してください。",
                MessageType.Warning);
            return;
        }

        // 位置追従モードで先端がボーンリスト末尾と同じ場合の注意表示
        Transform resolvedTip = controller.ResolveTipTransform();
        if (controller.SolveMode == IkSolveMode.IK_MODE_POSITION &&
            resolvedTip != null &&
            controller.BoneSettings[controller.BoneSettings.Count - 1].BoneTransform == resolvedTip)
        {
            EditorGUILayout.HelpBox(
                "IK_MODE_POSITION では、先端（Tip Transform）に制御ボーンより子階層のオブジェクト（手先・指先など）を指定してください。",
                MessageType.Warning);
            return;
        }

        // 正常動作中のステータス表示
        string statusText;
        if (Application.isPlaying)
        {
            string modeLabel = controller.HasActiveAnimationDriver()
                ? "アニメーション上書きモードで動作中"
                : "アニメーションなし（基準ポーズ追従）で動作中";
            statusText = $"Play モード：{modeLabel}";
        }
        else
        {
            statusText = controller.PreviewInEditMode
                ? "Edit モード：Scene ビューでリアルタイムプレビュー中（ターゲットを動かして確認できます）"
                : "Edit モード：プレビュー停止中（下の「シーンビューでリアルタイム確認」をオンにすると確認できます）";
        }

        EditorGUILayout.HelpBox(statusText, MessageType.Info);
    }

    /// <summary>
    /// ターゲット設定セクションを描画します。
    /// </summary>
    private void DrawTargetSection(BoneTargetIkController controller)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("1. ターゲット設定", EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(m_targetTransformProp, new GUIContent("ターゲット (Target)"));
        EditorGUILayout.PropertyField(m_targetFollowSpeedProp, new GUIContent("追従速度 (0で即時)"));

        // ワンクリックでターゲットを作成できるボタン
        if (GUILayout.Button("先端の前方にターゲットを自動作成"))
        {
            Undo.RecordObject(controller, "Assign Auto Created IK Target");
            Transform createdTarget = controller.CreateDefaultTargetObject();
            Undo.RegisterCreatedObjectUndo(createdTarget.gameObject, "Create IK Target");
            EditorUtility.SetDirty(controller);
            serializedObject.Update();
            SceneView.RepaintAll();
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// ボーン設定および自動構築セクションを描画します。
    /// </summary>
    private void DrawBoneSetupSection(BoneTargetIkController controller)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("2. ボーン・先端設定", EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(m_solveModeProp, new GUIContent("IK モード"));
        EditorGUILayout.PropertyField(m_rootBoneTransformProp, new GUIContent("開始ボーン (親側)"));
        EditorGUILayout.PropertyField(m_tipTransformProp, new GUIContent("先端 Transform (子側)"));

        // 自動取得ボタン
        if (GUILayout.Button("開始ボーン ～ 先端 からボーンリストを自動取得"))
        {
            serializedObject.ApplyModifiedProperties();
            Undo.RecordObject(controller, "Build IK Bone Chain");

            bool succeeded = controller.BuildBoneChainFromRootToTip(out string errorMessage);
            if (succeeded)
            {
                m_isLastSetupError = false;
                m_lastSetupMessage = $"{controller.BoneSettings.Count} 本のボーンを親→子順で自動設定しました。";
                EditorUtility.SetDirty(controller);
            }
            else
            {
                m_isLastSetupError = true;
                m_lastSetupMessage = errorMessage;
            }

            serializedObject.Update();
            SceneView.RepaintAll();
        }

        if (!string.IsNullOrEmpty(m_lastSetupMessage))
        {
            EditorGUILayout.HelpBox(
                m_lastSetupMessage,
                m_isLastSetupError ? MessageType.Error : MessageType.Info);
        }

        // エイムモード時のみエイム軸とワンクリックプリセットを表示
        if ((IkSolveMode)m_solveModeProp.enumValueIndex == IkSolveMode.IK_MODE_AIM)
        {
            EditorGUILayout.Space(4.0f);
            EditorGUILayout.PropertyField(m_localAimAxisProp, new GUIContent("先端の正面軸 (Local Aim Axis)"));
            DrawAimAxisPresetButtons();
        }

        EditorGUILayout.Space(4.0f);
        EditorGUILayout.PropertyField(m_boneSettingsProp, new GUIContent("制御ボーン一覧（親 → 子）"), true);

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// エイム軸をワンクリックで切り替えられるプリセットボタン群を描画します。
    /// </summary>
    private void DrawAimAxisPresetButtons()
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.PrefixLabel("軸プリセット");

        if (GUILayout.Button("+Z"))
        {
            m_localAimAxisProp.vector3Value = Vector3.forward;
        }
        if (GUILayout.Button("-Z"))
        {
            m_localAimAxisProp.vector3Value = Vector3.back;
        }
        if (GUILayout.Button("+Y"))
        {
            m_localAimAxisProp.vector3Value = Vector3.up;
        }
        if (GUILayout.Button("-Y"))
        {
            m_localAimAxisProp.vector3Value = Vector3.down;
        }
        if (GUILayout.Button("+X"))
        {
            m_localAimAxisProp.vector3Value = Vector3.right;
        }
        if (GUILayout.Button("-X"))
        {
            m_localAimAxisProp.vector3Value = Vector3.left;
        }

        EditorGUILayout.EndHorizontal();
    }

    /// <summary>
    /// IK ウェイトや計算精度の設定セクションを描画します。
    /// </summary>
    private void DrawIkAdjustmentSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("3. IK 調整・動作モード", EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(m_ikWeightProp, new GUIContent("全体の IK 強さ (Weight)"));
        EditorGUILayout.PropertyField(m_poseSourceModeProp, new GUIContent("基準ポーズの扱い"));
        EditorGUILayout.PropertyField(m_iterationsProp, new GUIContent("反復計算回数"));

        if ((IkSolveMode)m_solveModeProp.enumValueIndex == IkSolveMode.IK_MODE_POSITION)
        {
            EditorGUILayout.PropertyField(m_positionToleranceProp, new GUIContent("許容誤差距離 (m)"));
        }
        else
        {
            EditorGUILayout.PropertyField(m_aimAngleToleranceProp, new GUIContent("許容誤差角度 (度)"));
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// シーンビュープレビューおよび基準ポーズ管理セクションを描画します。
    /// </summary>
    private void DrawPreviewAndPoseSection(BoneTargetIkController controller)
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("4. シーンビュープレビュー・基準ポーズ", EditorStyles.boldLabel);

        EditorGUILayout.PropertyField(m_previewInEditModeProp, new GUIContent("シーンビューでリアルタイム確認"));
        EditorGUILayout.PropertyField(m_showSceneTargetHandleProp, new GUIContent("選択中にターゲット操作ハンドル表示"));
        EditorGUILayout.PropertyField(m_drawDebugGizmosProp, new GUIContent("デバッグギズモ表示"));

        EditorGUILayout.Space(4.0f);
        EditorGUILayout.BeginHorizontal();

        // 基準ポーズの再記録ボタン
        if (GUILayout.Button("現在の姿勢を基準ポーズに記録"))
        {
            Undo.RecordObject(controller, "Capture IK Initial Pose");
            controller.CaptureInitialPose();
            EditorUtility.SetDirty(controller);
            SceneView.RepaintAll();
        }

        // 基準ポーズへの復元ボタン
        if (GUILayout.Button("基準ポーズへ戻す"))
        {
            controller.RestoreInitialPose();
            SceneView.RepaintAll();
        }

        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }
}
#endif