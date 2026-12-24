using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>チュートリアルのCueごとにHint、Manual、Movieの設定を確認・編集するウィンドウです。</summary>
public sealed class TutorialEventTuningWindow : EditorWindow
{
    private const string DEFAULT_SCENE_PATH = "Assets/Develop/Scenes/InGame/TutorialScene.unity";
    private const string CUE_DIRECTORY = "Assets/Develop/Program/ScripatableData/Tutorial";
    private const float LIST_WIDTH = 230f;

    private SceneAsset m_sceneAsset;
    private GameplayCueAsset[] m_cues = Array.Empty<GameplayCueAsset>();
    private GameplayCueAsset m_selectedCue;
    private string m_search = string.Empty;
    private Vector2 m_listScroll;
    private Vector2 m_detailScroll;

    /// <summary>Toolsメニューから調整ウィンドウを開きます。</summary>
    [MenuItem("Tools/Yagi/チュートリアル Hint・Manual・Movie調整")]
    public static void Open()
    {
        GetWindow<TutorialEventTuningWindow>("チュートリアル調整").Show();
    }

    /// <summary>標準のシーンとCue一覧を読み込みます。</summary>
    private void OnEnable()
    {
        minSize = new Vector2(860f, 560f);
        m_sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(DEFAULT_SCENE_PATH);
        RefreshCues();
        EditorApplication.hierarchyChanged += Repaint;
        EditorApplication.projectChanged += RefreshCues;
    }

    /// <summary>Editorイベントの購読を解除します。</summary>
    private void OnDisable()
    {
        EditorApplication.hierarchyChanged -= Repaint;
        EditorApplication.projectChanged -= RefreshCues;
    }

    /// <summary>対象シーンとCue別の設定を描画します。</summary>
    private void OnGUI()
    {
        CharacterDebugLiveGui.DrawHeader("チュートリアル調整",
            "左でEventを選択し、右でHint・Manual・Movieをまとめて確認・編集",
            CharacterDebugLiveGui.STATE_COLOR);

        DrawSceneSelector();
        Scene scene = GetTargetScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorGUILayout.HelpBox("対象シーンを開くと、シーン内で実際に使用しているUIとデータを確認できます。", MessageType.Info);
            return;
        }

        if (EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("再生中は設定を編集できません。", MessageType.Info);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            DrawCueList();
            DrawCueDetails(scene);
        }
    }

    /// <summary>対象シーンの選択と起動ボタンを描画します。</summary>
    private void DrawSceneSelector()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            m_sceneAsset = (SceneAsset)EditorGUILayout.ObjectField("対象シーン", m_sceneAsset, typeof(SceneAsset), false);
            using (new EditorGUI.DisabledScope(m_sceneAsset == null || EditorApplication.isPlaying))
            {
                if (GUILayout.Button("シーンを開く", GUILayout.Width(110f)) &&
                    EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    EditorSceneManager.OpenScene(AssetDatabase.GetAssetPath(m_sceneAsset));
                }
            }
            if (GUILayout.Button("再読込", GUILayout.Width(70f))) RefreshCues();
        }
    }

    /// <summary>対象シーンが開かれている場合に取得します。</summary>
    /// <returns>開いている対象シーン。未起動なら無効なシーン。</returns>
    private Scene GetTargetScene()
    {
        string path = m_sceneAsset == null ? string.Empty : AssetDatabase.GetAssetPath(m_sceneAsset);
        return string.IsNullOrEmpty(path) ? default : SceneManager.GetSceneByPath(path);
    }

    /// <summary>チュートリアル用Cueアセットを更新します。</summary>
    private void RefreshCues()
    {
        List<GameplayCueAsset> cues = new();
        foreach (string guid in AssetDatabase.FindAssets("t:GameplayCueAsset", new[] { CUE_DIRECTORY }))
        {
            GameplayCueAsset cue = AssetDatabase.LoadAssetAtPath<GameplayCueAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (cue != null) cues.Add(cue);
        }
        cues.Sort((left, right) => string.Compare(left.name, right.name, StringComparison.OrdinalIgnoreCase));
        m_cues = cues.ToArray();
        if (m_selectedCue == null && m_cues.Length > 0) m_selectedCue = m_cues[0];
        Repaint();
    }

    /// <summary>検索可能なEvent一覧を描画します。</summary>
    private void DrawCueList()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(LIST_WIDTH)))
        {
            CharacterDebugLiveGui.DrawSection($"Event一覧（{m_cues.Length}）", CharacterDebugLiveGui.STATE_COLOR);
            m_search = EditorGUILayout.TextField("検索", m_search);
            m_listScroll = EditorGUILayout.BeginScrollView(m_listScroll);
            foreach (GameplayCueAsset cue in m_cues)
            {
                if (cue == null || cue.name.IndexOf(m_search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                Color previous = GUI.backgroundColor;
                if (cue == m_selectedCue) GUI.backgroundColor = CharacterDebugLiveGui.STATE_COLOR;
                if (GUILayout.Button(cue.name, EditorStyles.miniButton, GUILayout.Height(30f))) m_selectedCue = cue;
                GUI.backgroundColor = previous;
            }
            EditorGUILayout.EndScrollView();
        }
    }

    /// <summary>選択Cueの3種類の表示内容を描画します。</summary>
    private void DrawCueDetails(Scene scene)
    {
        m_detailScroll = EditorGUILayout.BeginScrollView(m_detailScroll, GUILayout.ExpandWidth(true));
        if (m_selectedCue == null)
        {
            EditorGUILayout.HelpBox("左のEventを選択してください。", MessageType.Info);
            EditorGUILayout.EndScrollView();
            return;
        }

        CharacterDebugLiveGui.DrawSection("Event: " + m_selectedCue.name, CharacterDebugLiveGui.STATE_COLOR);
        DrawAssetLink("Cueデータ", m_selectedCue);
        HintController hintController = FindComponent<HintController>(scene);
        TutorialController manualController = FindComponent<TutorialController>(scene);
        TutorialVideoController videoController = FindComponent<TutorialVideoController>(scene);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            DrawHint(hintController);
            DrawManual(manualController);
            DrawMovie(videoController);
        }
        EditorGUILayout.EndScrollView();
    }

    /// <summary>シーン内の有効・無効なオブジェクトから対象コンポーネントを探します。</summary>
    /// <returns>見つかったコンポーネント。未配置ならnull。</returns>
    private static T FindComponent<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null) return component;
        }
        return null;
    }

    /// <summary>HintのUI対応と表示文を描画します。</summary>
    private void DrawHint(HintController controller)
    {
        CharacterDebugLiveGui.DrawSection("Hint｜短い案内", CharacterDebugLiveGui.CHARGE_COLOR);
        GameObject ui = DrawUiBinding(controller, "m_cueHintBindings", "m_hintUiObject", "Hint UI");
        if (ui == null) return;
        HintDataReceiver receiver = ui.GetComponentInChildren<HintDataReceiver>(true);
        if (receiver == null) { DrawMissing("Hint UIにHintDataReceiverがありません。"); return; }
        DrawTextData<HintDataAsset, HintTextData>(receiver, "m_hintData", "m_hintIndex", "m_hints",
            new[] { ("見出し", "m_heading"), ("本文", "m_body"), ("強調色", "m_highlightColor") });
    }

    /// <summary>ManualのUI対応と説明文を描画します。</summary>
    private void DrawManual(TutorialController controller)
    {
        CharacterDebugLiveGui.DrawSection("Manual｜操作説明", CharacterDebugLiveGui.MOVE_COLOR);
        GameObject ui = DrawUiBinding(controller, "m_cueUiBindings", "m_uiObject", "Manual UI");
        if (ui == null) return;
        ManualDataReceiver receiver = ui.GetComponentInChildren<ManualDataReceiver>(true);
        if (receiver == null) { DrawMissing("Manual UIにManualDataReceiverがありません。"); return; }
        DrawTextData<ManualDataAsset, ManualTextData>(receiver, "m_manualData", "m_manualIndex", "m_manuals",
            new[] { ("1行目 コマンド", "m_commandAssetName"), ("1行目 本文", "m_body"),
                ("画像左側の文章", "m_leftBody"), ("1行目 追加コマンド", "m_additionalCommandAssetName"),
                ("2行目 コマンド", "m_secondCommandAssetName"), ("2行目 本文", "m_secondBody"),
                ("2行目 追加コマンド", "m_secondAdditionalCommandAssetName"), ("強調色", "m_highlightColor") });
    }

    /// <summary>Cueと表示UIの対応を編集し、対象UIを返します。</summary>
    /// <returns>対応するUI。未設定ならnull。</returns>
    private GameObject DrawUiBinding(Component controller, string arrayName, string uiName, string label)
    {
        if (controller == null) { DrawMissing("シーンに対応するControllerがありません。"); return null; }
        DrawAssetLink("管理元", controller.gameObject);
        SerializedObject serialized = new(controller);
        serialized.Update();
        SerializedProperty array = serialized.FindProperty(arrayName);
        if (array == null) { DrawMissing("対応表が見つかりません。"); return null; }
        SerializedProperty binding = FindBinding(array, m_selectedCue);
        if (binding == null)
        {
            CharacterDebugLiveGui.DrawStatus("このEventには表示UIが登録されていません。", false, false);
            if (GUILayout.Button("このEventの対応を追加", GUILayout.Width(190f)))
            {
                int index = array.arraySize;
                array.InsertArrayElementAtIndex(index);
                SerializedProperty added = array.GetArrayElementAtIndex(index);
                added.FindPropertyRelative("m_cue").objectReferenceValue = m_selectedCue;
                added.FindPropertyRelative(uiName).objectReferenceValue = null;
                serialized.ApplyModifiedProperties();
            }
            return null;
        }
        SerializedProperty uiProperty = binding.FindPropertyRelative(uiName);
        EditorGUILayout.PropertyField(uiProperty, new GUIContent(label));
        GameObject ui = uiProperty.objectReferenceValue as GameObject;
        serialized.ApplyModifiedProperties();
        if (ui == null) DrawMissing(label + "が未設定です。");
        else DrawAssetLink("表示UI", ui);
        return ui;
    }

    /// <summary>対応表から指定Cueの最初の登録を取得します。</summary>
    /// <returns>最初に一致した項目。未登録ならnull。</returns>
    private static SerializedProperty FindBinding(SerializedProperty array, GameplayCueAsset cue)
    {
        for (int index = 0; index < array.arraySize; index++)
        {
            SerializedProperty element = array.GetArrayElementAtIndex(index);
            if (element.FindPropertyRelative("m_cue").objectReferenceValue == cue) return element;
        }
        return null;
    }

    /// <summary>Receiverの参照先一覧と該当テキストデータを編集します。</summary>
    private static void DrawTextData<TList, TItem>(Component receiver, string listName, string indexName,
        string itemsName, (string label, string property)[] fields)
        where TList : ScriptableObject where TItem : ScriptableObject
    {
        DrawAssetLink("表示コンポーネント", receiver);
        SerializedObject receiverData = new(receiver);
        receiverData.Update();
        EditorGUILayout.PropertyField(receiverData.FindProperty(listName), new GUIContent("データ一覧"));
        EditorGUILayout.PropertyField(receiverData.FindProperty(indexName), new GUIContent("使用番号（0から）"));
        TList list = receiverData.FindProperty(listName).objectReferenceValue as TList;
        int index = receiverData.FindProperty(indexName).intValue;
        receiverData.ApplyModifiedProperties();
        if (list == null) { DrawMissing("データ一覧が未設定です。"); return; }
        DrawAssetLink("データ一覧を開く", list);
        SerializedObject listData = new(list);
        listData.Update();
        SerializedProperty items = listData.FindProperty(itemsName);
        if (items == null || index < 0 || index >= items.arraySize)
        {
            DrawMissing("使用番号がデータ一覧の範囲外です。");
            return;
        }
        SerializedProperty itemProperty = items.GetArrayElementAtIndex(index);
        EditorGUILayout.PropertyField(itemProperty, new GUIContent("使用する文章データ"));
        TItem item = itemProperty.objectReferenceValue as TItem;
        listData.ApplyModifiedProperties();
        if (item == null) { DrawMissing("文章データが未設定です。"); return; }
        DrawAssetLink("文章データを開く", item);
        SerializedObject itemData = new(item);
        itemData.Update();
        foreach ((string label, string property) in fields)
        {
            SerializedProperty field = itemData.FindProperty(property);
            if (field != null) EditorGUILayout.PropertyField(field, new GUIContent(label), true);
        }
        itemData.ApplyModifiedProperties();
    }

    /// <summary>MovieのCue対応と動画クリップを描画します。</summary>
    private void DrawMovie(TutorialVideoController controller)
    {
        CharacterDebugLiveGui.DrawSection("Movie｜動画", CharacterDebugLiveGui.ATTACK_COLOR);
        if (controller == null) { DrawMissing("シーンに動画Controllerがありません。"); return; }
        DrawAssetLink("管理元", controller.gameObject);
        SerializedObject controllerData = new(controller);
        controllerData.Update();
        SerializedProperty list = controllerData.FindProperty("m_videoDataList");
        if (list == null) { DrawMissing("動画一覧が見つかりません。"); return; }
        int foundIndex = -1;
        for (int index = 0; index < list.arraySize; index++)
        {
            TutorialVideoData candidate = list.GetArrayElementAtIndex(index).objectReferenceValue as TutorialVideoData;
            if (candidate != null && candidate.Cue == m_selectedCue) { foundIndex = index; break; }
        }
        if (foundIndex < 0)
        {
            CharacterDebugLiveGui.DrawStatus("このEventの動画は登録されていません。", false, false);
            if (GUILayout.Button("新しい動画データを作成して登録", GUILayout.Width(240f)))
            {
                string path = AssetDatabase.GenerateUniqueAssetPath(
                    $"{CUE_DIRECTORY}/TutorialVideo_{m_selectedCue.name}.asset");
                TutorialVideoData created = CreateInstance<TutorialVideoData>();
                AssetDatabase.CreateAsset(created, path);
                SerializedObject createdData = new(created);
                createdData.FindProperty("m_cue").objectReferenceValue = m_selectedCue;
                createdData.ApplyModifiedProperties();
                int index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                list.GetArrayElementAtIndex(index).objectReferenceValue = created;
                controllerData.ApplyModifiedProperties();
                Selection.activeObject = created;
                EditorGUIUtility.PingObject(created);
                return;
            }
            if (GUILayout.Button("既存動画データの登録枠を追加", GUILayout.Width(240f)))
            {
                int index = list.arraySize;
                list.InsertArrayElementAtIndex(index);
                list.GetArrayElementAtIndex(index).objectReferenceValue = null;
                controllerData.ApplyModifiedProperties();
                controllerData.Update();
            }
            DrawUnassignedMovieSlots(list, controllerData);
            return;
        }
        SerializedProperty dataProperty = list.GetArrayElementAtIndex(foundIndex);
        EditorGUILayout.PropertyField(dataProperty, new GUIContent("動画データ"));
        TutorialVideoData data = dataProperty.objectReferenceValue as TutorialVideoData;
        controllerData.ApplyModifiedProperties();
        if (data == null) { DrawMissing("動画データが未設定です。"); return; }
        DrawAssetLink("動画データを開く", data);
        SerializedObject videoData = new(data);
        videoData.Update();
        EditorGUILayout.PropertyField(videoData.FindProperty("m_cue"), new GUIContent("対象Event"));
        EditorGUILayout.PropertyField(videoData.FindProperty("m_videoClip"), new GUIContent("再生動画"));
        videoData.ApplyModifiedProperties();
        if (data.VideoClip == null) DrawMissing("再生動画が未設定です。");
    }

    /// <summary>未割当の動画データ枠を選択できるようにします。</summary>
    private static void DrawUnassignedMovieSlots(SerializedProperty list, SerializedObject controllerData)
    {
        for (int index = 0; index < list.arraySize; index++)
        {
            SerializedProperty slot = list.GetArrayElementAtIndex(index);
            if (slot.objectReferenceValue != null) continue;
            EditorGUILayout.PropertyField(slot, new GUIContent($"未設定の動画枠 {index + 1}"));
        }
        controllerData.ApplyModifiedProperties();
        EditorGUILayout.HelpBox("動画データの対象CueをこのEventに設定し、上の枠へ登録してください。", MessageType.Info);
    }

    /// <summary>参照先をInspectorで開くボタンを描画します。</summary>
    private static void DrawAssetLink(string label, UnityEngine.Object target)
    {
        if (target == null) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.ObjectField(label, target, typeof(UnityEngine.Object), true);
            if (GUILayout.Button("開く", GUILayout.Width(50f)))
            {
                Selection.activeObject = target;
                EditorGUIUtility.PingObject(target);
            }
        }
    }

    /// <summary>参照不足を目立つ色で示します。</summary>
    private static void DrawMissing(string message)
    {
        CharacterDebugLiveGui.DrawStatus(message, false, true);
    }
}
