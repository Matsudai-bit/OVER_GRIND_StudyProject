using System;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>攻撃設定用Inspectorで共有するシリアライズ項目と安全なリスト編集です。</summary>
public static class BossAttackSettingsEditorUtility
{
    // 攻撃設定のシリアライズ名。
    public const string ATTACK_SETTINGS = "m_attackSettings";
    // 攻撃種類のシリアライズ名。
    public const string ATTACK_TYPE = "m_attackType";
    // 攻撃識別子のシリアライズ名。
    public const string ATTACK_ID = "m_attackIdentifier";
    // 発動Triggerのシリアライズ名。
    public const string TRIGGER = "m_animationTriggerName";
    // パラメータアセット参照のシリアライズ名。
    public const string PARAMETER_ASSET = "m_parameterAsset";
    // 攻撃と判定の対応配列のシリアライズ名。
    public const string BINDINGS = "m_hitboxBindings";
    // 判定グループ配列のシリアライズ名。
    public const string GROUPS = "m_hitboxGroups";
    // 判定識別子のシリアライズ名。
    public const string HITBOX_ID = "m_hitboxId";
    // 判定識別子配列のシリアライズ名。
    public const string HITBOX_IDS = "m_hitboxIds";
    // 判定参照配列のシリアライズ名。
    public const string HITBOXES = "m_attackHitboxes";
    // 攻撃パラメータ参照のシリアライズ名。
    public const string PARAMETERS = "m_attackDamageParameters";
    // ダメージ設定配列のシリアライズ名。
    public const string DAMAGES = "m_hitboxDamageParameters";
    // ダメージ値のシリアライズ名。
    public const string DAMAGE = "m_damage";
    // コントローラ参照のシリアライズ名。
    public const string CONTROLLER = "m_attackDamageController";
    // 判定登録コンポーネントのシリアライズ名。
    public const string REGISTRY = "m_attackHitboxRegistry";
    // 小型操作ボタンの幅。
    private const float SMALL_BUTTON_WIDTH = 26f;
    // 削除ボタンの幅。
    private const float DELETE_BUTTON_WIDTH = 44f;

    /// <summary>スクリプト参照を読み取り専用で表示します。</summary>
    /// <param name="source">スクリプト参照を持つSerializedObject。</param>
    public static void DrawScript(SerializedObject source)
    {
        using (new EditorGUI.DisabledScope(true))
            EditorUi.Property(source, "m_Script", "Script");
    }

    /// <summary>設定の表示名を取得します。</summary>
    /// <param name="element">描画・初期化するリストの要素。</param>
    /// <returns>攻撃識別子の名前。未設定の場合はその旨の表示名。</returns>
    public static string GetAttackName(SerializedProperty element)
    {
        // 処理対象の参照を取得します。
        var reference = GetObject(element?.FindPropertyRelative(ATTACK_ID));
        return reference != null ? reference.name : "Attack ID 未設定";
    }

    /// <summary>列挙値の実際の表示名を取得します。</summary>
    /// <param name="property">編集・参照対象のシリアライズプロパティ。</param>
    /// <returns>有効な列挙値の名称。不正の場合はその旨の表示名。</returns>
    public static string GetEnumName(SerializedProperty property)
    {
        // 必要な参照と処理条件を確認します。
        if (property == null || property.propertyType != SerializedPropertyType.Enum)
            return "ID 不明";
        int index = property.enumValueIndex;
        return index >= 0 && index < property.enumNames.Length ? property.enumNames[index] : "無効なID";
    }

    /// <summary>プロパティの参照を安全に取得します。</summary>
    /// <param name="property">編集・参照対象のシリアライズプロパティ。</param>
    /// <returns>参照されたUnityオブジェクト。参照型でなければnull。</returns>
    public static Object GetObject(SerializedProperty property) =>
        property != null && property.propertyType == SerializedPropertyType.ObjectReference
            ? property.objectReferenceValue : null;

    /// <summary>検索条件を大文字・小文字を区別せず比較します。</summary>
    /// <param name="value">検索対象の表示文字列。</param>
    /// <param name="filter">表示対象を絞り込む検索文字列。</param>
    /// <returns>true：検索条件が空、または文字列が一致します。false：一致しません。</returns>
    public static bool Matches(string value, string filter) =>
        string.IsNullOrWhiteSpace(filter) ||
        (!string.IsNullOrEmpty(value) && value.IndexOf(filter.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);

    /// <summary>フォールドアウト式カードリストを編集します。追加時の複製データは初期化します。</summary>
    /// <param name="list">編集または検証対象のSerializedProperty配列。</param>
    /// <param name="addLabel">追加ボタンの表示名。</param>
    /// <param name="tone">用途に応じたEditorの配色種別。</param>
    /// <param name="title">各要素の表示名を取得する関数。</param>
    /// <param name="draw">各要素の編集UIを描画する処理。</param>
    /// <param name="initialize">新規要素に複製された値を初期化する処理。</param>
    /// <param name="filter">表示対象を絞り込む検索文字列。</param>
    public static void DrawList(SerializedProperty list, string addLabel, EditorUi.Tone tone,
        Func<SerializedProperty, string> title, Action<SerializedProperty> draw,
        Action<SerializedProperty> initialize, string filter = "")
    {
        // 必要な参照と処理条件を確認します。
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
    /// <param name="list">編集または検証対象のSerializedProperty配列。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="isObject">リスト要素がオブジェクト参照型か。</param>
    public static void DrawValueList(SerializedProperty list, string label, bool isObject)
    {
        // 必要な参照と処理条件を確認します。
        if (list == null) return;

        // 現在の設定と操作用コントロールを描画します。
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
    /// <param name="property">編集・参照対象のシリアライズプロパティ。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    /// <param name="objectType">オブジェクト入力欄で許可する参照型。</param>
    /// <param name="allowSceneObjects">シーン内オブジェクトの指定を許可するか。</param>
    public static void DrawField(SerializedProperty property, string label, Type objectType = null,
        bool allowSceneObjects = false)
    {
        // 必要な参照と処理条件を確認します。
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
    /// <param name="element">描画・初期化するリストの要素。</param>
    /// <param name="name">対象のプロパティ名。</param>
    public static void ResetObject(SerializedProperty element, string name)
    {
        // 処理対象の参照を取得します。
        var property = element.FindPropertyRelative(name);

        // 必要な参照と処理条件を確認します。
        if (property != null) property.objectReferenceValue = null;
    }

    /// <summary>新規行のEnumを初期値に戻します。</summary>
    /// <param name="element">描画・初期化するリストの要素。</param>
    /// <param name="name">対象のプロパティ名。</param>
    public static void ResetEnum(SerializedProperty element, string name)
    {
        // 処理対象の参照を取得します。
        var property = element.FindPropertyRelative(name);

        // 必要な参照と処理条件を確認します。
        if (property != null) property.enumValueIndex = 0;
    }

    /// <summary>新規行の子リストを空にします。</summary>
    /// <param name="element">描画・初期化するリストの要素。</param>
    /// <param name="name">対象のプロパティ名。</param>
    public static void ResetList(SerializedProperty element, string name)
    {
        // 処理対象の参照を取得します。
        var property = element.FindPropertyRelative(name);

        // 必要な参照と処理条件を確認します。
        if (property != null) property.arraySize = 0;
    }

    // Unityの参照配列は削除が2回必要な場合があります。
    /// <summary>参照型の要素も含めて指定配列要素を削除します。</summary>
    /// <param name="list">編集または検証対象のSerializedProperty配列。</param>
    /// <param name="index">処理対象の要素番号。</param>
    private static void Delete(SerializedProperty list, int index)
    {
        int size = list.arraySize;
        list.DeleteArrayElementAtIndex(index);
        if (list.arraySize == size) list.DeleteArrayElementAtIndex(index);
    }
}
