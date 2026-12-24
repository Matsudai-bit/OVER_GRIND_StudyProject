using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>キャラクターと参照先ScriptableObjectから選択可能な数値を収集します。</summary>
public sealed class CharacterDebugLiveSourceCatalog
{
    private const int MAX_ASSET_DEPTH = 6;
    private readonly string m_scriptPath;
    private readonly string m_rootLabel;
    private readonly string m_componentGroup;
    private readonly List<NumericEntry> m_entries = new();
    private readonly HashSet<string> m_ids = new();
    private readonly HashSet<ScriptableObject> m_visitedAssets = new();

    /// <summary>対象のScript配置と表示名を指定します。</summary>
    public CharacterDebugLiveSourceCatalog(string scriptPath, string rootLabel)
    {
        m_scriptPath = scriptPath;
        m_rootLabel = rootLabel;
        m_componentGroup = rootLabel + "のScript";
    }

    /// <summary>数値の出所と読み取り処理です。</summary>
    public sealed class NumericEntry
    {
        public string Id;
        public string Group;
        public string Source;
        public string Label;
        public string FieldPath;
        public Func<string> Read;
    }

    /// <summary>収集した数値の一覧です。</summary>
    public IReadOnlyList<NumericEntry> Entries => m_entries;

    /// <summary>指定したPrefabまたは実行中オブジェクトから数値を再収集します。</summary>
    public void Rebuild(GameObject characterRoot)
    {
        m_entries.Clear();
        m_ids.Clear();
        m_visitedAssets.Clear();
        if (characterRoot == null) return;

        foreach (MonoBehaviour component in characterRoot.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component == null || !IsTargetComponent(component)) continue;
            string hierarchy = GetRelativePath(characterRoot.transform, component.transform, m_rootLabel);
            MonoBehaviour[] sameType = component.GetComponents<MonoBehaviour>();
            int ordinal = 0;
            foreach (MonoBehaviour sibling in sameType)
            {
                if (sibling == component) break;
                if (sibling != null && sibling.GetType() == component.GetType()) ordinal++;
            }
            string sourceId = $"component|{hierarchy}|{component.GetType().FullName}|{ordinal}";
            string source = hierarchy + " / " + component.GetType().Name;
            AddSource(component, sourceId, m_componentGroup, source, 0);
        }
        m_entries.Sort((left, right) =>
        {
            int groupOrder = string.Compare(left.Group, right.Group, StringComparison.Ordinal);
            if (groupOrder != 0) return groupOrder;
            int sourceOrder = string.Compare(left.Source, right.Source, StringComparison.OrdinalIgnoreCase);
            return sourceOrder != 0 ? sourceOrder : string.Compare(left.Label, right.Label, StringComparison.Ordinal);
        });
    }

    /// <summary>対象キャラクターに関係するScriptだけを対象にします。</summary>
    private bool IsTargetComponent(MonoBehaviour component)
    {
        if (component is Health || component is AttackHitbox || component is Hurtbox) return true;
        MonoScript script = MonoScript.FromMonoBehaviour(component);
        return script != null && AssetDatabase.GetAssetPath(script).StartsWith(m_scriptPath, StringComparison.Ordinal);
    }

    /// <summary>Prefab名が変わっても一致する階層名を返します。</summary>
    private static string GetRelativePath(Transform root, Transform target, string rootLabel)
    {
        if (target == root) return rootLabel;
        string path = GetSegmentName(target);
        while (target.parent != null && target.parent != root)
        {
            target = target.parent;
            path = GetSegmentName(target) + "/" + path;
        }
        return rootLabel + "/" + path;
    }

    /// <summary>同名の兄弟GameObjectを区別できる階層名を返します。</summary>
    private static string GetSegmentName(Transform target)
    {
        Transform parent = target.parent;
        if (parent == null) return target.name;
        int count = 0;
        int index = 0;
        for (int child = 0; child < parent.childCount; child++)
        {
            Transform sibling = parent.GetChild(child);
            if (sibling.name != target.name) continue;
            if (sibling == target) index = count;
            count++;
        }
        return count > 1 ? $"{target.name}[{index + 1}]" : target.name;
    }

    /// <summary>保存数値、公開数値プロパティ、参照先ScriptableObjectを調べます。</summary>
    private void AddSource(Object source, string sourceId, string group, string sourceName, int depth)
    {
        SerializedObject serialized = new SerializedObject(source);
        SerializedProperty iterator = serialized.GetIterator();
        while (iterator.NextVisible(true))
        {
            if (iterator.propertyPath == "m_Script" ||
                iterator.propertyPath.EndsWith(".Array.size", StringComparison.Ordinal)) continue;
            if (iterator.propertyType == SerializedPropertyType.Integer ||
                iterator.propertyType == SerializedPropertyType.Float)
            {
                string path = iterator.propertyPath;
                AddEntry(new NumericEntry
                {
                    Id = sourceId + "|field|" + path,
                    Group = group,
                    Source = sourceName,
                    Label = PlayerSettingJapaneseLabels.GetLabel(iterator),
                    FieldPath = path,
                    Read = () => ReadSerializedNumber(source, path)
                });
            }
            else if (depth < MAX_ASSET_DEPTH && iterator.propertyType == SerializedPropertyType.ObjectReference &&
                     iterator.objectReferenceValue is ScriptableObject asset &&
                     IsProjectScriptableAsset(asset) && m_visitedAssets.Add(asset))
            {
                string assetPath = AssetDatabase.GetAssetPath(asset);
                if (string.IsNullOrEmpty(assetPath)) continue;
                string assetId = "asset|" + AssetDatabase.AssetPathToGUID(assetPath);
                AddSource(asset, assetId, "参照ScriptableData", asset.name, depth + 1);
            }
        }

        foreach (PropertyInfo property in source.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!property.CanRead || property.GetIndexParameters().Length != 0 || !IsNumeric(property.PropertyType))
                continue;
            PropertyInfo captured = property;
            AddEntry(new NumericEntry
            {
                Id = sourceId + "|property|" + property.Name,
                Group = group,
                Source = sourceName,
                Label = PlayerSettingJapaneseLabels.GetLabel(property.Name) + "（実行値）",
                FieldPath = property.Name,
                Read = () => ReadPropertyNumber(source, captured)
            });
        }
    }

    /// <summary>ゲーム側で定義されたScriptableObjectだけを対象にします。</summary>
    private static bool IsProjectScriptableAsset(ScriptableObject asset)
    {
        MonoScript script = MonoScript.FromScriptableObject(asset);
        return script != null && AssetDatabase.GetAssetPath(script).StartsWith("Assets/", StringComparison.Ordinal);
    }

    /// <summary>重複しない数値候補を登録します。</summary>
    private void AddEntry(NumericEntry entry)
    {
        if (m_ids.Add(entry.Id)) m_entries.Add(entry);
    }

    /// <summary>SerializedPropertyから現在値を読み取ります。</summary>
    private static string ReadSerializedNumber(Object source, string path)
    {
        if (source == null) return "対象なし";
        try
        {
            SerializedProperty property = new SerializedObject(source).FindProperty(path);
            if (property == null) return "項目なし";
            return property.propertyType == SerializedPropertyType.Integer
                ? property.longValue.ToString(CultureInfo.InvariantCulture)
                : property.type == "double"
                    ? property.doubleValue.ToString("0.###", CultureInfo.InvariantCulture)
                    : property.floatValue.ToString("0.###", CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return "取得不可";
        }
    }

    /// <summary>公開プロパティから現在値を読み取ります。</summary>
    private static string ReadPropertyNumber(Object source, PropertyInfo property)
    {
        if (source == null) return "対象なし";
        try
        {
            object value = property.GetValue(source);
            return value is IFormattable formatted
                ? formatted.ToString("0.###", CultureInfo.InvariantCulture)
                : Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        catch (Exception)
        {
            return "取得不可";
        }
    }

    /// <summary>実行時に表示できる数値型か判定します。</summary>
    private static bool IsNumeric(Type type)
    {
        TypeCode code = Type.GetTypeCode(type);
        return code == TypeCode.Byte || code == TypeCode.SByte || code == TypeCode.Int16 ||
               code == TypeCode.UInt16 || code == TypeCode.Int32 || code == TypeCode.UInt32 ||
               code == TypeCode.Int64 || code == TypeCode.UInt64 || code == TypeCode.Single ||
               code == TypeCode.Double || code == TypeCode.Decimal;
    }
}
