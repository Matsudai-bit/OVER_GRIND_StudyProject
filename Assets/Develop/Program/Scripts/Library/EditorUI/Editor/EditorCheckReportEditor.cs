using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace OverGrind.EditorUI
{
    /// <summary>読み取り専用の複数チェック結果を一覧で表示します。</summary>
    public sealed class EditorCheckReportEditor : EditorWindow
    {
        /// <summary>一つの検証結果です。</summary>
        public sealed class Result
        {
            public string Title { get; }
            public string Detail { get; }
            public bool Passed { get; }

            public Result(string title, string detail, bool passed)
            { Title = title; Detail = detail; Passed = passed; }
        }

        [SerializeField] private string m_reportTitle;
        private Func<List<Result>> m_runner;
        private List<Result> m_results = new List<Result>();
        private Vector2 m_scroll;
        private int m_tab;

        /// <summary>チェックを実行し、結果ウィンドウを開きます。</summary>
        public static void Open(string title, Func<List<Result>> runner)
        {
            var window = GetWindow<EditorCheckReportEditor>();
            window.titleContent = new GUIContent("Logic Checks");
            window.minSize = new Vector2(440f, 340f);
            window.m_reportTitle = title;
            window.m_runner = runner;
            window.m_tab = 0;
            window.Run();
            window.Show();
        }

        /// <summary>個別の検証を実行し、失敗しても次の項目へ進みます。</summary>
        public static void Check(List<Result> results, string title, Action check)
        {
            try
            {
                check();
                results.Add(new Result(title, "すべての条件を確認しました。", true));
                Debug.Log("[Logic Check] " + title + " : 成功");
            }
            catch (Exception exception)
            {
                results.Add(new Result(title, exception.Message, false));
                Debug.LogException(exception);
            }
        }

        private void Run()
        {
            if (m_runner == null) return;
            try { m_results = m_runner() ?? new List<Result>(); }
            catch (Exception exception)
            {
                m_results = new List<Result> { new Result("検証実行", exception.Message, false) };
                Debug.LogException(exception);
            }
            Repaint();
        }

        private void OnGUI()
        {
            EditorUi.Title(string.IsNullOrEmpty(m_reportTitle) ? "Logic Checks" : m_reportTitle, "シーン・Prefab・保存済みAssetを変更しないロジックチェックです。");
            m_tab = GUILayout.Toolbar(m_tab, new[] { "検証結果", "マニュアル" });
            m_scroll = EditorGUILayout.BeginScrollView(m_scroll);
            try
            {
                if (m_tab == 1)
                {
                    EditorUi.ManualSection("使い方", EditorUi.Tone.BASIC,
                        "Toolsメニューから対象チェックを実行します。",
                        "成功・失敗の項目を確認します。失敗時は詳細内容とConsoleで原因を確認できます。",
                        "再実行で最新の状態を確認できます。Domain Reload後はToolsメニューから再度開いてください。");
                    EditorUi.ManualSection("確認対象外", EditorUi.Tone.WARNING,
                        "このチェックは固定条件のロジック検証です。実際のAnimator、物理、Sceneの参照、モデルプレビュー、Maya実UIは別途確認してください。");
                    return;
                }
                int passed = 0;
                foreach (var result in m_results) if (result.Passed) passed++;
                int failed = m_results.Count - passed;
                EditorUi.Header($"成功 {passed}  /  失敗 {failed}  /  合計 {m_results.Count}",
                    failed > 0 ? EditorUi.Tone.ERROR : passed > 0 ? EditorUi.Tone.SUCCESS : EditorUi.Tone.NEUTRAL);
                using (new EditorGUI.DisabledScope(m_runner == null))
                    if (EditorUi.Button("チェックを再実行", EditorUi.Tone.BASIC)) Run();
                if (m_runner == null) EditorUi.Note("Toolsメニューからチェックを開いてください。");
                foreach (var result in m_results)
                {
                    using (EditorUi.Card((result.Passed ? "✓ 成功 · " : "失敗 · ") + result.Title,
                        result.Passed ? EditorUi.Tone.SUCCESS : EditorUi.Tone.ERROR))
                        EditorUi.Note(result.Detail);
                }
            }
            finally { EditorGUILayout.EndScrollView(); }
        }
    }
}
