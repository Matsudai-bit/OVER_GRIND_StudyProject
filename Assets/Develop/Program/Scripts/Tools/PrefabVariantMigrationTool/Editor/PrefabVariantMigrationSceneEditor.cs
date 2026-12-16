#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Scene上の実体を新規Prefabへ保存し、検証付きで接続を変更します。</summary>
public sealed class PrefabVariantMigrationSceneEditor : EditorWindow
{
    // 移行対象のScene Instanceと変換済みVariant。
    [SerializeField] private GameObject m_sceneRoot;
    [SerializeField] private GameObject m_variant;
    private Vector2 m_scroll;
    private string m_report = string.Empty;
    private bool m_failed;

    /// <summary>Scene移行ウィンドウを開きます。</summary>
    [MenuItem("Tools/Prefab Variant Migration - Scene Instance")]
    public static void OpenWindow()
    {
        GetWindow<PrefabVariantMigrationSceneEditor>("Scene Instance Migration");
    }

    private void OnGUI()
    {
        DrawPanel(null);
    }

    /// <summary>統合ウィンドウからScene移行操作を描画します。</summary>
    internal void DrawPanel(Action<GameObject> onCreated)
    {
        m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
        EditorGUILayout.LabelField("Scene Instance 移行", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("元Prefabは変更しません。Sceneの現在値を新規Regular Prefabへ保存し、既存ツールでVariant化してから接続を変更します。", MessageType.Info);
        m_sceneRoot = (GameObject)EditorGUILayout.ObjectField("Scene Root", m_sceneRoot, typeof(GameObject), true);
        using (new EditorGUI.DisabledScope(!IsValidRoot(m_sceneRoot)))
        {
            if (GUILayout.Button("1. Sceneの状態を新規Prefabへ保存")) Execute(() => { GameObject asset = CreateSnapshotPrefab(); if (asset != null) onCreated?.Invoke(asset); });
            m_variant = (GameObject)EditorGUILayout.ObjectField("変換済みVariant", m_variant, typeof(GameObject), false);
            using (new EditorGUI.DisabledScope(m_variant == null || PrefabUtility.GetPrefabAssetType(m_variant) != PrefabAssetType.Variant))
                if (GUILayout.Button("3. 接続変更・差分検証")) Execute(ReplaceAndValidate);
        }
        EditorGUILayout.HelpBox("2. 通常のPrefab Variant Migrationで、手順1の新規Prefabを選択しBaseを設定して変換してください。\n3. 変換済みPrefabを指定します。Sceneは保存せず、差分があればUndoで復元します。元PrefabのGUIDを引き継ぐ方式ではありません。", MessageType.Warning);
        if (!IsValidRoot(m_sceneRoot)) EditorGUILayout.HelpBox("Hierarchy上の最外側Prefab Instanceを指定してください。Play Mode・Prefab Modeでは実行できません。", MessageType.Warning);
        if (!string.IsNullOrEmpty(m_report))
        {
            PrefabVariantMigrationPresentationEditor.Status(m_failed ? "失敗" : "処理結果（実ゲーム未検証）", m_failed ? 3 : 1);
            EditorGUILayout.TextArea(m_report, GUILayout.MinHeight(100));
        }
        EditorGUILayout.EndScrollView();
    }

    private static bool IsValidRoot(GameObject root)
    {
        return root != null && !EditorUtility.IsPersistent(root) && root.scene.IsValid()
            && root.scene.isLoaded && !EditorSceneManager.IsPreviewScene(root.scene)
            && PrefabStageUtility.GetPrefabStage(root) == null
            && PrefabUtility.IsOutermostPrefabInstanceRoot(root)
            && !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    private void Execute(Action action)
    {
        try { m_failed = false; action(); }
        catch (Exception exception) { m_failed = true; m_report = exception.ToString(); Debug.LogError(m_report); }
        finally { EditorUtility.ClearProgressBar(); }
    }

    /// <summary>SceneのOverrideを含む複製を作り、外側だけUnpackして保存します。</summary>
    private GameObject CreateSnapshotPrefab()
    {
        if (!IsValidRoot(m_sceneRoot)) throw new InvalidOperationException("Scene Rootが無効です。");
        string path = EditorUtility.SaveFilePanelInProject("新規移行元Prefab", m_sceneRoot.name + "_SceneMigration", "prefab", "既存Prefabとは異なる名前を指定してください。");
        if (string.IsNullOrEmpty(path)) return null;
        if (File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
            throw new InvalidOperationException("既存Assetへの上書きは禁止です。");
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            // Scene上の現在値を複製し、元Instanceには変更を加えません。
            GameObject clone = Object.Instantiate(m_sceneRoot);
            SceneManager.MoveGameObjectToScene(clone, preview);
            clone.name = m_sceneRoot.name;
            if (PrefabUtility.IsAnyPrefabInstanceRoot(clone))
                PrefabUtility.UnpackPrefabInstance(clone, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            PrefabUtility.SaveAsPrefabAsset(clone, path, out bool success);
            if (!success) throw new InvalidOperationException("Prefab保存失敗: " + path);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (PrefabUtility.GetPrefabAssetType(asset) != PrefabAssetType.Regular)
                throw new InvalidOperationException("Regular Prefabとして保存できませんでした: " + path);
            Selection.activeObject = asset;
            m_report = "保存完了: " + path + "\nScene外部参照はPrefabに保存できません。接続変更時の差分検証で確認します。Nested Prefab接続も変換前に確認してください。";
            return asset;
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }

    /// <summary>開いているSceneのObject識別子とシリアライズ状態を記録します。</summary>
    private static Dictionary<int, string> CaptureScenes()
    {
        var snapshot = new Dictionary<int, string>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) continue;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            {
                CaptureObject(transform.gameObject, snapshot);
                foreach (Component component in transform.GetComponents<Component>())
                {
                    if (component == null) throw new InvalidOperationException("Missing Script: " + transform.name);
                    CaptureObject(component, snapshot);
                }
            }
        }
        return snapshot;
    }

    private static void CaptureObject(Object target, Dictionary<int, string> snapshot)
    {
        // Prefab接続自体の変更は比較対象外。その他のJSON差分は保守的に拒否します。
        string json = EditorJsonUtility.ToJson(target, true);
        json = Regex.Replace(json, @"(?m)^\s*""m_(CorrespondingSourceObject|PrefabInstance|PrefabAsset)""\s*:\s*\{[^}]*\},?\s*", string.Empty);
        snapshot.Add(target.GetInstanceID(), target.GetType().FullName + "\n" + json);
    }

    /// <summary>接続変更前後を比較し、差分があればUndoで戻します。</summary>
    private void ReplaceAndValidate()
    {
        if (!IsValidRoot(m_sceneRoot) || m_variant == null || PrefabUtility.GetPrefabAssetType(m_variant) != PrefabAssetType.Variant)
            throw new InvalidOperationException("対象が無効です。");
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && (scene.isDirty || string.IsNullOrEmpty(scene.path)))
                throw new InvalidOperationException("開いているSceneをすべて保存してください。");
        }
        if (!EditorUtility.DisplayDialog("接続変更", "Sceneの接続を変更します。差分があればUndoします。保存済みSceneファイルは上書きしません。", "実行", "中止")) return;
        var before = CaptureScenes();
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Scene Variant Migration");
        try
        {
            var settings = new PrefabReplacingSettings { objectMatchMode = ObjectMatchMode.ByHierarchy, logInfo = true };
            PrefabUtility.ReplacePrefabAssetOfPrefabInstance(m_sceneRoot, m_variant, settings, InteractionMode.UserAction);
            var after = CaptureScenes();
            var differences = new List<string>();
            foreach (var pair in before)
                if (!after.TryGetValue(pair.Key, out string value) || value != pair.Value)
                    differences.Add("変更または消失: InstanceID=" + pair.Key + " " + pair.Value.Split('\n')[0]);
            foreach (var pair in after)
                if (!before.ContainsKey(pair.Key)) differences.Add("追加: InstanceID=" + pair.Key);
            if (differences.Count != 0) throw new InvalidOperationException("差分検出: " + differences.Count + "件\n" + string.Join("\n", differences));
            Undo.CollapseUndoOperations(group);
            m_report = "接続変更・メモリ上の比較完了。Sceneは未保存です。Play Modeと保存・再読み込み後の動作を確認してください。";
        }
        catch
        {
            Undo.RevertAllDownToGroup(group);
            throw;
        }
    }
}
#endif
