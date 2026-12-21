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
            /// <summary>検証項目の見出し。</summary>
            public string Title { get; }
            /// <summary>検証結果の詳細。</summary>
            public string Detail { get; }
            /// <summary>検証項目に合格したか。</summary>
            public bool Passed { get; }

            /// <summary>個別チェックの表示結果を初期化します。</summary>
            /// <param name="title">見出しの表示文字列。</param>
            /// <param name="detail">検証結果の詳細説明。</param>
            /// <param name="passed">検証が成功したか。</param>
            public Result(string title, string detail, bool passed)
            { Title = title; Detail = detail; Passed = passed; }
        }

        // 検証レポートの表示名。
        [SerializeField] private string m_reportTitle;
        // 各検証項目を実行する処理。
        private Func<List<Result>> m_runner;
        // 最後に取得した検証結果。
        private List<Result> m_results = new List<Result>();
        // レポートのスクロール位置。
        private Vector2 m_scroll;
        // 現在表示する結果タブ。
        private int m_tab;

        /// <summary>チェックを実行し、結果ウィンドウを開きます。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="runner">検証結果一覧を生成する処理。</param>
        public static void Open(string title, Func<List<Result>> runner)
        {
            // 処理対象の参照を取得します。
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
        /// <param name="results">個別チェック結果を追加する一覧。</param>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="check">実行する検証処理。</param>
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

        /// <summary>登録済みのチェックを実行し、例外も結果へ記録します。</summary>
        private void Run()
        {
            // 必要な参照と処理条件を確認します。
            if (m_runner == null) return;
            try { m_results = m_runner() ?? new List<Result>(); }
            catch (Exception exception)
            {
                m_results = new List<Result> { new Result("検証実行", exception.Message, false) };
                Debug.LogException(exception);
            }
            Repaint();
        }

        /// <summary>検証結果と操作手順をウィンドウに表示します。</summary>
        private void OnGUI()
        {
            // 現在の設定と操作用コントロールを描画します。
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
