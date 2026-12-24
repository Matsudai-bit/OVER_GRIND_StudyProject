#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Prefab Variant移行に必要な解析・変換処理を提供します。
/// </summary>
internal static class PrefabVariantMigrationUtilityEditor
{
    // UnityのRecovery用Sceneは移行対象の外部参照修復から除外します。
    private const string RECOVERY_ASSET_DIRECTORY_PREFIX =
        "Assets/_Recovery/";

    /// <summary>
    /// 検証メッセージの重要度です。
    /// </summary>
    internal enum IssueSeverity
    {
        INFO,
        WARNING,
        ERROR
    }

    /// <summary>
    /// 検証結果の1項目です。
    /// </summary>
    internal sealed class ValidationIssue
    {
        public IssueSeverity Severity { get; }
        public string Title { get; }
        public string Message { get; }

        public ValidationIssue(
            IssueSeverity severity,
            string title,
            string message)
        {
            Severity = severity;
            Title = title;
            Message = message;
        }
    }

    /// <summary>
    /// 変換前の解析結果です。
    /// </summary>
    internal sealed class AnalysisResult
    {
        public readonly List<ValidationIssue> Issues = new List<ValidationIssue>();

        public string SourcePath = string.Empty;
        public string SourceGuid = string.Empty;
        public int TotalGameObjectCount;
        public int BaseGameObjectCount;
        public int VariantGameObjectCount;
        public int ComponentCount;
        public int NestedPrefabCount;
        public int MissingScriptCount;
        public int DuplicateSiblingNameGroupCount;
        public int DuplicateSiblingGameObjectCount;
        public int InvalidBaseToVariantReferenceCount;
        public int DependentPrefabOrSceneCount;

        // 移行元Prefabへ依存している外部Asset Path
        public readonly List<string> DependentAssetPaths =
            new List<string>();

        public bool HasErrors
        {
            get
            {
                for (int i = 0; i < Issues.Count; i++)
                {
                    if (Issues[i].Severity == IssueSeverity.ERROR)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public bool HasWarnings
        {
            get
            {
                for (int i = 0; i < Issues.Count; i++)
                {
                    if (Issues[i].Severity == IssueSeverity.WARNING)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }

    /// <summary>
    /// 変換実行結果です。
    /// </summary>
    internal sealed class ConversionResult
    {
        public bool IsSuccess;
        public string Message = string.Empty;
        public string BackupDirectory = string.Empty;
        public string LogFilePath = string.Empty;
        public string BeforeGuid = string.Empty;
        public string AfterGuid = string.Empty;
        public int StableLocalIdCount;
        public int ChangedLocalIdCount;
        public int MissingIdentityCount;
        public int AddedIdentityCount;
        public int CapturedExternalReferenceCount;
        public int RepairedExternalReferenceCount;
        public int UnresolvedExternalReferenceCount;
        public int RepairedExternalAssetCount;
        public int CapturedInternalReferenceCount;
        public int RestoredInternalReferenceCount;
        public PrefabAssetType ResultPrefabType = PrefabAssetType.NotAPrefab;
    }

    /// <summary>
    /// 重複GameObject名の自動修正結果です。
    /// </summary>
    internal sealed class DuplicateNameFixResult
    {
        public bool IsSuccess;
        public string Message = string.Empty;
        public string BackupDirectory = string.Empty;
        public string LogFilePath = string.Empty;
        public string BeforeGuid = string.Empty;
        public string AfterGuid = string.Empty;
        public int RenamedGameObjectCount;
        public int FixedGroupCount;
    }

    /// <summary>
    /// BaseからVariant専用Objectへの参照解除結果です。
    /// </summary>
    internal sealed class ReferenceFixResult
    {
        public bool IsSuccess;
        public string Message = string.Empty;
        public string BackupDirectory = string.Empty;
        public string LogFilePath = string.Empty;
        public string BeforeGuid = string.Empty;
        public string AfterGuid = string.Empty;
        public int ClearedReferenceCount;
    }

    /// <summary>
    /// Prefab内部Objectの識別情報です。
    /// </summary>
    private sealed class ObjectIdentity
    {
        public string Key = string.Empty;
        public string Guid = string.Empty;
        public long LocalId;
    }

    /// <summary>
    /// Prefab内部Objectの識別情報集合です。
    /// </summary>
    private sealed class ObjectIdentitySnapshot
    {
        public readonly Dictionary<string, ObjectIdentity> Identities =
            new Dictionary<string, ObjectIdentity>();
    }

    /// <summary>
    /// Prefab外部Assetに保存されているPrefab内部参照の記録です。
    /// </summary>
    private sealed class ExternalReferenceSnapshot
    {
        public readonly List<ExternalReferenceAssetRecord> Assets =
            new List<ExternalReferenceAssetRecord>();

        public readonly HashSet<long> ReferencedLocalIds =
            new HashSet<long>();

        public readonly List<string> UnsupportedAssetPaths =
            new List<string>();

        public int TotalReferenceCount;
    }

    /// <summary>
    /// 1つの外部Asset内に存在する参照情報です。
    /// </summary>
    private sealed class ExternalReferenceAssetRecord
    {
        public string AssetPath = string.Empty;
        public bool HasUtf8Bom;

        public readonly Dictionary<long, int> ReferenceCounts =
            new Dictionary<long, int>();
    }

    /// <summary>
    /// GameRoot内部のObject参照を変換前に保持するスナップショットです。
    /// </summary>
    private sealed class InternalReferenceSnapshot
    {
        public readonly List<InternalReferenceRecord> Records =
            new List<InternalReferenceRecord>();
    }

    /// <summary>
    /// GameRoot内部の1つのSerialized参照です。
    /// </summary>
    private sealed class InternalReferenceRecord
    {
        public string OwnerNamePath = string.Empty;
        public Type OwnerComponentType;
        public int OwnerComponentOccurrenceIndex;
        public string PropertyPath = string.Empty;
        public bool IsExposedReference;

        public string TargetNamePath = string.Empty;
        public bool TargetIsGameObject;
        public Type TargetComponentType;
        public int TargetComponentOccurrenceIndex;
    }

    /// <summary>
    /// 変換前の安全性を解析します。
    /// </summary>
    /// <param name="sourcePrefab">移行元Prefab。</param>
    /// <param name="basePrefabPath">作成するBase Prefabのパス。</param>
    /// <param name="includedIndexPaths">Baseへ含めるGameObjectのIndex Path集合。</param>
    /// <returns>解析結果。</returns>
    internal static AnalysisResult Analyze(
        GameObject sourcePrefab,
        string basePrefabPath,
        HashSet<string> includedIndexPaths)
    {
        AnalysisResult result = new AnalysisResult();

        PrefabVariantMigrationLogEditor.Info(
            "Analysis",
            $"解析開始: Source='{AssetDatabase.GetAssetPath(sourcePrefab)}', "
            + $"Base='{basePrefabPath}', "
            + $"IncludedPathCount={includedIndexPaths?.Count ?? 0}");

        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Play Mode中は実行できません",
                "Prefab Assetの安全な書き換えのため、Play Modeを終了してから使用してください。");
        }

        if (sourcePrefab == null)
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "移行元Prefabが未設定です",
                "対象設定タブで既存Prefabを指定してください。");

            return result;
        }

        string sourcePath = AssetDatabase.GetAssetPath(sourcePrefab);
        result.SourcePath = sourcePath;
        result.SourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);

        ValidateSourcePrefab(sourcePrefab, sourcePath, result);
        ValidateBasePath(sourcePath, basePrefabPath, result);
        ValidateDependentAssets(sourcePath, result);

        if (includedIndexPaths == null || !includedIndexPaths.Contains(string.Empty))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Prefab RootはBaseに必須です",
                "Root GameObjectは必ずBase Prefabへ含める必要があります。");

            return result;
        }

        Transform root = sourcePrefab.transform;
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        Component[] components = root.GetComponentsInChildren<Component>(true);

        result.TotalGameObjectCount = transforms.Length;
        result.ComponentCount = components.Length;

        Dictionary<Transform, string> indexPathMap =
            CreateIndexPathMap(root);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current = transforms[i];
            string indexPath = indexPathMap[current];

            if (includedIndexPaths.Contains(indexPath))
            {
                result.BaseGameObjectCount++;
            }
            else
            {
                result.VariantGameObjectCount++;
            }

            if (current != root
                && PrefabUtility.IsAnyPrefabInstanceRoot(current.gameObject))
            {
                result.NestedPrefabCount++;
            }

            int missingCount =
                GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(
                    current.gameObject);

            if (missingCount > 0)
            {
                result.MissingScriptCount += missingCount;

                AddIssue(
                    result,
                    IssueSeverity.ERROR,
                    "Missing Scriptがあります",
                    $"'{GetDisplayPath(current, root)}' にMissing Scriptが {missingCount} 件あります。"
                    + " 変換前に修復または削除してください。");
            }
        }

        ValidateSelectionHierarchy(
            root,
            includedIndexPaths,
            indexPathMap,
            result);

        ValidateNestedPrefabSelection(
            root,
            includedIndexPaths,
            indexPathMap,
            result);

        ValidateSiblingNames(root, result);
        ValidateDuplicateComponentTypes(root, result);
        ValidateBaseToVariantReferences(
            root,
            includedIndexPaths,
            indexPathMap,
            result);

        if (!result.HasErrors)
        {
            AddIssue(
                result,
                IssueSeverity.INFO,
                "基本検証を通過しました",
                "Base生成とVariant化を実行できる状態です。警告がある場合は内容を確認してください。");
        }

        PrefabVariantMigrationLogEditor.Info(
            "Analysis",
            $"解析完了: Total={result.TotalGameObjectCount}, "
            + $"Base={result.BaseGameObjectCount}, "
            + $"Variant={result.VariantGameObjectCount}, "
            + $"NestedPrefab={result.NestedPrefabCount}, "
            + $"MissingScript={result.MissingScriptCount}, "
            + $"DuplicateGroups={result.DuplicateSiblingNameGroupCount}, "
            + $"InvalidReferences={result.InvalidBaseToVariantReferenceCount}, "
            + $"DependentAssets={result.DependentPrefabOrSceneCount}");

        for (int issueIndex = 0;
            issueIndex < result.Issues.Count;
            issueIndex++)
        {
            ValidationIssue issue =
                result.Issues[issueIndex];

            string issueMessage =
                $"{issue.Title}: {issue.Message}";

            switch (issue.Severity)
            {
                case IssueSeverity.WARNING:
                    PrefabVariantMigrationLogEditor.Warning(
                        "Validation",
                        issueMessage);
                    break;

                case IssueSeverity.ERROR:
                    PrefabVariantMigrationLogEditor.Error(
                        "Validation",
                        issueMessage);
                    break;

                default:
                    PrefabVariantMigrationLogEditor.Info(
                        "Validation",
                        issueMessage);
                    break;
            }
        }

        return result;
    }

    /// <summary>
    /// 同一親配下の重複GameObject名を連番で一意化します。
    /// </summary>
    /// <param name="sourcePrefab">修正するPrefab。</param>
    /// <returns>修正結果。</returns>
    internal static DuplicateNameFixResult FixDuplicateSiblingNames(
        GameObject sourcePrefab)
    {
        DuplicateNameFixResult result =
            new DuplicateNameFixResult();

        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            result.Message =
                "Play Mode中は重複名を修正できません。";

            return result;
        }

        if (sourcePrefab == null)
        {
            result.Message =
                "修正対象のPrefabが設定されていません。";

            return result;
        }

        string sourcePath =
            AssetDatabase.GetAssetPath(sourcePrefab);

        if (string.IsNullOrEmpty(sourcePath)
            || !sourcePath.EndsWith(
                ".prefab",
                StringComparison.OrdinalIgnoreCase))
        {
            result.Message =
                "Assets配下のPrefab Assetを指定してください。";

            return result;
        }

        PrefabVariantMigrationLogEditor.Info(
            "DuplicateNameFix",
            $"重複名修正開始: Source='{sourcePath}'");

        result.BeforeGuid =
            AssetDatabase.AssetPathToGUID(sourcePath);

        ObjectIdentitySnapshot beforeIdentitySnapshot =
            CaptureIndexIdentitySnapshot(sourcePrefab);

        string backupDirectory =
            string.Empty;

        GameObject contentsRoot =
            null;

        try
        {
            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "重複名修正前のバックアップを作成しています...",
                0.2f);

            backupDirectory =
                CreateBackup(sourcePath);

            result.BackupDirectory =
                backupDirectory;

            PrefabVariantMigrationLogEditor.Info(
                "Backup",
                $"重複名修正バックアップ: '{backupDirectory}'");

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "重複GameObject名を連番化しています...",
                0.5f);

            contentsRoot =
                PrefabUtility.LoadPrefabContents(sourcePath);

            RenameDuplicateSiblingNames(
                contentsRoot.transform,
                ref result.FixedGroupCount,
                ref result.RenamedGameObjectCount);

            if (result.RenamedGameObjectCount <= 0)
            {
                result.AfterGuid =
                    result.BeforeGuid;

                result.IsSuccess =
                    true;

                result.Message =
                    "修正対象の重複GameObject名はありませんでした。";

                return result;
            }

            bool success;

            // LoadPrefabContentsで編集した内容を元Prefabへ保存する
            PrefabUtility.SaveAsPrefabAsset(
                contentsRoot,
                sourcePath,
                out success);

            if (!success)
            {
                throw new InvalidOperationException(
                    "重複名修正後のPrefab保存に失敗しました。");
            }

            PrefabUtility.UnloadPrefabContents(
                contentsRoot);

            contentsRoot =
                null;

            AssetDatabase.SaveAssets();

            AssetDatabase.ImportAsset(
                sourcePath,
                ImportAssetOptions.ForceUpdate);

            result.AfterGuid =
                AssetDatabase.AssetPathToGUID(sourcePath);

            if (!string.Equals(
                result.BeforeGuid,
                result.AfterGuid,
                StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "重複名修正前後でPrefabのGUIDが変化しました。");
            }

            GameObject renamedPrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(
                    sourcePath);

            if (renamedPrefab == null)
            {
                throw new InvalidOperationException(
                    "重複名修正後のPrefabを読み込めませんでした。");
            }

            ObjectIdentitySnapshot afterIdentitySnapshot =
                CaptureIndexIdentitySnapshot(renamedPrefab);

            ValidateIdentitySnapshotStable(
                beforeIdentitySnapshot,
                afterIdentitySnapshot,
                "重複名修正");

            result.IsSuccess =
                true;

            result.Message =
                $"{result.FixedGroupCount} グループ、"
                + $"{result.RenamedGameObjectCount} 個のGameObject名を修正しました。";

            PrefabVariantMigrationLogEditor.Info(
                "DuplicateNameFix",
                $"完了: Groups={result.FixedGroupCount}, "
                + $"Renamed={result.RenamedGameObjectCount}, "
                + $"GUID='{result.AfterGuid}'");

            return result;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            PrefabVariantMigrationLogEditor.WriteException(exception);

            if (!string.IsNullOrEmpty(
                backupDirectory))
            {
                if (contentsRoot != null)
                {
                    PrefabUtility.UnloadPrefabContents(
                        contentsRoot);

                    contentsRoot =
                        null;
                }

                RestoreBackup(
                    sourcePath,
                    backupDirectory);
            }

            AssetDatabase.Refresh();

            result.AfterGuid =
                AssetDatabase.AssetPathToGUID(sourcePath);

            result.IsSuccess =
                false;

            result.Message =
                "重複GameObject名の修正に失敗しました。"
                + " 元Prefabはバックアップから復元しています。"
                + $"\n\n{exception.Message}";

            return result;
        }
        finally
        {
            if (contentsRoot != null)
            {
                PrefabUtility.UnloadPrefabContents(
                    contentsRoot);
            }

            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>
    /// 旧仕様の参照解除処理です。
    /// GameRoot内部参照を破壊するため、現在は実行しません。
    /// </summary>
    internal static ReferenceFixResult ClearBaseToVariantReferences(
        GameObject sourcePrefab,
        HashSet<string> includedIndexPaths)
    {
        return new ReferenceFixResult
        {
            IsSuccess = false,
            Message =
                "参照解除機能は廃止されました。GameRoot内部参照はVariantのProperty Overrideとして保持します。"
        };
    }

    /// <summary>
    /// Prefab階層内の重複兄弟名を再帰的に連番化します。
    /// </summary>
    /// <param name="root">Prefab Root。</param>
    /// <param name="fixedGroupCount">修正した重複グループ数。</param>
    /// <param name="renamedGameObjectCount">リネームしたGameObject数。</param>
    private static void RenameDuplicateSiblingNames(
        Transform root,
        ref int fixedGroupCount,
        ref int renamedGameObjectCount)
    {
        Transform[] parents =
            root.GetComponentsInChildren<Transform>(true);

        for (int parentIndex = 0;
            parentIndex < parents.Length;
            parentIndex++)
        {
            Transform parent =
                parents[parentIndex];

            Dictionary<string, List<Transform>> groups =
                new Dictionary<string, List<Transform>>(
                    StringComparer.Ordinal);

            HashSet<string> reservedNames =
                new HashSet<string>(
                    StringComparer.Ordinal);

            for (int childIndex = 0;
                childIndex < parent.childCount;
                childIndex++)
            {
                Transform child =
                    parent.GetChild(childIndex);

                string childName =
                    child.name;

                reservedNames.Add(
                    childName);

                if (!groups.TryGetValue(
                    childName,
                    out List<Transform> group))
                {
                    group =
                        new List<Transform>();

                    groups.Add(
                        childName,
                        group);
                }

                group.Add(
                    child);
            }

            foreach (
                KeyValuePair<string, List<Transform>> pair
                in groups)
            {
                List<Transform> duplicateGroup =
                    pair.Value;

                if (duplicateGroup.Count <= 1)
                {
                    continue;
                }

                fixedGroupCount++;

                /*
                 * 重複グループの元名称はすべて変更するため、
                 * 元名称自体は予約対象から外します。
                 * それ以外の既存兄弟名は保持し、衝突する番号を飛ばします。
                 */
                reservedNames.Remove(
                    pair.Key);

                int sequenceNumber =
                    1;

                duplicateGroup.Sort(
                    (left, right) =>
                        left.GetSiblingIndex()
                            .CompareTo(
                                right.GetSiblingIndex()));

                for (int duplicateIndex = 0;
                    duplicateIndex < duplicateGroup.Count;
                    duplicateIndex++)
                {
                    string newName;

                    do
                    {
                        newName =
                            $"{pair.Key}{sequenceNumber}";

                        sequenceNumber++;
                    }
                    while (reservedNames.Contains(
                        newName));

                    Transform target =
                        duplicateGroup[duplicateIndex];

                    PrefabVariantMigrationLogEditor.Info(
                        "DuplicateNameFix",
                        $"Rename: Parent='{GetDisplayPath(parent, root)}', "
                        + $"'{target.name}' -> '{newName}'");

                    target.name =
                        newName;

                    reservedNames.Add(
                        newName);

                    renamedGameObjectCount++;
                }
            }
        }
    }

    /// <summary>
    /// GUIDを維持して既存PrefabをBase PrefabのVariantへ変換します。
    /// </summary>
    /// <param name="sourcePrefab">移行元Prefab。</param>
    /// <param name="basePrefabPath">作成するBase Prefabのパス。</param>
    /// <param name="baseRootName">Base PrefabのRoot名。</param>
    /// <param name="includedIndexPaths">Baseへ含めるGameObjectのIndex Path集合。</param>
    /// <returns>変換結果。</returns>
    internal static ConversionResult Convert(
        GameObject sourcePrefab,
        string basePrefabPath,
        string baseRootName,
        HashSet<string> includedIndexPaths)
    {
        ConversionResult result = new ConversionResult();

        PrefabVariantMigrationLogEditor.Info(
            "Conversion",
            $"変換開始: Source='{AssetDatabase.GetAssetPath(sourcePrefab)}', "
            + $"Base='{basePrefabPath}', "
            + $"BaseRoot='{baseRootName}', "
            + $"IncludedPathCount={includedIndexPaths?.Count ?? 0}");

        AnalysisResult analysis =
            Analyze(sourcePrefab, basePrefabPath, includedIndexPaths);

        if (analysis.HasErrors)
        {
            result.Message =
                "事前検証にエラーがあるため変換を中止しました。";

            return result;
        }

        string sourcePath = AssetDatabase.GetAssetPath(sourcePrefab);
        result.BeforeGuid = AssetDatabase.AssetPathToGUID(sourcePath);

        ObjectIdentitySnapshot beforeSnapshot =
            CaptureIdentitySnapshot(sourcePrefab);

        ObjectIdentitySnapshot beforeSemanticSnapshot =
            CaptureSemanticIdentitySnapshot(sourcePrefab);

        InternalReferenceSnapshot internalReferenceSnapshot =
            CaptureInternalReferenceSnapshot(sourcePrefab);

        result.CapturedInternalReferenceCount =
            internalReferenceSnapshot.Records.Count;

        PrefabVariantMigrationLogEditor.Info(
            "InternalReference",
            $"GameRoot内部参照Snapshot: {result.CapturedInternalReferenceCount} 件");

        ExternalReferenceSnapshot externalReferenceSnapshot =
            CaptureExternalReferenceSnapshot(
                result.BeforeGuid,
                beforeSemanticSnapshot,
                analysis.DependentAssetPaths);

        result.CapturedExternalReferenceCount =
            externalReferenceSnapshot.TotalReferenceCount;

        string backupDirectory = string.Empty;
        string temporaryVariantPath = string.Empty;
        bool baseCreated = false;
        bool sourceReplaced = false;
        bool externalAssetsBackedUp = false;

        try
        {
            if (externalReferenceSnapshot.UnsupportedAssetPaths.Count > 0)
            {
                throw new InvalidOperationException(
                    "外部参照を持つ可能性があるAssetの一部がUnityテキスト形式ではないため、"
                    + "安全に自動修復できません。Project Settings > Editor > Asset Serializationを"
                    + "Force Textにして再保存してから実行してください。\n\n"
                    + string.Join("\n", externalReferenceSnapshot.UnsupportedAssetPaths));
            }

            ValidateLoadedSceneSafety(
                externalReferenceSnapshot);
            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "バックアップを作成しています...",
                0.1f);

            backupDirectory = CreateBackup(sourcePath);
            result.BackupDirectory = backupDirectory;

            PrefabVariantMigrationLogEditor.Info(
                "Backup",
                $"バックアップ作成: '{backupDirectory}'");

            BackupExternalReferenceAssets(
                backupDirectory,
                externalReferenceSnapshot);

            externalAssetsBackedUp =
                true;

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "Base Prefabを作成しています...",
                0.3f);

            CreateBasePrefab(
                sourcePath,
                basePrefabPath,
                baseRootName,
                includedIndexPaths);

            baseCreated = true;

            PrefabVariantMigrationLogEditor.Info(
                "Conversion",
                $"Base Prefab作成完了: '{basePrefabPath}'");

            GameObject basePrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(basePrefabPath);

            if (basePrefab == null)
            {
                throw new InvalidOperationException(
                    "作成したBase Prefabを読み込めませんでした。");
            }

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "一時Variant Prefabを作成しています...",
                0.5f);

            temporaryVariantPath =
                CreateTemporaryVariantPath(
                    sourcePath);

            CreateTemporaryVariantAsset(
                sourcePrefab,
                temporaryVariantPath,
                basePrefab,
                includedIndexPaths,
                internalReferenceSnapshot,
                result);

            ValidateTemporaryVariant(
                temporaryVariantPath,
                basePrefabPath);

            PrefabVariantMigrationLogEditor.Info(
                "Conversion",
                $"一時Variant検証完了: '{temporaryVariantPath}'");

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "元PrefabのGUIDを維持してVariant内容へ置換しています...",
                0.68f);

            // ファイル置換後のImport失敗も復元対象にするため、
            // 置換処理へ入る直前からロールバック対象として扱う
            sourceReplaced = true;

            ReplaceSourcePrefabContents(
                temporaryVariantPath,
                sourcePath);

            PrefabVariantMigrationLogEditor.Info(
                "Conversion",
                "元Prefabの.prefab本体を一時Variant内容へ置換しました。.metaは維持しています。");

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "GUIDと内部参照を検証しています...",
                0.82f);

            result.AfterGuid = AssetDatabase.AssetPathToGUID(sourcePath);

            GameObject convertedPrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);

            if (convertedPrefab == null)
            {
                throw new InvalidOperationException(
                    "変換後Prefabを読み込めませんでした。");
            }

            result.ResultPrefabType =
                PrefabUtility.GetPrefabAssetType(convertedPrefab);

            PrefabVariantMigrationLogEditor.Info(
                "Validation",
                $"GUID Before='{result.BeforeGuid}', After='{result.AfterGuid}', "
                + $"PrefabType='{result.ResultPrefabType}'");

            if (!string.Equals(
                result.BeforeGuid,
                result.AfterGuid,
                StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "変換前後でPrefabのGUIDが変化しました。自動ロールバックします。");
            }

            if (result.ResultPrefabType != PrefabAssetType.Variant)
            {
                throw new InvalidOperationException(
                    "変換後PrefabがVariantとして認識されませんでした。自動ロールバックします。");
            }

            ObjectIdentitySnapshot afterSnapshot =
                CaptureIdentitySnapshot(convertedPrefab);

            ObjectIdentitySnapshot afterSemanticSnapshot =
                CaptureSemanticIdentitySnapshot(convertedPrefab);

            Dictionary<long, ObjectIdentity> externalObjectRemap =
                BuildExternalObjectRemap(
                    result.BeforeGuid,
                    beforeSemanticSnapshot,
                    afterSemanticSnapshot,
                    externalReferenceSnapshot.ReferencedLocalIds,
                    out List<long> unresolvedExternalLocalIds);

            result.UnresolvedExternalReferenceCount =
                unresolvedExternalLocalIds.Count;

            if (unresolvedExternalLocalIds.Count > 0)
            {
                throw new InvalidOperationException(
                    "Prefab外から参照されている内部Objectの一部を変換後Prefabへ対応付けできませんでした。"
                    + " 外部参照を保護するため自動ロールバックします。\n\n"
                    + "未解決Local File ID: "
                    + string.Join(", ", unresolvedExternalLocalIds));
            }

            EditorUtility.DisplayProgressBar(
                "Prefab Variant Migration",
                "Scene / Prefab / Assetの外部参照を修復しています...",
                0.9f);

            RepairExternalReferences(
                externalReferenceSnapshot,
                result.BeforeGuid,
                externalObjectRemap,
                result);

            ReloadAffectedScenesIfNeeded(
                externalReferenceSnapshot);

            CompareIdentitySnapshots(
                beforeSnapshot,
                afterSnapshot,
                result);

            PrefabVariantMigrationLogEditor.Info(
                "Identity",
                $"Local File ID: Stable={result.StableLocalIdCount}, "
                + $"Changed={result.ChangedLocalIdCount}, "
                + $"Missing={result.MissingIdentityCount}, "
                + $"Added={result.AddedIdentityCount}");

            result.IsSuccess = true;
            result.Message =
                "Prefab Variantへの移行が完了しました。"
                + " GUIDは維持されています。"
                + $"\nGameRoot内部参照 {result.RestoredInternalReferenceCount} 件を保持しました。";

            if (result.CapturedExternalReferenceCount > 0)
            {
                result.Message +=
                    $"\n外部参照 {result.RepairedExternalReferenceCount} 件を"
                    + $" {result.RepairedExternalAssetCount} Assetで自動修復しました。";
            }

            if (result.ChangedLocalIdCount > 0
                || result.MissingIdentityCount > 0)
            {
                result.Message +=
                    "\n内部Local File IDは変化していますが、変換前に検出できた"
                    + "Scene / Prefab / ScriptableObject系の外部参照は修復済みです。";
            }

            PrefabVariantMigrationLogEditor.Info(
                "Conversion",
                result.Message);

            return result;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            PrefabVariantMigrationLogEditor.WriteException(exception);

            if (externalAssetsBackedUp
                && !string.IsNullOrEmpty(backupDirectory))
            {
                RestoreExternalReferenceAssets(
                    backupDirectory,
                    externalReferenceSnapshot);
            }

            if (sourceReplaced && !string.IsNullOrEmpty(backupDirectory))
            {
                RestoreBackup(sourcePath, backupDirectory);
            }

            if (baseCreated
                && AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
                    basePrefabPath) != null)
            {
                AssetDatabase.DeleteAsset(basePrefabPath);
            }

            // Prefabまたは外部Assetを実際に変更した場合だけSceneを再読み込みします。
            if (sourceReplaced || externalAssetsBackedUp)
            {
                ReloadAffectedScenesIfNeeded(
                    externalReferenceSnapshot);
            }

            result.AfterGuid = AssetDatabase.AssetPathToGUID(sourcePath);
            result.IsSuccess = false;
            result.Message =
                "変換に失敗したため処理を中止しました。"
                + " 変換途中で元Prefabを書き換えていた場合はバックアップから復元しています。"
                + $"\n\n{exception.Message}";

            return result;
        }
        finally
        {
            DeleteTemporaryVariant(
                temporaryVariantPath);

            EditorUtility.ClearProgressBar();
        }
    }

    /// <summary>
    /// PrefabのTransformからIndex Pathを取得します。
    /// Rootは空文字列です。
    /// </summary>
    internal static string GetIndexPath(
        Transform target,
        Transform root)
    {
        if (target == null || root == null)
        {
            return string.Empty;
        }

        if (target == root)
        {
            return string.Empty;
        }

        List<int> indices = new List<int>();
        Transform current = target;

        while (current != null && current != root)
        {
            indices.Add(current.GetSiblingIndex());
            current = current.parent;
        }

        if (current != root)
        {
            return string.Empty;
        }

        indices.Reverse();

        return string.Join("/", indices);
    }

    /// <summary>
    /// Transformの表示用階層パスを取得します。
    /// </summary>
    internal static string GetDisplayPath(
        Transform target,
        Transform root)
    {
        if (target == null || root == null)
        {
            return string.Empty;
        }

        if (target == root)
        {
            return root.name;
        }

        List<string> names = new List<string>();
        Transform current = target;

        while (current != null && current != root)
        {
            names.Add(current.name);
            current = current.parent;
        }

        names.Add(root.name);
        names.Reverse();

        return string.Join("/", names);
    }

    /// <summary>
    /// Index PathからTransformを取得します。
    /// </summary>
    private static Transform FindByIndexPath(
        Transform root,
        string indexPath)
    {
        if (root == null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(indexPath))
        {
            return root;
        }

        string[] segments = indexPath.Split('/');
        Transform current = root;

        for (int i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], out int childIndex))
            {
                return null;
            }

            if (childIndex < 0 || childIndex >= current.childCount)
            {
                return null;
            }

            current = current.GetChild(childIndex);
        }

        return current;
    }

    /// <summary>
    /// TransformとIndex Pathの対応表を作成します。
    /// </summary>
    private static Dictionary<Transform, string> CreateIndexPathMap(
        Transform root)
    {
        Dictionary<Transform, string> map =
            new Dictionary<Transform, string>();

        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            map[transforms[i]] = GetIndexPath(transforms[i], root);
        }

        return map;
    }

    /// <summary>
    /// 移行元Prefabの種類を検証します。
    /// </summary>
    private static void ValidateSourcePrefab(
        GameObject sourcePrefab,
        string sourcePath,
        AnalysisResult result)
    {
        if (string.IsNullOrEmpty(sourcePath)
            || !sourcePath.StartsWith("Assets/", StringComparison.Ordinal))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Assets配下のPrefabではありません",
                "移行元にはAssets配下のPrefab Assetを指定してください。");

            return;
        }

        if (!sourcePath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Prefab Assetではありません",
                "拡張子.prefabのAssetを指定してください。");
        }

        PrefabAssetType prefabType =
            PrefabUtility.GetPrefabAssetType(sourcePrefab);

        if (prefabType != PrefabAssetType.Regular)
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Regular Prefabのみ対応しています",
                $"現在のPrefab Typeは {prefabType} です。初版ではRegular Prefabのみ変換対象です。");
        }
    }

    /// <summary>
    /// 移行元Prefabを参照している外部Assetを検出します。
    /// </summary>
    /// <param name="sourcePath">移行元PrefabのAsset Path。</param>
    /// <param name="result">解析結果。</param>
    private static void ValidateDependentAssets(
        string sourcePath,
        AnalysisResult result)
    {
        if (string.IsNullOrEmpty(sourcePath))
        {
            return;
        }

        const int DISPLAY_PATH_LIMIT = 6;

        List<string> dependentPaths =
            CollectDependentAssetPaths(sourcePath);

        result.DependentAssetPaths.Clear();
        result.DependentAssetPaths.AddRange(dependentPaths);

        result.DependentPrefabOrSceneCount =
            dependentPaths.Count;

        if (dependentPaths.Count <= 0)
        {
            return;
        }

        int displayCount =
            Mathf.Min(
                DISPLAY_PATH_LIMIT,
                dependentPaths.Count);

        string message =
            $"{dependentPaths.Count} 個の外部Assetが移行元Prefabへ依存しています。\n"
            + "変換時にPrefab内部Local File IDが変化した場合は、"
            + "Scene / Prefab / ScriptableObject系Asset内の参照を自動修復します。\n\n";

        for (int i = 0; i < displayCount; i++)
        {
            message +=
                $"・{dependentPaths[i]}\n";
        }

        if (dependentPaths.Count > displayCount)
        {
            message +=
                $"・ほか {dependentPaths.Count - displayCount} 件";
        }

        AddIssue(
            result,
            IssueSeverity.WARNING,
            "移行元Prefabを参照している外部Assetがあります",
            message);
    }

    /// <summary>
    /// 移行元Prefabへ依存している外部Asset Pathを取得します。
    /// </summary>
    private static List<string> CollectDependentAssetPaths(
        string sourcePath)
    {
        string[] assetPaths =
            AssetDatabase.GetAllAssetPaths();

        List<string> dependentPaths =
            new List<string>();

        for (int i = 0; i < assetPaths.Length; i++)
        {
            string assetPath =
                assetPaths[i];

            if (!IsExternalReferenceCandidatePath(assetPath)
                || string.Equals(
                    assetPath,
                    sourcePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string[] dependencies =
                AssetDatabase.GetDependencies(
                    assetPath,
                    false);

            for (int dependencyIndex = 0;
                dependencyIndex < dependencies.Length;
                dependencyIndex++)
            {
                if (!string.Equals(
                    dependencies[dependencyIndex],
                    sourcePath,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                dependentPaths.Add(assetPath);
                break;
            }
        }

        return dependentPaths;
    }

    /// <summary>
    /// 外部参照修復の候補Assetか判定します。
    /// </summary>
    private static bool IsExternalReferenceCandidatePath(
        string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)
            || !assetPath.StartsWith(
                "Assets/",
                StringComparison.Ordinal))
        {
            return false;
        }

        // Recovery用Sceneは本番Assetではないため、外部参照修復の対象外とします。
        if (assetPath.StartsWith(
            RECOVERY_ASSET_DIRECTORY_PREFIX,
            StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string extension =
            Path.GetExtension(assetPath);

        switch (extension.ToLowerInvariant())
        {
            case ".unity":
            case ".prefab":
            case ".asset":
            case ".playable":
            case ".controller":
            case ".overridecontroller":
            case ".anim":
            case ".mat":
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Base Prefab保存先を検証します。
    /// </summary>
    private static void ValidateBasePath(
        string sourcePath,
        string basePrefabPath,
        AnalysisResult result)
    {
        if (string.IsNullOrWhiteSpace(basePrefabPath))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Base Prefab保存先が未設定です",
                "Assets配下の新規.prefabパスを指定してください。");

            return;
        }

        if (!basePrefabPath.StartsWith("Assets/", StringComparison.Ordinal))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Base PrefabはAssets配下へ保存してください",
                basePrefabPath);
        }

        if (!basePrefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Base Prefabの拡張子が不正です",
                ".prefabを指定してください。");
        }

        string baseDirectory =
            Path.GetDirectoryName(basePrefabPath)?.Replace('\\', '/');

        if (string.IsNullOrEmpty(baseDirectory)
            || !AssetDatabase.IsValidFolder(baseDirectory))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Base保存先フォルダが存在しません",
                $"'{baseDirectory}' をProject内に作成してから指定してください。");
        }

        if (string.Equals(
            sourcePath,
            basePrefabPath,
            StringComparison.OrdinalIgnoreCase))
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "移行元とBaseのパスが同じです",
                "Base Prefabは別Assetとして作成する必要があります。");
        }

        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(basePrefabPath) != null)
        {
            AddIssue(
                result,
                IssueSeverity.ERROR,
                "Base保存先に既存Assetがあります",
                "誤上書きを防ぐため、初版では既存Assetへの保存を禁止しています。");
        }
    }

    /// <summary>
    /// Base選択が親子関係を満たしているか検証します。
    /// </summary>
    private static void ValidateSelectionHierarchy(
        Transform root,
        HashSet<string> includedIndexPaths,
        Dictionary<Transform, string> indexPathMap,
        AnalysisResult result)
    {
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current = transforms[i];
            string currentPath = indexPathMap[current];

            if (!includedIndexPaths.Contains(currentPath)
                || current == root)
            {
                continue;
            }

            Transform parent = current.parent;
            string parentPath = indexPathMap[parent];

            if (!includedIndexPaths.Contains(parentPath))
            {
                AddIssue(
                    result,
                    IssueSeverity.ERROR,
                    "Base選択の親子関係が不正です",
                    $"'{GetDisplayPath(current, root)}' をBaseへ含める場合、親GameObjectもBaseへ含める必要があります。");
            }
        }
    }

    /// <summary>
    /// Nested Prefabを途中で分割していないか検証します。
    /// </summary>
    private static void ValidateNestedPrefabSelection(
        Transform root,
        HashSet<string> includedIndexPaths,
        Dictionary<Transform, string> indexPathMap,
        AnalysisResult result)
    {
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform nestedRoot = transforms[i];

            if (nestedRoot == root
                || !PrefabUtility.IsAnyPrefabInstanceRoot(nestedRoot.gameObject))
            {
                continue;
            }

            string nestedPath = indexPathMap[nestedRoot];
            bool nestedIncluded = includedIndexPaths.Contains(nestedPath);
            Transform[] nestedTransforms =
                nestedRoot.GetComponentsInChildren<Transform>(true);

            for (int j = 0; j < nestedTransforms.Length; j++)
            {
                Transform child = nestedTransforms[j];

                if (!indexPathMap.TryGetValue(child, out string childPath))
                {
                    continue;
                }

                bool childIncluded = includedIndexPaths.Contains(childPath);

                if (childIncluded == nestedIncluded)
                {
                    continue;
                }

                AddIssue(
                    result,
                    IssueSeverity.ERROR,
                    "Nested Prefabを途中で分割できません",
                    $"'{GetDisplayPath(nestedRoot, root)}' はNested Prefabです。"
                    + " Nested Prefab Root以下は同じBase設定にしてください。");

                break;
            }
        }
    }

    /// <summary>
    /// 同一親配下の同名GameObjectを検出します。
    /// </summary>
    private static void ValidateSiblingNames(
        Transform root,
        AnalysisResult result)
    {
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform parent = transforms[i];
            Dictionary<string, int> nameCounts =
                new Dictionary<string, int>(StringComparer.Ordinal);

            for (int childIndex = 0; childIndex < parent.childCount; childIndex++)
            {
                string childName = parent.GetChild(childIndex).name;

                if (!nameCounts.TryGetValue(childName, out int count))
                {
                    nameCounts[childName] = 1;
                    continue;
                }

                nameCounts[childName] = count + 1;
            }

            foreach (KeyValuePair<string, int> pair in nameCounts)
            {
                if (pair.Value <= 1)
                {
                    continue;
                }

                result.DuplicateSiblingNameGroupCount++;
                result.DuplicateSiblingGameObjectCount += pair.Value;

                AddIssue(
                    result,
                    IssueSeverity.ERROR,
                    "同一階層に同名GameObjectがあります",
                    $"'{GetDisplayPath(parent, root)}' 配下の '{pair.Key}' が {pair.Value} 個あります。"
                    + " ByHierarchyによる安全な対応付けのため、兄弟GameObject名を一意にしてください。"
                    + " 事前検証タブの「重複名を自動修正」で連番化できます。");
            }
        }
    }

    /// <summary>
    /// 同一GameObject上の同型Component複数付与を検出します。
    /// </summary>
    private static void ValidateDuplicateComponentTypes(
        Transform root,
        AnalysisResult result)
    {
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Component[] components = transforms[i].GetComponents<Component>();
            Dictionary<Type, int> typeCounts = new Dictionary<Type, int>();

            for (int componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                Component component = components[componentIndex];

                if (component == null)
                {
                    continue;
                }

                Type type = component.GetType();

                if (!typeCounts.TryGetValue(type, out int count))
                {
                    typeCounts[type] = 1;
                    continue;
                }

                typeCounts[type] = count + 1;
            }

            foreach (KeyValuePair<Type, int> pair in typeCounts)
            {
                if (pair.Value <= 1)
                {
                    continue;
                }

                AddIssue(
                    result,
                    IssueSeverity.WARNING,
                    "同型Componentが複数あります",
                    $"'{GetDisplayPath(transforms[i], root)}' に {pair.Key.Name} が {pair.Value} 個あります。"
                    + " 上書き保存時の内部参照維持が曖昧になる可能性があります。");
            }
        }
    }

    /// <summary>
    /// Base側ComponentからVariant専用GameObjectへの参照を検出します。
    /// </summary>
    private static void ValidateBaseToVariantReferences(
        Transform root,
        HashSet<string> includedIndexPaths,
        Dictionary<Transform, string> indexPathMap,
        AnalysisResult result)
    {
        Component[] components = root.GetComponentsInChildren<Component>(true);

        for (int i = 0; i < components.Length; i++)
        {
            Component component = components[i];

            if (component == null
                || component is Transform)
            {
                continue;
            }

            Transform owner = component.transform;
            string ownerIndexPath = indexPathMap[owner];

            if (!includedIndexPaths.Contains(ownerIndexPath))
            {
                continue;
            }

            SerializedObject serializedObject = new SerializedObject(component);
            SerializedProperty property = serializedObject.GetIterator();
            bool enterChildren = true;

            while (property.Next(enterChildren))
            {

                if (property.propertyType != SerializedPropertyType.ObjectReference)
                {
                    continue;
                }

                UnityEngine.Object reference = property.objectReferenceValue;
                Transform referencedTransform = GetReferencedTransform(reference);

                if (referencedTransform == null
                    || referencedTransform == root.parent
                    || !referencedTransform.IsChildOf(root))
                {
                    continue;
                }

                if (!indexPathMap.TryGetValue(
                    referencedTransform,
                    out string referencedIndexPath))
                {
                    continue;
                }

                if (includedIndexPaths.Contains(referencedIndexPath))
                {
                    continue;
                }

                result.InvalidBaseToVariantReferenceCount++;

                AddIssue(
                    result,
                    IssueSeverity.WARNING,
                    "BaseからVariant専用Objectへの参照をVariant Overrideとして保持します",
                    $"'{GetDisplayPath(owner, root)}' の {component.GetType().Name}.{property.propertyPath} が "
                    + $"Variant側の '{GetDisplayPath(referencedTransform, root)}' を参照しています。"
                    + " Base Prefab単体ではこの参照を保持できないため、変換時に参照をSnapshotし、"
                    + "完成したVariant側のProperty Overrideとして元の参照を復元します。None(null)には変更しません。");
            }
        }
    }

    /// <summary>
    /// ObjectReferenceから所属Transformを取得します。
    /// </summary>
    private static Transform GetReferencedTransform(
        UnityEngine.Object reference)
    {
        if (reference is GameObject gameObject)
        {
            return gameObject.transform;
        }

        if (reference is Component component)
        {
            return component.transform;
        }

        return null;
    }

    /// <summary>
    /// GameRoot内に存在するSerialized Object参照を記録します。
    /// Base/Variant分割後も元の参照関係を復元するために使用します。
    /// </summary>
    private static InternalReferenceSnapshot CaptureInternalReferenceSnapshot(
        GameObject sourcePrefab)
    {
        InternalReferenceSnapshot snapshot =
            new InternalReferenceSnapshot();

        if (sourcePrefab == null)
        {
            return snapshot;
        }

        Transform root =
            sourcePrefab.transform;

        Component[] components =
            root.GetComponentsInChildren<Component>(true);

        for (int componentIndex = 0;
            componentIndex < components.Length;
            componentIndex++)
        {
            Component component =
                components[componentIndex];

            if (component == null
                || component is Transform)
            {
                continue;
            }

            Type ownerType =
                component.GetType();

            int ownerOccurrenceIndex =
                GetComponentTypeOccurrenceIndex(
                    component,
                    ownerType);

            SerializedObject serializedObject =
                new SerializedObject(component);

            SerializedProperty property =
                serializedObject.GetIterator();

            bool enterChildren =
                true;

            while (property.Next(enterChildren))
            {

                UnityEngine.Object reference =
                    null;

                bool isExposedReference =
                    false;

                if (property.propertyType ==
                    SerializedPropertyType.ObjectReference)
                {
                    reference =
                        property.objectReferenceValue;
                }
                else if (property.propertyType ==
                    SerializedPropertyType.ExposedReference)
                {
                    reference =
                        property.exposedReferenceValue;

                    isExposedReference =
                        true;
                }
                else
                {
                    continue;
                }

                Transform targetTransform =
                    GetReferencedTransform(reference);

                if (targetTransform == null
                    || (targetTransform != root
                        && !targetTransform.IsChildOf(root)))
                {
                    continue;
                }

                InternalReferenceRecord record =
                    new InternalReferenceRecord
                    {
                        OwnerNamePath = GetNamePath(
                            component.transform,
                            root),
                        OwnerComponentType = ownerType,
                        OwnerComponentOccurrenceIndex = ownerOccurrenceIndex,
                        PropertyPath = property.propertyPath,
                        IsExposedReference = isExposedReference,
                        TargetNamePath = GetNamePath(
                            targetTransform,
                            root)
                    };

                if (reference is GameObject)
                {
                    record.TargetIsGameObject =
                        true;
                }
                else if (reference is Component targetComponent)
                {
                    record.TargetComponentType =
                        targetComponent.GetType();

                    record.TargetComponentOccurrenceIndex =
                        GetComponentTypeOccurrenceIndex(
                            targetComponent,
                            record.TargetComponentType);
                }
                else
                {
                    continue;
                }

                snapshot.Records.Add(
                    record);
            }
        }

        return snapshot;
    }

    /// <summary>
    /// 変換前に記録したGameRoot内部参照を完成したVariant作業Instanceへ復元します。
    /// Base側ComponentからVariant専用Objectへの参照はProperty Overrideとして記録されます。
    /// </summary>
    private static int RestoreInternalReferences(
        GameObject workingRoot,
        InternalReferenceSnapshot snapshot)
    {
        if (workingRoot == null
            || snapshot == null)
        {
            return 0;
        }

        int restoredCount =
            0;

        Transform root =
            workingRoot.transform;

        for (int recordIndex = 0;
            recordIndex < snapshot.Records.Count;
            recordIndex++)
        {
            InternalReferenceRecord record =
                snapshot.Records[recordIndex];

            Transform ownerTransform =
                FindByNamePath(
                    root,
                    record.OwnerNamePath);

            if (ownerTransform == null)
            {
                throw new InvalidOperationException(
                    $"内部参照のOwnerを変換後Variantから取得できませんでした: "
                    + $"'{record.OwnerNamePath}'");
            }

            Component ownerComponent =
                FindComponentByTypeOccurrence(
                    ownerTransform.GetComponents<Component>(),
                    record.OwnerComponentType,
                    record.OwnerComponentOccurrenceIndex);

            if (ownerComponent == null)
            {
                throw new InvalidOperationException(
                    $"内部参照のOwner Componentを変換後Variantから取得できませんでした: "
                    + $"Path='{record.OwnerNamePath}', "
                    + $"Component='{record.OwnerComponentType?.Name}', "
                    + $"Index={record.OwnerComponentOccurrenceIndex}");
            }

            Transform targetTransform =
                FindByNamePath(
                    root,
                    record.TargetNamePath);

            if (targetTransform == null)
            {
                throw new InvalidOperationException(
                    $"内部参照のTargetを変換後Variantから取得できませんでした: "
                    + $"'{record.TargetNamePath}'");
            }

            UnityEngine.Object targetObject;

            if (record.TargetIsGameObject)
            {
                targetObject =
                    targetTransform.gameObject;
            }
            else
            {
                targetObject =
                    FindComponentByTypeOccurrence(
                        targetTransform.GetComponents<Component>(),
                        record.TargetComponentType,
                        record.TargetComponentOccurrenceIndex);
            }

            if (targetObject == null)
            {
                throw new InvalidOperationException(
                    $"内部参照のTarget Componentを変換後Variantから取得できませんでした: "
                    + $"Path='{record.TargetNamePath}', "
                    + $"Component='{record.TargetComponentType?.Name}', "
                    + $"Index={record.TargetComponentOccurrenceIndex}");
            }

            SerializedObject serializedObject =
                new SerializedObject(
                    ownerComponent);

            SerializedProperty property =
                serializedObject.FindProperty(
                    record.PropertyPath);

            if (property == null)
            {
                throw new InvalidOperationException(
                    $"内部参照のSerializedPropertyを変換後Variantから取得できませんでした: "
                    + $"Owner='{record.OwnerNamePath}', "
                    + $"Property='{record.PropertyPath}'");
            }

            UnityEngine.Object currentReference =
                record.IsExposedReference
                    ? property.exposedReferenceValue
                    : property.objectReferenceValue;

            if (currentReference == targetObject)
            {
                restoredCount++;
                continue;
            }

            PrefabVariantMigrationLogEditor.Info(
                "InternalReference",
                $"Restore: Owner='{record.OwnerNamePath}', "
                + $"Component='{record.OwnerComponentType.Name}', "
                + $"Property='{record.PropertyPath}', "
                + $"Target='{record.TargetNamePath}'");

            if (record.IsExposedReference)
            {
                property.exposedReferenceValue =
                    targetObject;
            }
            else
            {
                property.objectReferenceValue =
                    targetObject;
            }

            serializedObject.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(
                ownerComponent);

            if (PrefabUtility.IsPartOfPrefabInstance(
                ownerComponent))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(
                    ownerComponent);
            }

            restoredCount++;
        }

        if (restoredCount != snapshot.Records.Count)
        {
            throw new InvalidOperationException(
                $"GameRoot内部参照の復元件数が一致しません。"
                + $" Captured={snapshot.Records.Count}, Restored={restoredCount}");
        }

        return restoredCount;
    }

    /// <summary>
    /// 同じ型のComponentのうち対象Componentが何番目かを取得します。
    /// </summary>
    private static int GetComponentTypeOccurrenceIndex(
        Component component,
        Type componentType)
    {
        Component[] components =
            component.transform.GetComponents<Component>();

        int occurrenceIndex =
            0;

        for (int i = 0;
            i < components.Length;
            i++)
        {
            Component current =
                components[i];

            if (current == null
                || current.GetType() != componentType)
            {
                continue;
            }

            if (current == component)
            {
                return occurrenceIndex;
            }

            occurrenceIndex++;
        }

        return -1;
    }

    /// <summary>
    /// Base Prefabを新規作成します。
    /// </summary>
    private static void CreateBasePrefab(
        string sourcePath,
        string basePrefabPath,
        string baseRootName,
        HashSet<string> includedIndexPaths)
    {
        GameObject contentsRoot =
            PrefabUtility.LoadPrefabContents(sourcePath);

        try
        {
            Transform root = contentsRoot.transform;
            List<GameObject> removeRoots =
                CollectVariantOnlySubtreeRoots(root, includedIndexPaths);

            for (int i = 0; i < removeRoots.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(removeRoots[i]);
            }

            if (!string.IsNullOrWhiteSpace(baseRootName))
            {
                contentsRoot.name = baseRootName.Trim();
            }

            bool success;
            PrefabUtility.SaveAsPrefabAsset(
                contentsRoot,
                basePrefabPath,
                out success);

            if (!success)
            {
                throw new InvalidOperationException(
                    "Base Prefabの保存に失敗しました。Consoleも確認してください。");
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contentsRoot);
        }

        AssetDatabase.ImportAsset(
            basePrefabPath,
            ImportAssetOptions.ForceUpdate);
    }

    /// <summary>
    /// Variant専用となるサブツリーRootを取得します。
    /// </summary>
    private static List<GameObject> CollectVariantOnlySubtreeRoots(
        Transform root,
        HashSet<string> includedIndexPaths)
    {
        List<GameObject> removeRoots = new List<GameObject>();
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        Dictionary<Transform, string> pathMap = CreateIndexPathMap(root);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current = transforms[i];

            if (current == root)
            {
                continue;
            }

            string currentPath = pathMap[current];

            if (includedIndexPaths.Contains(currentPath))
            {
                continue;
            }

            Transform parent = current.parent;
            string parentPath = pathMap[parent];

            if (!includedIndexPaths.Contains(parentPath))
            {
                continue;
            }

            removeRoots.Add(current.gameObject);
        }

        return removeRoots;
    }

    /// <summary>
    /// 移行元Prefabから一時Variant Prefabを作成します。
    /// Base Prefab InstanceへVariant専用サブツリーをAdded Overrideとして復元します。
    /// </summary>
    private static void CreateTemporaryVariantAsset(
        GameObject sourcePrefab,
        string temporaryVariantPath,
        GameObject basePrefab,
        HashSet<string> includedIndexPaths,
        InternalReferenceSnapshot internalReferenceSnapshot,
        ConversionResult conversionResult)
    {
        PrefabVariantMigrationLogEditor.Info(
            "VariantBuild",
            $"一時Variant生成開始: Temp='{temporaryVariantPath}', Base='{AssetDatabase.GetAssetPath(basePrefab)}'");

        List<string> variantOnlyNamePaths =
            CollectVariantOnlyNamePaths(
                sourcePrefab.transform,
                includedIndexPaths);

        Scene previewScene =
            EditorSceneManager.NewPreviewScene();

        GameObject sourceRoot =
            null;

        GameObject workingRoot =
            null;

        try
        {
            sourceRoot =
                PrefabUtility.InstantiatePrefab(
                    sourcePrefab,
                    previewScene) as GameObject;

            if (sourceRoot == null)
            {
                throw new InvalidOperationException(
                    "移行元Prefabの作業用Instanceを生成できませんでした。");
            }

            workingRoot =
                PrefabUtility.InstantiatePrefab(
                    basePrefab,
                    previewScene) as GameObject;

            if (workingRoot == null)
            {
                throw new InvalidOperationException(
                    "Base Prefabの作業用Instanceを生成できませんでした。");
            }

            /*
             * 外側の移行元PrefabだけをUnpackします。
             * PrefabUnpackMode.OutermostRootを使用することで、
             * Variant側へ残すNested PrefabはPrefab接続とOverrideを維持したまま残します。
             */
            PrefabUtility.UnpackPrefabInstance(
                sourceRoot,
                PrefabUnpackMode.OutermostRoot,
                InteractionMode.AutomatedAction);

            PrefabVariantMigrationLogEditor.Info(
                "VariantBuild",
                "移行元Prefabの外側RootのみUnpackしました。Nested Prefab接続は維持します。");

            workingRoot.name =
                sourceRoot.name;

            PrefabUtility.RecordPrefabInstancePropertyModifications(
                workingRoot);

            List<GameObject> addedVariantRoots =
                MoveVariantOnlySubtrees(
                    sourceRoot,
                    workingRoot,
                    includedIndexPaths);

            Dictionary<UnityEngine.Object, UnityEngine.Object>
                sourceToWorkingObjectMap =
                    CreateSourceToWorkingObjectMap(
                        sourceRoot,
                        workingRoot);

            RemapVariantObjectReferences(
                sourceRoot,
                addedVariantRoots,
                sourceToWorkingObjectMap);

            /*
             * Base生成時にVariant専用Objectを除去すると、Base側Componentから
             * Variant専用Objectへの参照はBase Asset上では成立しないため失われます。
             * 変換前に記録したGameRoot内部参照をここで復元し、
             * Base -> Variant専用参照はVariantのProperty Overrideとして保持します。
             */
            conversionResult.RestoredInternalReferenceCount =
                RestoreInternalReferences(
                    workingRoot,
                    internalReferenceSnapshot);

            PrefabVariantMigrationLogEditor.Info(
                "InternalReference",
                $"GameRoot内部参照復元: "
                + $"Captured={conversionResult.CapturedInternalReferenceCount}, "
                + $"Restored={conversionResult.RestoredInternalReferenceCount}");

            ValidateNoSourceInstanceReferences(
                sourceRoot,
                addedVariantRoots);

            ValidateConvertedInstance(
                workingRoot,
                basePrefab,
                variantOnlyNamePaths);

            bool success;

            PrefabUtility.SaveAsPrefabAsset(
                workingRoot,
                temporaryVariantPath,
                out success);

            if (!success)
            {
                throw new InvalidOperationException(
                    "一時Variant Prefabの保存に失敗しました。Consoleも確認してください。");
            }

            AssetDatabase.ImportAsset(
                temporaryVariantPath,
                ImportAssetOptions.ForceUpdate);

            PrefabVariantMigrationLogEditor.Info(
                "VariantBuild",
                $"一時Variant生成完了: '{temporaryVariantPath}'");
        }
        finally
        {
            if (sourceRoot != null)
            {
                UnityEngine.Object.DestroyImmediate(
                    sourceRoot);
            }

            if (workingRoot != null)
            {
                UnityEngine.Object.DestroyImmediate(
                    workingRoot);
            }

            EditorSceneManager.ClosePreviewScene(
                previewScene);
        }
    }

    /// <summary>
    /// Variant専用サブツリーをBase Prefab Instanceへ追加します。
    /// </summary>
    /// <param name="sourceRoot">移行元Prefab Instance。</param>
    /// <param name="workingRoot">Base Prefab Instance。</param>
    /// <param name="includedIndexPaths">Baseへ含めるIndex Path。</param>
    /// <returns>追加したVariant専用サブツリーRoot。</returns>
    private static List<GameObject> MoveVariantOnlySubtrees(
        GameObject sourceRoot,
        GameObject workingRoot,
        HashSet<string> includedIndexPaths)
    {
        List<GameObject> sourceVariantRoots =
            CollectVariantOnlySubtreeRoots(
                sourceRoot.transform,
                includedIndexPaths);

        sourceVariantRoots.Sort(
            (left, right) =>
            {
                string leftParentPath =
                    GetNamePath(
                        left.transform.parent,
                        sourceRoot.transform);

                string rightParentPath =
                    GetNamePath(
                        right.transform.parent,
                        sourceRoot.transform);

                int parentCompare =
                    string.CompareOrdinal(
                        leftParentPath,
                        rightParentPath);

                if (parentCompare != 0)
                {
                    return parentCompare;
                }

                return left.transform.GetSiblingIndex()
                    .CompareTo(
                        right.transform.GetSiblingIndex());
            });

        List<GameObject> addedRoots =
            new List<GameObject>();

        for (int i = 0;
            i < sourceVariantRoots.Count;
            i++)
        {
            GameObject sourceVariantRoot =
                sourceVariantRoots[i];

            Transform sourceParent =
                sourceVariantRoot.transform.parent;

            string sourceParentNamePath =
                GetNamePath(
                    sourceParent,
                    sourceRoot.transform);

            string sourceObjectPath =
                GetNamePath(
                    sourceVariantRoot.transform,
                    sourceRoot.transform);

            Transform targetParent =
                FindByNamePath(
                    workingRoot.transform,
                    sourceParentNamePath);

            if (targetParent == null)
            {
                throw new InvalidOperationException(
                    $"Variant専用Object '{sourceObjectPath}' "
                    + "の追加先をBase Prefab Instanceから取得できませんでした。");
            }

            int sourceSiblingIndex =
                sourceVariantRoot.transform.GetSiblingIndex();

            bool isNestedPrefab =
                PrefabUtility.IsAnyPrefabInstanceRoot(
                    sourceVariantRoot);

            string nestedPrefabAssetPath =
                isNestedPrefab
                    ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                        sourceVariantRoot)
                    : string.Empty;

            /*
             * Cloneではなく元Object自体を移動します。
             * これにより通常GameObjectはSerializedDataをそのまま保持し、
             * Nested PrefabはPrefab接続・Property Override・内部参照を維持します。
             */
            sourceVariantRoot.transform.SetParent(
                targetParent,
                false);

            sourceVariantRoot.transform.SetSiblingIndex(
                sourceSiblingIndex);

            addedRoots.Add(
                sourceVariantRoot);

            if (isNestedPrefab)
            {
                PrefabVariantMigrationLogEditor.Info(
                    "VariantBuild",
                    $"Nested Prefabを接続維持で移動: '{sourceObjectPath}' "
                    + $"Asset='{nestedPrefabAssetPath}'");
            }
            else
            {
                PrefabVariantMigrationLogEditor.Info(
                    "VariantBuild",
                    $"Variant専用GameObjectを移動: '{sourceObjectPath}'");
            }
        }

        return addedRoots;
    }

    /// <summary>
    /// 移行元Instance内ObjectとVariant作業Instance内Objectの対応表を作成します。
    /// </summary>
    private static Dictionary<UnityEngine.Object, UnityEngine.Object>
        CreateSourceToWorkingObjectMap(
            GameObject sourceRoot,
            GameObject workingRoot)
    {
        Dictionary<UnityEngine.Object, UnityEngine.Object> objectMap =
            new Dictionary<UnityEngine.Object, UnityEngine.Object>();

        Transform[] sourceTransforms =
            sourceRoot.GetComponentsInChildren<Transform>(true);

        for (int i = 0;
            i < sourceTransforms.Length;
            i++)
        {
            Transform sourceTransform =
                sourceTransforms[i];

            string namePath =
                GetNamePath(
                    sourceTransform,
                    sourceRoot.transform);

            Transform targetTransform =
                FindByNamePath(
                    workingRoot.transform,
                    namePath);

            if (targetTransform == null)
            {
                throw new InvalidOperationException(
                    $"移行元Object '{GetDisplayPath(sourceTransform, sourceRoot.transform)}' "
                    + "に対応するVariant側Objectを取得できませんでした。");
            }

            objectMap[sourceTransform.gameObject] =
                targetTransform.gameObject;

            objectMap[sourceTransform] =
                targetTransform;

            MapComponentsByTypeOccurrence(
                sourceTransform,
                targetTransform,
                objectMap);
        }

        return objectMap;
    }

    /// <summary>
    /// 同一GameObject上のComponentを型と同型Component内の順序で対応付けます。
    /// </summary>
    private static void MapComponentsByTypeOccurrence(
        Transform sourceTransform,
        Transform targetTransform,
        Dictionary<UnityEngine.Object, UnityEngine.Object> objectMap)
    {
        Component[] sourceComponents =
            sourceTransform.GetComponents<Component>();

        Component[] targetComponents =
            targetTransform.GetComponents<Component>();

        Dictionary<Type, int> sourceTypeIndices =
            new Dictionary<Type, int>();

        for (int i = 0;
            i < sourceComponents.Length;
            i++)
        {
            Component sourceComponent =
                sourceComponents[i];

            if (sourceComponent == null)
            {
                continue;
            }

            Type componentType =
                sourceComponent.GetType();

            if (!sourceTypeIndices.TryGetValue(
                componentType,
                out int typeOccurrenceIndex))
            {
                typeOccurrenceIndex =
                    0;
            }

            sourceTypeIndices[componentType] =
                typeOccurrenceIndex + 1;

            Component targetComponent =
                FindComponentByTypeOccurrence(
                    targetComponents,
                    componentType,
                    typeOccurrenceIndex);

            if (targetComponent == null)
            {
                throw new InvalidOperationException(
                    $"'{GetDisplayPath(sourceTransform, sourceTransform.root)}' の "
                    + $"{componentType.Name}({typeOccurrenceIndex}) に対応するComponentを取得できませんでした。");
            }

            objectMap[sourceComponent] =
                targetComponent;
        }
    }

    /// <summary>
    /// 指定型のN番目のComponentを取得します。
    /// </summary>
    private static Component FindComponentByTypeOccurrence(
        Component[] components,
        Type componentType,
        int typeOccurrenceIndex)
    {
        int currentOccurrenceIndex =
            0;

        for (int i = 0;
            i < components.Length;
            i++)
        {
            Component component =
                components[i];

            if (component == null
                || component.GetType() != componentType)
            {
                continue;
            }

            if (currentOccurrenceIndex ==
                typeOccurrenceIndex)
            {
                return component;
            }

            currentOccurrenceIndex++;
        }

        return null;
    }

    /// <summary>
    /// Variant専用Object内の参照を移行元InstanceからVariant作業Instanceへ差し替えます。
    /// </summary>
    private static void RemapVariantObjectReferences(
        GameObject sourceRoot,
        List<GameObject> addedVariantRoots,
        Dictionary<UnityEngine.Object, UnityEngine.Object> sourceToWorkingObjectMap)
    {
        for (int rootIndex = 0;
            rootIndex < addedVariantRoots.Count;
            rootIndex++)
        {
            Component[] components =
                addedVariantRoots[rootIndex]
                    .GetComponentsInChildren<Component>(true);

            for (int componentIndex = 0;
                componentIndex < components.Length;
                componentIndex++)
            {
                Component component =
                    components[componentIndex];

                if (component == null
                    || component is Transform)
                {
                    continue;
                }

                SerializedObject serializedObject =
                    new SerializedObject(
                        component);

                SerializedProperty property =
                    serializedObject.GetIterator();

                bool enterChildren =
                    true;

                bool changed =
                    false;

                while (property.Next(enterChildren))
                {

                    if (property.propertyType ==
                        SerializedPropertyType.ObjectReference)
                    {
                        UnityEngine.Object reference =
                            property.objectReferenceValue;

                        if (reference != null
                            && sourceToWorkingObjectMap.TryGetValue(
                                reference,
                                out UnityEngine.Object mappedObjectReference))
                        {
                            PrefabVariantMigrationLogEditor.Info(
                                "ReferenceRemap",
                                $"{component.name}/{property.propertyPath}: "
                                + $"'{reference.name}' -> '{mappedObjectReference.name}'");

                            property.objectReferenceValue =
                                mappedObjectReference;

                            changed =
                                true;
                        }

                        continue;
                    }

                    if (property.propertyType ==
                        SerializedPropertyType.ExposedReference)
                    {
                        UnityEngine.Object reference =
                            property.exposedReferenceValue;

                        if (reference != null
                            && sourceToWorkingObjectMap.TryGetValue(
                                reference,
                                out UnityEngine.Object mappedExposedReference))
                        {
                            PrefabVariantMigrationLogEditor.Info(
                                "ReferenceRemap",
                                $"{component.name}/{property.propertyPath} (Exposed): "
                                + $"'{reference.name}' -> '{mappedExposedReference.name}'");

                            property.exposedReferenceValue =
                                mappedExposedReference;

                            changed =
                                true;
                        }
                    }
                }

                if (!changed)
                {
                    continue;
                }

                serializedObject.ApplyModifiedPropertiesWithoutUndo();

                EditorUtility.SetDirty(
                    component);

                PrefabUtility.RecordPrefabInstancePropertyModifications(
                    component);
            }
        }
    }

    /// <summary>
    /// Variant専用Objectに移行元作業Instanceへの参照が残っていないことを確認します。
    /// </summary>
    private static void ValidateNoSourceInstanceReferences(
        GameObject sourceRoot,
        List<GameObject> addedVariantRoots)
    {
        for (int rootIndex = 0;
            rootIndex < addedVariantRoots.Count;
            rootIndex++)
        {
            Component[] components =
                addedVariantRoots[rootIndex]
                    .GetComponentsInChildren<Component>(true);

            for (int componentIndex = 0;
                componentIndex < components.Length;
                componentIndex++)
            {
                Component component =
                    components[componentIndex];

                if (component == null
                    || component is Transform)
                {
                    continue;
                }

                SerializedObject serializedObject =
                    new SerializedObject(
                        component);

                SerializedProperty property =
                    serializedObject.GetIterator();

                bool enterChildren =
                    true;

                while (property.Next(enterChildren))
                {

                    UnityEngine.Object reference =
                        null;

                    if (property.propertyType ==
                        SerializedPropertyType.ObjectReference)
                    {
                        reference =
                            property.objectReferenceValue;
                    }
                    else if (property.propertyType ==
                        SerializedPropertyType.ExposedReference)
                    {
                        reference =
                            property.exposedReferenceValue;
                    }
                    else
                    {
                        continue;
                    }

                    Transform referencedTransform =
                        GetReferencedTransform(
                            reference);

                    if (referencedTransform == null)
                    {
                        continue;
                    }

                    if (referencedTransform == sourceRoot.transform
                        || referencedTransform.IsChildOf(
                            sourceRoot.transform))
                    {
                        throw new InvalidOperationException(
                            $"Variant専用Object内の参照 '{component.name}/{property.propertyPath}' が"
                            + "移行元作業Instanceを参照したままです。変換を中止します。");
                    }
                }
            }
        }
    }

    /// <summary>
    /// 一時Variant Prefabの保存先を作成します。
    /// </summary>
    /// <param name="sourcePath">移行元PrefabのAsset Path。</param>
    /// <returns>一時Variant PrefabのAsset Path。</returns>
    private static string CreateTemporaryVariantPath(
        string sourcePath)
    {
        string sourceDirectory =
            Path.GetDirectoryName(sourcePath)?.Replace('\\', '/');

        if (string.IsNullOrEmpty(sourceDirectory))
        {
            throw new InvalidOperationException(
                "移行元Prefabのフォルダを取得できませんでした。");
        }

        string sourceName =
            Path.GetFileNameWithoutExtension(sourcePath);

        string candidatePath =
            $"{sourceDirectory}/__{sourceName}_VariantMigrationTemp.prefab";

        return AssetDatabase.GenerateUniqueAssetPath(
            candidatePath);
    }

    /// <summary>
    /// 作成した一時PrefabがBaseを継承するVariantか確認します。
    /// </summary>
    /// <param name="temporaryVariantPath">一時Variant PrefabのAsset Path。</param>
    /// <param name="basePrefabPath">Base PrefabのAsset Path。</param>
    private static void ValidateTemporaryVariant(
        string temporaryVariantPath,
        string basePrefabPath)
    {
        GameObject temporaryVariant =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                temporaryVariantPath);

        if (temporaryVariant == null)
        {
            throw new InvalidOperationException(
                "作成した一時Variant Prefabを読み込めませんでした。");
        }

        if (PrefabUtility.GetPrefabAssetType(temporaryVariant)
            != PrefabAssetType.Variant)
        {
            throw new InvalidOperationException(
                "一時PrefabがVariantとして認識されませんでした。");
        }

        UnityEngine.Object source =
            PrefabUtility.GetCorrespondingObjectFromSource(
                temporaryVariant);

        string actualBasePath =
            AssetDatabase.GetAssetPath(source);

        if (!string.Equals(
            actualBasePath,
            basePrefabPath,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "一時Variant Prefabが指定したBase Prefabを継承していません。");
        }
    }

    /// <summary>
    /// 元Prefabの.metaを維持したままPrefab本体を一時Variantの内容へ置換します。
    /// </summary>
    /// <param name="temporaryVariantPath">一時Variant PrefabのAsset Path。</param>
    /// <param name="sourcePath">元PrefabのAsset Path。</param>
    private static void ReplaceSourcePrefabContents(
        string temporaryVariantPath,
        string sourcePath)
    {
        string projectRoot =
            Directory.GetParent(Application.dataPath)?.FullName;

        if (string.IsNullOrEmpty(projectRoot))
        {
            throw new InvalidOperationException(
                "Unity ProjectのRootパスを取得できませんでした。");
        }

        string temporaryAbsolutePath =
            Path.GetFullPath(
                Path.Combine(
                    projectRoot,
                    temporaryVariantPath));

        string sourceAbsolutePath =
            Path.GetFullPath(
                Path.Combine(
                    projectRoot,
                    sourcePath));

        if (!File.Exists(temporaryAbsolutePath))
        {
            throw new FileNotFoundException(
                "一時Variant Prefabファイルが見つかりません。",
                temporaryAbsolutePath);
        }

        if (!File.Exists(sourceAbsolutePath))
        {
            throw new FileNotFoundException(
                "移行元Prefabファイルが見つかりません。",
                sourceAbsolutePath);
        }

        /*
         * Unityは既存Regular PrefabのRootをPrefab Instanceへ
         * 直接置き換える保存を禁止しています。
         * そのため一時Variantを別Assetとして正常生成した後、
         * 元Prefabの.metaには触れず.prefab本体だけを置換します。
         */
        FileUtil.ReplaceFile(
            temporaryAbsolutePath,
            sourceAbsolutePath);

        AssetDatabase.ImportAsset(
            sourcePath,
            ImportAssetOptions.ForceUpdate);
    }

    /// <summary>
    /// 一時Variant Prefabを削除します。
    /// </summary>
    /// <param name="temporaryVariantPath">削除するAsset Path。</param>
    private static void DeleteTemporaryVariant(
        string temporaryVariantPath)
    {
        if (string.IsNullOrEmpty(temporaryVariantPath))
        {
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(
            temporaryVariantPath) == null)
        {
            return;
        }

        AssetDatabase.DeleteAsset(
            temporaryVariantPath);
    }

    /// <summary>
    /// 変換後InstanceがBase接続とVariant専用Objectを保持しているか確認します。
    /// </summary>
    private static void ValidateConvertedInstance(
        GameObject workingRoot,
        GameObject basePrefab,
        List<string> variantOnlyNamePaths)
    {
        if (!PrefabUtility.IsOutermostPrefabInstanceRoot(workingRoot))
        {
            throw new InvalidOperationException(
                "Base Prefab Instanceへの変換に失敗しました。");
        }

        GameObject source =
            PrefabUtility.GetCorrespondingObjectFromSource(workingRoot);

        if (source != basePrefab)
        {
            throw new InvalidOperationException(
                "変換後Instanceの参照先Base Prefabが一致しません。");
        }

        for (int i = 0; i < variantOnlyNamePaths.Count; i++)
        {
            string namePath = variantOnlyNamePaths[i];
            Transform variantRoot = FindByNamePath(workingRoot.transform, namePath);

            if (variantRoot == null)
            {
                throw new InvalidOperationException(
                    $"Variant専用Object '{namePath}' が変換中に失われました。");
            }

            if (!PrefabUtility.IsAddedGameObjectOverride(variantRoot.gameObject))
            {
                throw new InvalidOperationException(
                    $"Variant専用Object '{namePath}' がAdded GameObject Overrideとして保持されませんでした。");
            }
        }
    }

    /// <summary>
    /// Variant専用サブツリーRootの名前パスを取得します。
    /// </summary>
    private static List<string> CollectVariantOnlyNamePaths(
        Transform root,
        HashSet<string> includedIndexPaths)
    {
        List<string> paths = new List<string>();
        Dictionary<Transform, string> indexPathMap = CreateIndexPathMap(root);
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current = transforms[i];

            if (current == root)
            {
                continue;
            }

            string currentIndexPath = indexPathMap[current];

            if (includedIndexPaths.Contains(currentIndexPath))
            {
                continue;
            }

            Transform parent = current.parent;
            string parentIndexPath = indexPathMap[parent];

            if (!includedIndexPaths.Contains(parentIndexPath))
            {
                continue;
            }

            paths.Add(GetNamePath(current, root));
        }

        return paths;
    }

    /// <summary>
    /// Root相対の名前パスを取得します。
    /// </summary>
    private static string GetNamePath(
        Transform target,
        Transform root)
    {
        if (target == root)
        {
            return string.Empty;
        }

        List<string> names = new List<string>();
        Transform current = target;

        while (current != null && current != root)
        {
            names.Add(current.name);
            current = current.parent;
        }

        names.Reverse();
        return string.Join("/", names);
    }

    /// <summary>
    /// 名前パスからTransformを取得します。
    /// </summary>
    private static Transform FindByNamePath(
        Transform root,
        string namePath)
    {
        if (string.IsNullOrEmpty(namePath))
        {
            return root;
        }

        return root.Find(namePath);
    }

    /// <summary>
    /// Root名やSibling Indexの変更に影響されない名前パスでPrefab内部Objectを記録します。
    /// </summary>
    private static ObjectIdentitySnapshot CaptureSemanticIdentitySnapshot(
        GameObject prefabRoot)
    {
        ObjectIdentitySnapshot snapshot =
            new ObjectIdentitySnapshot();

        Transform root =
            prefabRoot.transform;

        Transform[] transforms =
            root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current =
                transforms[i];

            string namePath =
                GetNamePath(current, root);

            TryAddIdentity(
                snapshot,
                $"GO:{namePath}",
                current.gameObject);

            Component[] components =
                current.GetComponents<Component>();

            Dictionary<Type, int> typeIndices =
                new Dictionary<Type, int>();

            for (int componentIndex = 0;
                componentIndex < components.Length;
                componentIndex++)
            {
                Component component =
                    components[componentIndex];

                if (component == null)
                {
                    continue;
                }

                Type type =
                    component.GetType();

                if (!typeIndices.TryGetValue(
                    type,
                    out int typeIndex))
                {
                    typeIndex = 0;
                }

                typeIndices[type] =
                    typeIndex + 1;

                TryAddIdentity(
                    snapshot,
                    $"COMP:{namePath}:{type.AssemblyQualifiedName}:{typeIndex}",
                    component);
            }
        }

        return snapshot;
    }

    /// <summary>
    /// Prefab外部Assetに保存されているPrefab内部Objectへの参照を記録します。
    /// </summary>
    private static ExternalReferenceSnapshot CaptureExternalReferenceSnapshot(
        string sourceGuid,
        ObjectIdentitySnapshot sourceIdentitySnapshot,
        IReadOnlyList<string> dependentAssetPaths)
    {
        ExternalReferenceSnapshot snapshot =
            new ExternalReferenceSnapshot();

        if (string.IsNullOrEmpty(sourceGuid)
            || sourceIdentitySnapshot == null
            || dependentAssetPaths == null)
        {
            return snapshot;
        }

        HashSet<long> sourceLocalIds =
            new HashSet<long>();

        foreach (KeyValuePair<string, ObjectIdentity> pair
            in sourceIdentitySnapshot.Identities)
        {
            if (!string.Equals(
                pair.Value.Guid,
                sourceGuid,
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            sourceLocalIds.Add(
                pair.Value.LocalId);
        }

        Regex referenceRegex =
            CreateExternalReferenceRegex(sourceGuid);

        for (int i = 0;
            i < dependentAssetPaths.Count;
            i++)
        {
            string assetPath =
                dependentAssetPaths[i];

            if (!TryReadUnityTextAsset(
                assetPath,
                out string text,
                out bool hasUtf8Bom))
            {
                snapshot.UnsupportedAssetPaths.Add(
                    assetPath);

                PrefabVariantMigrationLogEditor.Warning(
                    "ExternalReference",
                    $"UnityテキストAssetとして読み込めないため自動修復対象外です: '{assetPath}'");

                continue;
            }

            MatchCollection matches =
                referenceRegex.Matches(text);

            ExternalReferenceAssetRecord assetRecord =
                null;

            for (int matchIndex = 0;
                matchIndex < matches.Count;
                matchIndex++)
            {
                Match match =
                    matches[matchIndex];

                if (!long.TryParse(
                    match.Groups["fileId"].Value,
                    out long localId)
                    || !sourceLocalIds.Contains(localId))
                {
                    continue;
                }

                if (assetRecord == null)
                {
                    assetRecord =
                        new ExternalReferenceAssetRecord
                        {
                            AssetPath = assetPath,
                            HasUtf8Bom = hasUtf8Bom
                        };
                }

                if (!assetRecord.ReferenceCounts.TryGetValue(
                    localId,
                    out int count))
                {
                    count = 0;
                }

                assetRecord.ReferenceCounts[localId] =
                    count + 1;

                snapshot.ReferencedLocalIds.Add(
                    localId);

                snapshot.TotalReferenceCount++;
            }

            if (assetRecord == null)
            {
                continue;
            }

            snapshot.Assets.Add(
                assetRecord);

            PrefabVariantMigrationLogEditor.Info(
                "ExternalReference",
                $"外部参照Snapshot: Asset='{assetPath}', "
                + $"References={assetRecord.ReferenceCounts.Count}, "
                + $"Occurrences={GetReferenceOccurrenceCount(assetRecord)}");
        }

        PrefabVariantMigrationLogEditor.Info(
            "ExternalReference",
            $"Snapshot完了: Assets={snapshot.Assets.Count}, "
            + $"References={snapshot.TotalReferenceCount}, "
            + $"Unsupported={snapshot.UnsupportedAssetPaths.Count}");

        return snapshot;
    }

    /// <summary>
    /// 1Asset内の参照出現数を取得します。
    /// </summary>
    private static int GetReferenceOccurrenceCount(
        ExternalReferenceAssetRecord assetRecord)
    {
        int total = 0;

        foreach (KeyValuePair<long, int> pair
            in assetRecord.ReferenceCounts)
        {
            total += pair.Value;
        }

        return total;
    }

    /// <summary>
    /// Unity YAML内のPrefab参照を検出する正規表現を作成します。
    /// </summary>
    private static Regex CreateExternalReferenceRegex(
        string sourceGuid)
    {
        string escapedGuid =
            Regex.Escape(sourceGuid);

        string pattern =
            @"(?<prefix>\{fileID:\s*)(?<fileId>-?\d+)"
            + @"(?<guidPrefix>\s*,\s*guid:\s*)"
            + @"(?<guid>"
            + escapedGuid
            + @")"
            + @"(?<suffix>\s*,\s*type:\s*\d+\s*\})";

        return new Regex(
            pattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>
    /// UnityテキストAssetを読み込みます。
    /// </summary>
    private static bool TryReadUnityTextAsset(
        string assetPath,
        out string text,
        out bool hasUtf8Bom)
    {
        text = string.Empty;
        hasUtf8Bom = false;

        string absolutePath =
            GetAbsoluteAssetPath(assetPath);

        if (string.IsNullOrEmpty(absolutePath)
            || !File.Exists(absolutePath))
        {
            return false;
        }

        byte[] bytes =
            File.ReadAllBytes(absolutePath);

        if (bytes.Length <= 0)
        {
            return false;
        }

        hasUtf8Bom =
            bytes.Length >= 3
            && bytes[0] == 0xEF
            && bytes[1] == 0xBB
            && bytes[2] == 0xBF;

        int offset =
            hasUtf8Bom
                ? 3
                : 0;

        text =
            Encoding.UTF8.GetString(
                bytes,
                offset,
                bytes.Length - offset);

        string trimmed =
            text.TrimStart();

        return trimmed.StartsWith(
                "%YAML",
                StringComparison.Ordinal)
            || trimmed.StartsWith(
                "--- !u!",
                StringComparison.Ordinal);
    }

    /// <summary>
    /// Asset Pathを絶対パスへ変換します。
    /// </summary>
    private static string GetAbsoluteAssetPath(
        string assetPath)
    {
        string projectRoot =
            Directory.GetParent(Application.dataPath)?.FullName;

        if (string.IsNullOrEmpty(projectRoot)
            || string.IsNullOrEmpty(assetPath))
        {
            return string.Empty;
        }

        return Path.GetFullPath(
            Path.Combine(
                projectRoot,
                assetPath));
    }

    /// <summary>
    /// 外部参照を持つAssetをバックアップします。
    /// </summary>
    private static void BackupExternalReferenceAssets(
        string backupDirectory,
        ExternalReferenceSnapshot snapshot)
    {
        if (snapshot == null
            || snapshot.Assets.Count <= 0)
        {
            return;
        }

        string externalBackupRoot =
            Path.Combine(
                backupDirectory,
                "ExternalReferences");

        for (int i = 0;
            i < snapshot.Assets.Count;
            i++)
        {
            string assetPath =
                snapshot.Assets[i].AssetPath;

            string sourceAbsolutePath =
                GetAbsoluteAssetPath(assetPath);

            if (string.IsNullOrEmpty(sourceAbsolutePath)
                || !File.Exists(sourceAbsolutePath))
            {
                throw new FileNotFoundException(
                    "外部参照Assetのバックアップ元を取得できません。",
                    assetPath);
            }

            string destinationPath =
                Path.Combine(
                    externalBackupRoot,
                    assetPath.Replace('/', Path.DirectorySeparatorChar));

            string destinationDirectory =
                Path.GetDirectoryName(destinationPath);

            if (!string.IsNullOrEmpty(destinationDirectory))
            {
                Directory.CreateDirectory(
                    destinationDirectory);
            }

            File.Copy(
                sourceAbsolutePath,
                destinationPath,
                true);

            string sourceMetaPath =
                sourceAbsolutePath + ".meta";

            if (File.Exists(sourceMetaPath))
            {
                File.Copy(
                    sourceMetaPath,
                    destinationPath + ".meta",
                    true);
            }
        }

        PrefabVariantMigrationLogEditor.Info(
            "Backup",
            $"外部参照Assetを {snapshot.Assets.Count} 件バックアップしました。");
    }

    /// <summary>
    /// 外部参照Assetをバックアップから復元します。
    /// </summary>
    private static void RestoreExternalReferenceAssets(
        string backupDirectory,
        ExternalReferenceSnapshot snapshot)
    {
        if (snapshot == null
            || snapshot.Assets.Count <= 0
            || string.IsNullOrEmpty(backupDirectory))
        {
            return;
        }

        string externalBackupRoot =
            Path.Combine(
                backupDirectory,
                "ExternalReferences");

        for (int i = 0;
            i < snapshot.Assets.Count;
            i++)
        {
            string assetPath =
                snapshot.Assets[i].AssetPath;

            string destinationAbsolutePath =
                GetAbsoluteAssetPath(assetPath);

            string backupPath =
                Path.Combine(
                    externalBackupRoot,
                    assetPath.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(backupPath)
                || string.IsNullOrEmpty(destinationAbsolutePath))
            {
                continue;
            }

            File.Copy(
                backupPath,
                destinationAbsolutePath,
                true);

            string backupMetaPath =
                backupPath + ".meta";

            if (File.Exists(backupMetaPath))
            {
                File.Copy(
                    backupMetaPath,
                    destinationAbsolutePath + ".meta",
                    true);
            }

            AssetDatabase.ImportAsset(
                assetPath,
                ImportAssetOptions.ForceUpdate);
        }

        PrefabVariantMigrationLogEditor.Warning(
            "Rollback",
            $"外部参照Assetを {snapshot.Assets.Count} 件バックアップから復元しました。");
    }

    /// <summary>
    /// 外部参照が存在するSceneを安全に再読み込みできる状態か確認します。
    /// </summary>
    private static void ValidateLoadedSceneSafety(
        ExternalReferenceSnapshot snapshot)
    {
        if (snapshot == null)
        {
            return;
        }

        bool hasLoadedAffectedScene =
            false;

        for (int i = 0;
            i < snapshot.Assets.Count;
            i++)
        {
            string assetPath =
                snapshot.Assets[i].AssetPath;

            if (!assetPath.EndsWith(
                ".unity",
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Scene scene =
                SceneManager.GetSceneByPath(assetPath);

            if (!scene.IsValid()
                || !scene.isLoaded)
            {
                continue;
            }

            hasLoadedAffectedScene =
                true;

            if (scene.isDirty)
            {
                throw new InvalidOperationException(
                    $"外部参照を修復するScene '{assetPath}' に未保存変更があります。"
                    + " Sceneを保存してから再実行してください。");
            }
        }

        if (!hasLoadedAffectedScene)
        {
            return;
        }

        for (int sceneIndex = 0;
            sceneIndex < SceneManager.sceneCount;
            sceneIndex++)
        {
            Scene scene =
                SceneManager.GetSceneAt(sceneIndex);

            if (scene.IsValid()
                && scene.isLoaded
                && scene.isDirty)
            {
                throw new InvalidOperationException(
                    $"Scene再読み込みが必要ですが、開いているScene '{scene.path}' に未保存変更があります。"
                    + " すべて保存してから再実行してください。");
            }
        }
    }

    /// <summary>
    /// 変換前後のSemantic Keyから旧Local File IDと新Local File IDの対応表を作成します。
    /// </summary>
    private static Dictionary<long, ObjectIdentity> BuildExternalObjectRemap(
        string sourceGuid,
        ObjectIdentitySnapshot beforeSnapshot,
        ObjectIdentitySnapshot afterSnapshot,
        HashSet<long> referencedLocalIds,
        out List<long> unresolvedLocalIds)
    {
        Dictionary<long, ObjectIdentity> remap =
            new Dictionary<long, ObjectIdentity>();

        unresolvedLocalIds =
            new List<long>();

        Dictionary<long, string> beforeKeyByLocalId =
            new Dictionary<long, string>();

        foreach (KeyValuePair<string, ObjectIdentity> pair
            in beforeSnapshot.Identities)
        {
            if (!string.Equals(
                pair.Value.Guid,
                sourceGuid,
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            beforeKeyByLocalId[pair.Value.LocalId] =
                pair.Key;
        }

        foreach (long oldLocalId in referencedLocalIds)
        {
            if (!beforeKeyByLocalId.TryGetValue(
                oldLocalId,
                out string semanticKey)
                || !afterSnapshot.Identities.TryGetValue(
                    semanticKey,
                    out ObjectIdentity afterIdentity))
            {
                unresolvedLocalIds.Add(
                    oldLocalId);

                continue;
            }

            remap[oldLocalId] =
                afterIdentity;
        }

        return remap;
    }

    /// <summary>
    /// 外部Asset内の旧Local File ID参照を変換後のLocal File IDへ置換します。
    /// </summary>
    private static void RepairExternalReferences(
        ExternalReferenceSnapshot snapshot,
        string sourceGuid,
        Dictionary<long, ObjectIdentity> objectRemap,
        ConversionResult result)
    {
        if (snapshot == null
            || snapshot.Assets.Count <= 0)
        {
            return;
        }

        Regex referenceRegex =
            CreateExternalReferenceRegex(sourceGuid);

        for (int assetIndex = 0;
            assetIndex < snapshot.Assets.Count;
            assetIndex++)
        {
            ExternalReferenceAssetRecord assetRecord =
                snapshot.Assets[assetIndex];

            if (!TryReadUnityTextAsset(
                assetRecord.AssetPath,
                out string text,
                out bool hasUtf8Bom))
            {
                throw new InvalidOperationException(
                    $"外部参照Asset '{assetRecord.AssetPath}' を修復時に読み込めませんでした。");
            }

            int repairedCount =
                0;

            string repairedText =
                referenceRegex.Replace(
                    text,
                    match =>
                    {
                        if (!long.TryParse(
                            match.Groups["fileId"].Value,
                            out long oldLocalId)
                            || !assetRecord.ReferenceCounts.ContainsKey(oldLocalId))
                        {
                            return match.Value;
                        }

                        if (!objectRemap.TryGetValue(
                            oldLocalId,
                            out ObjectIdentity newIdentity))
                        {
                            return match.Value;
                        }

                        repairedCount++;

                        return match.Groups["prefix"].Value
                            + newIdentity.LocalId
                            + match.Groups["guidPrefix"].Value
                            + newIdentity.Guid
                            + match.Groups["suffix"].Value;
                    });

            int expectedCount =
                GetReferenceOccurrenceCount(assetRecord);

            if (repairedCount != expectedCount)
            {
                throw new InvalidOperationException(
                    $"外部参照Asset '{assetRecord.AssetPath}' の修復件数が一致しません。"
                    + $" Expected={expectedCount}, Actual={repairedCount}");
            }

            Encoding encoding =
                new UTF8Encoding(
                    hasUtf8Bom);

            File.WriteAllText(
                GetAbsoluteAssetPath(assetRecord.AssetPath),
                repairedText,
                encoding);

            AssetDatabase.ImportAsset(
                assetRecord.AssetPath,
                ImportAssetOptions.ForceUpdate);

            result.RepairedExternalReferenceCount +=
                repairedCount;

            result.RepairedExternalAssetCount++;

            PrefabVariantMigrationLogEditor.Info(
                "ExternalReference",
                $"修復完了: Asset='{assetRecord.AssetPath}', References={repairedCount}");
        }
    }

    /// <summary>
    /// 影響を受けるSceneが開かれている場合、保存済みScene構成を再読み込みします。
    /// </summary>
    private static void ReloadAffectedScenesIfNeeded(
        ExternalReferenceSnapshot snapshot)
    {
        if (snapshot == null)
        {
            return;
        }

        bool requiresReload =
            false;

        for (int i = 0;
            i < snapshot.Assets.Count;
            i++)
        {
            string assetPath =
                snapshot.Assets[i].AssetPath;

            if (!assetPath.EndsWith(
                ".unity",
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Scene scene =
                SceneManager.GetSceneByPath(assetPath);

            if (scene.IsValid()
                && scene.isLoaded)
            {
                requiresReload =
                    true;

                break;
            }
        }

        if (!requiresReload)
        {
            return;
        }

        SceneSetup[] sceneSetup =
            EditorSceneManager.GetSceneManagerSetup();

        EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene,
            NewSceneMode.Single);

        EditorSceneManager.RestoreSceneManagerSetup(
            sceneSetup);

        PrefabVariantMigrationLogEditor.Info(
            "ExternalReference",
            "外部参照対象の開いているSceneを再読み込みしました。");
    }

    /// <summary>
    /// 元PrefabファイルをUnity管理外のフォルダへバックアップします。
    /// </summary>
    private static string CreateBackup(
        string sourcePath)
    {
        string projectRoot =
            Directory.GetParent(Application.dataPath)?.FullName;

        if (string.IsNullOrEmpty(projectRoot))
        {
            throw new InvalidOperationException(
                "Unity ProjectのRootパスを取得できませんでした。");
        }

        string timestamp =
            DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");

        string prefabName =
            Path.GetFileNameWithoutExtension(sourcePath);

        string backupDirectory = Path.Combine(
            projectRoot,
            "PrefabMigrationBackups",
            $"{timestamp}_{prefabName}");

        Directory.CreateDirectory(backupDirectory);

        string sourceAbsolutePath =
            Path.GetFullPath(Path.Combine(projectRoot, sourcePath));

        string sourceMetaAbsolutePath =
            sourceAbsolutePath + ".meta";

        File.Copy(
            sourceAbsolutePath,
            Path.Combine(backupDirectory, Path.GetFileName(sourceAbsolutePath)),
            true);

        if (File.Exists(sourceMetaAbsolutePath))
        {
            File.Copy(
                sourceMetaAbsolutePath,
                Path.Combine(backupDirectory, Path.GetFileName(sourceMetaAbsolutePath)),
                true);
        }

        return backupDirectory;
    }

    /// <summary>
    /// バックアップから元Prefabを復元します。
    /// </summary>
    private static void RestoreBackup(
        string sourcePath,
        string backupDirectory)
    {
        string projectRoot =
            Directory.GetParent(Application.dataPath)?.FullName;

        if (string.IsNullOrEmpty(projectRoot))
        {
            return;
        }

        string sourceAbsolutePath =
            Path.GetFullPath(Path.Combine(projectRoot, sourcePath));

        string sourceMetaAbsolutePath =
            sourceAbsolutePath + ".meta";

        string backupPrefabPath =
            Path.Combine(
                backupDirectory,
                Path.GetFileName(sourceAbsolutePath));

        string backupMetaPath =
            Path.Combine(
                backupDirectory,
                Path.GetFileName(sourceMetaAbsolutePath));

        if (File.Exists(backupPrefabPath))
        {
            File.Copy(
                backupPrefabPath,
                sourceAbsolutePath,
                true);
        }

        if (File.Exists(backupMetaPath))
        {
            File.Copy(
                backupMetaPath,
                sourceMetaAbsolutePath,
                true);
        }

        AssetDatabase.ImportAsset(
            sourcePath,
            ImportAssetOptions.ForceUpdate);
    }

    /// <summary>
    /// 名前変更の影響を受けないIndex PathでLocal File IDを収集します。
    /// </summary>
    /// <param name="prefabRoot">Prefab Root。</param>
    /// <returns>Object識別情報。</returns>
    private static ObjectIdentitySnapshot CaptureIndexIdentitySnapshot(
        GameObject prefabRoot)
    {
        ObjectIdentitySnapshot snapshot =
            new ObjectIdentitySnapshot();

        Transform root =
            prefabRoot.transform;

        Transform[] transforms =
            root.GetComponentsInChildren<Transform>(true);

        for (int i = 0;
            i < transforms.Length;
            i++)
        {
            Transform current =
                transforms[i];

            string indexPath =
                GetIndexPath(
                    current,
                    root);

            TryAddIdentity(
                snapshot,
                $"GO:{indexPath}",
                current.gameObject);

            Component[] components =
                current.GetComponents<Component>();

            Dictionary<Type, int> typeIndices =
                new Dictionary<Type, int>();

            for (int componentIndex = 0;
                componentIndex < components.Length;
                componentIndex++)
            {
                Component component =
                    components[componentIndex];

                if (component == null)
                {
                    continue;
                }

                Type type =
                    component.GetType();

                if (!typeIndices.TryGetValue(
                    type,
                    out int typeIndex))
                {
                    typeIndex =
                        0;
                }

                typeIndices[type] =
                    typeIndex + 1;

                TryAddIdentity(
                    snapshot,
                    $"COMP:{indexPath}:{type.AssemblyQualifiedName}:{typeIndex}",
                    component);
            }
        }

        return snapshot;
    }

    /// <summary>
    /// Prefab編集前後でLocal File IDが維持されているか検証します。
    /// </summary>
    /// <param name="before">変更前Snapshot。</param>
    /// <param name="after">変更後Snapshot。</param>
    private static void ValidateIdentitySnapshotStable(
        ObjectIdentitySnapshot before,
        ObjectIdentitySnapshot after,
        string operationName = "変更")
    {
        if (before.Identities.Count !=
            after.Identities.Count)
        {
            throw new InvalidOperationException(
                $"{operationName}前後でPrefab内部Object数が変化しました。");
        }

        foreach (
            KeyValuePair<string, ObjectIdentity> pair
            in before.Identities)
        {
            if (!after.Identities.TryGetValue(
                pair.Key,
                out ObjectIdentity afterIdentity))
            {
                throw new InvalidOperationException(
                    $"{operationName}後に内部Object '{pair.Key}' を確認できませんでした。");
            }

            if (!string.Equals(
                pair.Value.Guid,
                afterIdentity.Guid,
                StringComparison.Ordinal)
                || pair.Value.LocalId !=
                    afterIdentity.LocalId)
            {
                throw new InvalidOperationException(
                    $"{operationName}により内部Object '{pair.Key}' のGUIDまたはLocal File IDが変化しました。");
            }
        }
    }

    /// <summary>
    /// Prefab内部ObjectのLocal File IDを記録します。
    /// </summary>
    private static ObjectIdentitySnapshot CaptureIdentitySnapshot(
        GameObject prefabRoot)
    {
        ObjectIdentitySnapshot snapshot =
            new ObjectIdentitySnapshot();

        Transform root = prefabRoot.transform;
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform current = transforms[i];
            string objectPath = GetIndexedDisplayPath(current, root);

            TryAddIdentity(
                snapshot,
                $"GO:{objectPath}",
                current.gameObject);

            Component[] components = current.GetComponents<Component>();
            Dictionary<Type, int> typeIndices = new Dictionary<Type, int>();

            for (int componentIndex = 0; componentIndex < components.Length; componentIndex++)
            {
                Component component = components[componentIndex];

                if (component == null)
                {
                    continue;
                }

                Type type = component.GetType();

                if (!typeIndices.TryGetValue(type, out int typeIndex))
                {
                    typeIndex = 0;
                }

                typeIndices[type] = typeIndex + 1;

                string key =
                    $"COMP:{objectPath}:{type.AssemblyQualifiedName}:{typeIndex}";

                TryAddIdentity(snapshot, key, component);
            }
        }

        return snapshot;
    }

    /// <summary>
    /// Local File IDをSnapshotへ追加します。
    /// </summary>
    private static void TryAddIdentity(
        ObjectIdentitySnapshot snapshot,
        string key,
        UnityEngine.Object target)
    {
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
            target,
            out string guid,
            out long localId))
        {
            return;
        }

        snapshot.Identities[key] =
            new ObjectIdentity
            {
                Key = key,
                Guid = guid,
                LocalId = localId
            };
    }

    /// <summary>
    /// 兄弟Indexを含む一意な表示パスを取得します。
    /// </summary>
    private static string GetIndexedDisplayPath(
        Transform target,
        Transform root)
    {
        if (target == root)
        {
            return $"{root.name}[ROOT]";
        }

        List<string> segments = new List<string>();
        Transform current = target;

        while (current != null && current != root)
        {
            segments.Add($"{current.name}[{current.GetSiblingIndex()}]");
            current = current.parent;
        }

        segments.Add($"{root.name}[ROOT]");
        segments.Reverse();

        return string.Join("/", segments);
    }

    /// <summary>
    /// 変換前後のLocal File IDを比較します。
    /// </summary>
    private static void CompareIdentitySnapshots(
        ObjectIdentitySnapshot before,
        ObjectIdentitySnapshot after,
        ConversionResult result)
    {
        foreach (KeyValuePair<string, ObjectIdentity> pair in before.Identities)
        {
            if (!after.Identities.TryGetValue(
                pair.Key,
                out ObjectIdentity afterIdentity))
            {
                result.MissingIdentityCount++;
                continue;
            }

            if (string.Equals(
                    pair.Value.Guid,
                    afterIdentity.Guid,
                    StringComparison.Ordinal)
                && pair.Value.LocalId == afterIdentity.LocalId)
            {
                result.StableLocalIdCount++;
            }
            else
            {
                result.ChangedLocalIdCount++;
            }
        }

        foreach (KeyValuePair<string, ObjectIdentity> pair in after.Identities)
        {
            if (!before.Identities.ContainsKey(pair.Key))
            {
                result.AddedIdentityCount++;
            }
        }
    }

    /// <summary>
    /// 検証メッセージを追加します。
    /// </summary>
    private static void AddIssue(
        AnalysisResult result,
        IssueSeverity severity,
        string title,
        string message)
    {
        result.Issues.Add(
            new ValidationIssue(
                severity,
                title,
                message));
    }
}

#endif
