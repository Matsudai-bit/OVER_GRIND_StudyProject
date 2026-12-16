#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>状態表示、マニュアル、バックアップ閲覧を担当します。</summary>
internal static class PrefabVariantMigrationPresentationEditor
{
    /// <summary>テーマに応じた色と文字で状態を表示します。</summary>
    internal static void Status(string message, int kind, float width = 0)
    {
        Color[] colors = EditorGUIUtility.isProSkin
            ? new[] { new Color(.48f,.76f,1f), new Color(.48f,.88f,.58f), new Color(1f,.78f,.35f), new Color(1f,.48f,.48f) }
            : new[] { new Color(.08f,.32f,.65f), new Color(.05f,.42f,.18f), new Color(.55f,.32f,.02f), new Color(.72f,.08f,.08f) };
        var style = new GUIStyle(EditorStyles.boldLabel) { wordWrap = width == 0 };
        style.normal.textColor = colors[Mathf.Clamp(kind, 0, 3)];
        if (width > 0) GUILayout.Label(message, style, GUILayout.Width(width));
        else EditorGUILayout.LabelField(message, style);
    }

    /// <summary>操作手順と制約を表示します。</summary>
    internal static void DrawManual(ref Vector2 scroll)
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        Section("概要・使用場面", "ステージ固有Prefabから共通Baseを抽出します。Sceneに未Applyの変更がある場合はScene移行を使用してください。");
        Section("Scene Instance方式（推奨）", "1. 正常動作するSceneを保存しGitでCommit。\n2. Scene移行タブでHierarchyのS1_GameRootを指定。\n3. 新規Prefabへ保存（S1_GameRoot_SceneMigration.prefabなど）。\n4. 対象設定に戻りBase保存先を指定。\n5. 共通化設定、事前検証、変換を順に実行。\n6. Scene移行タブで変換済みVariantを指定して接続変更。\n7. Play Mode、保存・再読み込み後の動作を確認。元Prefabは残ります。");
        Section("Prefab Asset方式", "対象設定でProjectのRegular Prefabを指定します。元GUIDを維持する方式ですが、Scene上の未Apply変更や既存Overrideの完全維持は保証しません。");
        Section("共通化設定", "チェックON = BASE、OFF = VARIANT。RootはBASE固定。Nested Prefab内部は個別選択できません。BaseからVariant専用Objectへの参照はVariant Overrideとして復元を試みます。");
        Section("事前検証・結果", "赤: エラー、黄: 警告、緑: 処理完了、青: 情報。参照処理件数の一致は参照先の完全一致を保証しません。Local File IDの変化やログを確認してください。");
        Section("トラブルシューティング", "Missing Scriptや重複名は事前検証で確認。Scene接続変更時の差分はUndoを試みます。参照切れやゲーム動作の変化があれば保存せず、Gitで復元してください。既にnullになった参照は推測復元できません。");
        Section("制約・バックアップ", "Scene外部参照の専用復元、Timeline専用検証、保存後の自動再比較は未対応。バックアップタブは閲覧専用です。復元はGitを優先し、Prefab・meta・関連Sceneを整合した状態へ戻してください。");
        EditorGUILayout.EndScrollView();
    }

    private static void Section(string title, string body)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(body, EditorStyles.wordWrappedLabel);
        }
        EditorGUILayout.Space();
    }

    /// <summary>バックアップ保存先を閲覧します。ファイルは変更しません。</summary>
    internal static void DrawBackups(ref Vector2 scroll)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PrefabMigrationBackups");
        EditorGUILayout.HelpBox("閲覧専用。復元はGitを優先してください。", MessageType.Info);
        EditorGUILayout.SelectableLabel(path, GUILayout.Height(EditorGUIUtility.singleLineHeight));
        using (new EditorGUI.DisabledScope(!Directory.Exists(path)))
            if (GUILayout.Button("バックアップフォルダを開く")) EditorUtility.RevealInFinder(path);
        if (!Directory.Exists(path)) EditorGUILayout.HelpBox("バックアップはまだありません。", MessageType.Warning);
    }
}
#endif
