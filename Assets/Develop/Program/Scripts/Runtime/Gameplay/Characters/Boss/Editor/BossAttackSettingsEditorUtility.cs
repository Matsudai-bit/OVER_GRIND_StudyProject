using System;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>攻撃設定用Inspectorで共有するシリアライズ項目と安全なリスト編集です。</summary>
public static class BossAttackSettingsEditorUtility
{
    public const string ATTACK_SETTINGS = "m_attackSettings";
    public const string ATTACK_TYPE = "m_attackType";
    public const string ATTACK_ID = "m_attackIdentifier";
    public const string TRIGGER = "m_animationTriggerName";
    public const string PARAMETER_ASSET = "m_parameterAsset";
    public const string BINDINGS = "m_hitboxBindings";
    public const string GROUPS = "m_hitboxGroups";
    public const string HITBOX_ID = "m_hitboxId";
    public const string HITBOX_IDS = "m_hitboxIds";
    public const string HITBOXES = "m_attackHitboxes";
    public const string PARAMETERS = "m_attackDamageParameters";
    public const string DAMAGES = "m_hitboxDamageParameters";
    public const string DAMAGE = "m_damage";
    public const string CONTROLLER = "m_attackDamageController";
    public const string REGISTRY = "m_attackHitboxRegistry";
    private const float SMALL_BUTTON_WIDTH = 26f;
    private const float DELETE_BUTTON_WIDTH = 44f;

    /// <summary>スクリプト参照を読み取り専用で表示します。</summary>
    public static void DrawScript(SerializedObject source)
    {
        using (new EditorGUI.DisabledScope(true))
            EditorUi.Property(source, "m_Script", "Script");
    }

    /// <summary>設定の表示名を取得します。</summary>
    public static string GetAttackName(SerializedProperty element)
    {
        var reference = GetObject(element?.FindPropertyRelative(ATTACK_ID));
        return reference != null ? reference.name : "Attack ID 未設定";
    }

    /// <summary>列挙値の実際の表示名を取得します。</summary>
    public static string GetEnumName(SerializedProperty property)
    {
        if (property == null || property.propertyType != SerializedPropertyType.Enum)
            return "ID 不明";
        int index = property.enumValueIndex;
        return index >= 0 && index < property.enumNames.Length ? property.enumNames[index] : "無効なID";
    }

    /// <summary>プロパティの参照を安全に取得します。</summary>
    public static Object GetObject(SerializedProperty property) =>
        property != null && property.propertyType == SerializedPropertyType.ObjectReference
            ? property.objectReferenceValue : null;

    /// <summary>検索条件を大文字・小文字を区別せず比較します。</summary>
    public static bool Matches(string value, string filter) =>
        string.IsNullOrWhiteSpace(filter) ||
        (!string.IsNullOrEmpty(value) && value.IndexOf(filter.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);

    /// <summary>フォールドアウト式カードリストを編集します。追加時の複製データは初期化します。</summary>
    public static void DrawList(SerializedProperty list, string addLabel, EditorUi.Tone tone,
        Func<SerializedProperty, string> title, Action<SerializedProperty> draw,
        Action<SerializedProperty> initialize, string filter = "")
    {
        if (list == null || !list.isArray)
        {
            EditorGUILayout.HelpBox("設定一覧が見つかりません。", MessageType.Error);
            return;
        }
        if (list.arraySize == 0) EditorUi.Note("登録がありません。下のボタンから追加してください。");

        int displayed = 0;
        for (int index = 0; index < list.arraySize; ++index)
        {
            var element = list.GetArrayElementAtIndex(index);
            string name = title(element);
            if (!Matches(name, filter)) continue;
            ++displayed;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorUi.Header("設定 " + (index + 1), tone);
                using (new EditorGUILayout.HorizontalScope())
                {
                    element.isExpanded = EditorGUILayout.Foldout(element.isExpanded, "詳細", true);
                    using (new EditorGUI.DisabledScope(index == 0))
                    {
                        if (GUILayout.Button("↑", GUILayout.Width(SMALL_BUTTON_WIDTH)))
                        {
                            list.MoveArrayElement(index, index - 1);
                            return;
                        }
                    }
                    using (new EditorGUI.DisabledScope(index == list.arraySize - 1))
                    {
                        if (GUILayout.Button("↓", GUILayout.Width(SMALL_BUTTON_WIDTH)))
                        {
                            list.MoveArrayElement(index, index + 1);
                            return;
                        }
                    }
                    if (EditorUi.Button("削除", EditorUi.Tone.ERROR, GUILayout.Width(DELETE_BUTTON_WIDTH)) &&
                        EditorUtility.DisplayDialog("設定を削除", name + " を一覧から削除しますか？", "削除", "キャンセル"))
                    {
                        Delete(list, index);
                        return;
                    }
                }
                EditorGUILayout.LabelField(name, EditorStyles.wordWrappedLabel);
                if (element.isExpanded) draw(element);
            }
        }
        if (displayed == 0 && list.arraySize > 0) EditorUi.Note("検索に一致する設定はありません。");
        if (EditorUi.Button(addLabel, tone))
        {
            int index = list.arraySize;
            list.InsertArrayElementAtIndex(index);
            var element = list.GetArrayElementAtIndex(index);
            initialize(element);
            element.isExpanded = true;
        }
    }

    /// <summary>単純な参照/Enumリストを編集します。ダイアログで削除を確認します。</summary>
    public static void DrawValueList(SerializedProperty list, string label, bool isObject)
    {
        if (list == null) return;
        EditorGUILayout.LabelField(label + " (" + list.arraySize + ")", EditorStyles.boldLabel);
        for (int index = 0; index < list.arraySize; ++index)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var element = list.GetArrayElementAtIndex(index);
                DrawField(element, isObject ? "判定" : "Hitbox ID",
                    isObject ? typeof(AttackHitbox) : null, true);
                if (EditorUi.Button("×", EditorUi.Tone.ERROR, GUILayout.Width(SMALL_BUTTON_WIDTH)) &&
                    EditorUtility.DisplayDialog("要素を削除", "この要素の登録を解除しますか？", "削除", "キャンセル"))
                {
                    Delete(list, index);
                    return;
                }
            }
        }
        if (EditorUi.Button("＋ " + label + "を追加", EditorUi.Tone.REFERENCE))
        {
            int index = list.arraySize;
            list.InsertArrayElementAtIndex(index);
            var element = list.GetArrayElementAtIndex(index);
            if (isObject) element.objectReferenceValue = null;
            else element.enumValueIndex = 0;
        }
    }

    /// <summary>Prefab overrideとUndoを保つSerializedProperty入力欄です。Headerの二重描画を避けます。</summary>
    public static void DrawField(SerializedProperty property, string label, Type objectType = null,
        bool allowSceneObjects = false)
    {
        if (property == null) return;
        Rect rect = EditorGUILayout.GetControlRect();
        GUIContent content = EditorGUI.BeginProperty(rect, new GUIContent(label), property);
        try
        {
            EditorGUI.BeginChangeCheck();
            switch (property.propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    Object reference = EditorGUI.ObjectField(rect, content, property.objectReferenceValue,
                        objectType ?? typeof(Object), allowSceneObjects &&
                        !EditorUtility.IsPersistent(property.serializedObject.targetObject));
                    if (EditorGUI.EndChangeCheck()) property.objectReferenceValue = reference;
                    break;
                case SerializedPropertyType.Enum:
                    int index = EditorGUI.Popup(rect, content, property.enumValueIndex,
                        Array.ConvertAll(property.enumNames, name => new GUIContent(name)));
                    if (EditorGUI.EndChangeCheck() && index >= 0) property.enumValueIndex = index;
                    break;
                case SerializedPropertyType.Integer:
                    int value = EditorGUI.DelayedIntField(rect, content, property.intValue);
                    if (EditorGUI.EndChangeCheck()) property.intValue = Mathf.Max(0, value);
                    break;
                case SerializedPropertyType.String:
                    string text = EditorGUI.DelayedTextField(rect, content, property.stringValue);
                    if (EditorGUI.EndChangeCheck()) property.stringValue = text;
                    break;
                default:
                    EditorGUI.PropertyField(rect, property, content);
                    EditorGUI.EndChangeCheck();
                    break;
            }
        }
        finally { EditorGUI.EndProperty(); }
    }

    /// <summary>新規行の値を明示的に初期化します。</summary>
    public static void ResetObject(SerializedProperty element, string name)
    {
        var property = element.FindPropertyRelative(name);
        if (property != null) property.objectReferenceValue = null;
    }

    /// <summary>新規行のEnumを初期値に戻します。</summary>
    public static void ResetEnum(SerializedProperty element, string name)
    {
        var property = element.FindPropertyRelative(name);
        if (property != null) property.enumValueIndex = 0;
    }

    /// <summary>新規行の子リストを空にします。</summary>
    public static void ResetList(SerializedProperty element, string name)
    {
        var property = element.FindPropertyRelative(name);
        if (property != null) property.arraySize = 0;
    }

    // Unityの参照配列は削除が2回必要な場合があります。
    private static void Delete(SerializedProperty list, int index)
    {
        int size = list.arraySize;
        list.DeleteArrayElementAtIndex(index);
        if (list.arraySize == size) list.DeleteArrayElementAtIndex(index);
    }
}
