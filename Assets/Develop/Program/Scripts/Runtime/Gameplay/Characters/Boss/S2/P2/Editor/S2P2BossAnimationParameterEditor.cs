using System;
using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

/// <summary>Animatorのフルパス設定とState選択・検証を支援します。</summary>
[CustomEditor(typeof(S2P2BossAnimationParameterAsset))]
public sealed class S2P2BossAnimationParameterEditor : Editor
{
    // 検証用Controller。Assetのシリアライズには追加しない。
    private RuntimeAnimatorController m_controller;
    // Stateパス一覧を取得したAnimator Controller。
    private AnimatorController m_cachedController;
    // Stateパス一覧を取得したレイヤー番号。
    private int m_cachedLayer = -1;
    // 選択可能なAnimator Stateパスのキャッシュ。
    private string[] m_paths = Array.Empty<string>();
    // 操作ガイドの開閉状態。
    private bool m_help;

    /// <summary>Animatorの構成変更に備えてProject変更の通知を購読します。</summary>
    private void OnEnable() => EditorApplication.projectChanged += ClearCache;
    /// <summary>Project変更の通知の購読を解除します。</summary>
    private void OnDisable() => EditorApplication.projectChanged -= ClearCache;

    /// <summary>Animator State設定を分類し、選択用リストを提供します。</summary>
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 現在の設定と操作用コントロールを描画します。
        EditorUi.Title("P2 アニメーション設定", "Animator LayerとStateのフルパスを指定します。Controllerは検証のためだけに選択します。");

        // 「Animator Controller · 任意の確認用」の設定項目を描画します。
        using (EditorUi.Card("Animator Controller · 任意の確認用", Tone.REFERENCE))
        {
            EditorGUI.BeginChangeCheck();
            m_controller = (RuntimeAnimatorController)EditorGUILayout.ObjectField("検証用Controller", m_controller, typeof(RuntimeAnimatorController), false);
            if (EditorGUI.EndChangeCheck()) ClearCache();
            EditorUi.Property(serializedObject, "m_layerIndex", "Layer番号", "0 = Base Layer");
            var controller = GetController();
            int layer = serializedObject.FindProperty("m_layerIndex").intValue;
            if (controller != null && layer >= 0 && layer < controller.layers.Length)
            {
                RefreshPaths(controller, layer);
                EditorUi.Status("選択中: " + controller.layers[layer].name + " / " + m_paths.Length + " State", Tone.SUCCESS);
            }
            else
            {
                m_paths = Array.Empty<string>();
                if (m_controller == null) EditorUi.Note("Controllerを指定すると、State名入力の補助と存在チェックが有効になります。");
                else EditorGUILayout.HelpBox("ControllerのLayer番号または種類を確認してください。", MessageType.Warning);
            }
        }

        // 「待機 · Idle」の設定項目を描画します。
        using (EditorUi.Card("待機 · Idle", Tone.BASIC))
            DrawPath("m_idleStatePath", "待機State");

        // 「脚別のけ反り · Recoil」の設定項目を描画します。
        using (EditorUi.Card("脚別のけ反り · Recoil", Tone.DETAIL))
        {
            DrawPath("m_recoilFL", "FL / 左前");
            DrawPath("m_recoilFR", "FR / 右前");
            DrawPath("m_recoilRL", "RL / 左後");
            DrawPath("m_recoilRR", "RR / 右後");
        }
        serializedObject.ApplyModifiedProperties();
        m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
        if (m_help) EditorUi.ManualSection("State接続", Tone.NEUTRAL,
            "例: Base Layer.S2P2_Recoil_FL。サブStateMachineにある場合は階層を全て含めます。",
            "検証用Controllerはアセットに保存されません。ボスが実際に使用するControllerを指定してください。",
            "Idleはループ、Recoilは非ループ。自動遷移についてはP2基盤導入手順を参照してください。",
            "Controllerの存在確認はState名のみで、実際の再生や遷移はPlay Modeで検証してください。");
    }

    /// <summary>Animator Stateのフルパスを入力・選択できる欄を描画します。</summary>
    /// <param name="name">対象のプロパティ名。</param>
    /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
    private void DrawPath(string name, string label)
    {
        // 処理対象の参照を取得します。
        var p = serializedObject.FindProperty(name);

        // 現在の設定と操作用コントロールを描画します。
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        p.stringValue = EditorGUILayout.TextField("フルパス", p.stringValue);
        if (string.IsNullOrWhiteSpace(p.stringValue))
            EditorGUILayout.HelpBox("Stateのフルパスが未設定です。", MessageType.Warning);

        // 必要な参照と処理条件を確認します。
        if (m_paths.Length == 0) return;
        int found = Array.IndexOf(m_paths, p.stringValue);
        string[] options = new string[m_paths.Length + 1];
        options[0] = "Stateを選択…";
        Array.Copy(m_paths, 0, options, 1, m_paths.Length);

        // 現在の設定と操作用コントロールを描画します。
        EditorGUI.BeginChangeCheck();

        // 以降の処理に必要な値を計算します。
        int selected = EditorGUILayout.Popup("候補", found + 1, options);

        // 必要な参照と処理条件を確認します。
        if (EditorGUI.EndChangeCheck() && selected > 0) p.stringValue = m_paths[selected - 1];
        if (Array.IndexOf(m_paths, p.stringValue) < 0)
            EditorGUILayout.HelpBox("指定されたLayerに一致するStateがありません。", MessageType.Warning);
        else EditorUi.Note("✓ State名一致");
    }

    /// <summary>Override Controllerを解決して元のAnimator Controllerを取得します。</summary>
    /// <returns>元のAnimator Controller。取得できなければnull。</returns>
    private AnimatorController GetController()
    {
        RuntimeAnimatorController current = m_controller;

        // OverrideControllerは元ControllerのStateMachineを共有します。
        for (int depth = 0; depth < 16 && current is AnimatorOverrideController over; ++depth)
            current = over.runtimeAnimatorController;
        return current as AnimatorController;
    }

    /// <summary>Animatorとレイヤーが変わった場合にStateパス一覧を更新します。</summary>
    /// <param name="controller">StateやTriggerを取得するAnimator Controller。</param>
    /// <param name="layer">対象Animatorレイヤーのインデックス。</param>
    private void RefreshPaths(AnimatorController controller, int layer)
    {
        if (controller == m_cachedController && layer == m_cachedLayer) return;
        m_cachedController = controller;
        m_cachedLayer = layer;
        var paths = new List<string>();
        var layerInfo = controller.layers[layer];
        CollectPaths(layerInfo.stateMachine, layerInfo.name, paths);
        paths.Sort(StringComparer.Ordinal);
        m_paths = paths.ToArray();
    }

    /// <summary>子StateMachineも再帰的に調べてStateのフルパスを収集します。</summary>
    /// <param name="machine">探索対象のAnimator StateMachine。</param>
    /// <param name="prefix">Stateフルパスの親階層名。</param>
    /// <param name="paths">収集したStateのフルパスを追加する一覧。</param>
    private static void CollectPaths(AnimatorStateMachine machine, string prefix, List<string> paths)
    {
        // 必要な参照と処理条件を確認します。
        if (machine == null) return;
        foreach (var state in machine.states)
            if (state.state != null) paths.Add(prefix + "." + state.state.name);
        foreach (var child in machine.stateMachines)
            if (child.stateMachine != null) CollectPaths(child.stateMachine, prefix + "." + child.stateMachine.name, paths);
    }

    /// <summary>Animator Stateパスのキャッシュを破棄し再描画します。</summary>
    private void ClearCache()
    {
        m_cachedController = null;
        m_cachedLayer = -1;
        m_paths = Array.Empty<string>();
        Repaint();
    }
}
