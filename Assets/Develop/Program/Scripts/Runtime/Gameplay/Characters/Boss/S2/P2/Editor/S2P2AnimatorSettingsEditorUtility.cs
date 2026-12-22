using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Animator設定用のTrigger・監視State選択と検証を共有します。</summary>
public sealed class S2P2AnimatorSettingsEditorUtility
{
    // 選択中の実Animator Controllerから取得した候補。
    private string[] m_triggers = Array.Empty<string>();
    private string[] m_states = Array.Empty<string>();
    // 旧フルパスを含めた監視識別子ごとの一致数。
    private readonly Dictionary<string, int> m_stateCounts = new();
    // Animator Controllerを検証できているか。
    private bool m_hasController;
    private bool m_hasLayer;

    /// <summary>検証対象のControllerからTriggerとState候補を取得します。</summary>
    /// <param name="current">検証用Controller。Override Controllerにも対応します。</param>
    /// <param name="layer">検証するレイヤー番号。</param>
    public void Refresh(RuntimeAnimatorController current, int layer)
    {
        // Override Controllerの元Controllerを解決します。
        while (current is AnimatorOverrideController over)
        {
            current = over.runtimeAnimatorController;
        }

        // Project編集後の設定も反映できるよう候補を再取得します。
        var controller = current as AnimatorController;
        m_hasController = controller != null;
        m_hasLayer = m_hasController && layer >= 0 && layer < controller.layers.Length;
        m_triggers = m_hasController ? controller.parameters
            .Where(parameter => parameter.type == AnimatorControllerParameterType.Trigger)
            .Select(parameter => parameter.name).OrderBy(name => name).ToArray() : Array.Empty<string>();
        m_stateCounts.Clear();
        var candidates = new HashSet<string>();
        if (m_hasLayer)
        {
            var layerInfo = controller.layers[layer];
            CollectStates(layerInfo.stateMachine, layerInfo.name, candidates);
        }

        // 同じ名称・Tagが複数Stateに存在する候補を除外します。
        m_states = candidates.Where(name => m_stateCounts[name] == 1).OrderBy(name => name).ToArray();
    }

    /// <summary>Triggerの入力・登録候補・型を表示します。</summary>
    /// <param name="property">Trigger名のSerializedProperty。</param>
    /// <param name="label">画面上の項目名。</param>
    public void DrawTrigger(SerializedProperty property, string label)
    {
        DrawChoice(property, label, m_triggers);
        if (string.IsNullOrWhiteSpace(property.stringValue))
        {
            EditorGUILayout.HelpBox("Trigger名を設定してください。", MessageType.Warning);
        }
        else if (m_hasController && !m_triggers.Contains(property.stringValue))
        {
            EditorGUILayout.HelpBox("選択Controllerに同名のTriggerがありません。", MessageType.Warning);
        }
    }

    /// <summary>監視Stateの入力・候補・一意性を表示します。</summary>
    /// <param name="property">監視State識別子のSerializedProperty。</param>
    /// <param name="label">画面上の項目名。</param>
    public void DrawState(SerializedProperty property, string label)
    {
        DrawChoice(property, label, m_states);
        if (string.IsNullOrWhiteSpace(property.stringValue))
        {
            EditorGUILayout.HelpBox("State名またはTagを設定してください。", MessageType.Warning);
        }
        else if (m_hasController && (!m_hasLayer ||
            !m_stateCounts.TryGetValue(property.stringValue, out int count) || count != 1))
        {
            EditorGUILayout.HelpBox("指定Layerに一意に一致するStateがありません。Layer・重複名・Tagを確認してください。", MessageType.Warning);
        }
    }

    /// <summary>Stateの短い名前・Tagを候補にし、旧フルパスも照合対象に含めます。</summary>
    /// <param name="machine">探索対象のStateMachine。</param>
    /// <param name="prefix">旧フルパスの親階層名。</param>
    /// <param name="candidates">選択可能な短い識別子候補。</param>
    private void CollectStates(AnimatorStateMachine machine, string prefix, HashSet<string> candidates)
    {
        if (machine == null)
        {
            return;
        }

        // 各Stateの同義識別子は一度だけカウントします。
        foreach (var childState in machine.states)
        {
            var state = childState.state;
            if (state == null) continue;
            var identifiers = new HashSet<string> { state.name, prefix + "." + state.name };
            candidates.Add(state.name);
            if (!string.IsNullOrWhiteSpace(state.tag))
            {
                candidates.Add(state.tag);
                identifiers.Add(state.tag);
            }

            foreach (string identifier in identifiers)
            {
                m_stateCounts.TryGetValue(identifier, out int count);
                m_stateCounts[identifier] = count + 1;
            }
        }

        // サブStateMachineも同一レイヤー内の識別子として登録します。
        foreach (var child in machine.stateMachines)
        {
            if (child.stateMachine != null)
            {
                CollectStates(child.stateMachine, prefix + "." + child.stateMachine.name, candidates);
            }
        }
    }

    /// <summary>手入力とController候補の選択欄を描画します。</summary>
    /// <param name="property">入力・変更するSerializedProperty。</param>
    /// <param name="label">項目名。</param>
    /// <param name="choices">選択可能な名前一覧。</param>
    private static void DrawChoice(SerializedProperty property, string label, string[] choices)
    {
        EditorGUILayout.PropertyField(property, new GUIContent(label));
        if (choices.Length == 0) return;

        // 手入力を維持したまま候補から選べるようにします。
        string[] options = new string[choices.Length + 1];
        options[0] = "候補を選択…";
        Array.Copy(choices, 0, options, 1, choices.Length);
        EditorGUI.BeginChangeCheck();
        int selected = EditorGUILayout.Popup("Controller候補", Array.IndexOf(choices, property.stringValue) + 1, options);
        if (EditorGUI.EndChangeCheck() && selected > 0)
        {
            property.stringValue = choices[selected - 1];
        }
    }
}
