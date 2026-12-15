using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BabySpiderParameter))]
public class BoxGroupEditor : Editor
{
    // 変数名とグループ名の対応表
    private readonly Dictionary<string, string> m_groupMap = new Dictionary<string, string>();

    private void OnEnable()
    {
        m_groupMap.Clear();

        // 継承元を順にたどる
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            FieldInfo[] fields = type.GetFields(
                BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

            foreach (FieldInfo field in fields)
            {
                BoxGroupAttribute attribute = field.GetCustomAttribute<BoxGroupAttribute>();

                // BoxGroupが付いている場合
                if (attribute != null)
                {
                    // 変数名とグループ名を登録する
                    m_groupMap[field.Name] = attribute.GroupName;
                }
            }
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 開いている枠のグループ名
        string openGroup = null;

        SerializedProperty property = serializedObject.GetIterator();
        bool enterChildren = true;

        while (property.NextVisible(enterChildren))
        {
            enterChildren = false;

            // スクリプト参照の場合
            if (property.propertyPath == "m_Script")
            {
                // 編集不可で表示する
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.PropertyField(property);
                }
                continue;
            }

            // BoxGroupが付いている場合
            if (m_groupMap.TryGetValue(property.name, out string group))
            {
                // 前の枠を閉じて新しい枠を開く
                CloseBox(openGroup);
                OpenBox(group);
                openGroup = group;
            }

            EditorGUILayout.PropertyField(property, true);
        }

        CloseBox(openGroup);

        serializedObject.ApplyModifiedProperties();
    }

    // 枠を開く
    private void OpenBox(string group)
    {
        // グループ名がある場合
        if (!string.IsNullOrEmpty(group))
        {
            // タイトル付きの枠を始める
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(group, EditorStyles.boldLabel);
        }
    }

    // 枠を閉じる
    private void CloseBox(string group)
    {
        // 枠が開いている場合
        if (!string.IsNullOrEmpty(group))
        {
            // 枠を終えて余白を入れる
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(2);
        }
    }
}