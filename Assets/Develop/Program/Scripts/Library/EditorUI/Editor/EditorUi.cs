using System;
using UnityEditor;
using UnityEngine;

namespace OverGrind.EditorUI
{
    /// <summary>Editorツール共通のテーマ対応レイアウトと状態表示を提供します。</summary>
    public static class EditorUi
    {
        /// <summary>Editor表示に使用する配色の役割。</summary>
        public enum Tone { BASIC, REFERENCE, DETAIL, SUCCESS, WARNING, ERROR, NEUTRAL }

        // カード見出しの高さ。
        private const float HEADER_HEIGHT = 26f;
        // 見出しアクセントの幅。
        private const float ACCENT_WIDTH = 4f;
        // 見出しの描画スタイルキャッシュ。
        private static GUIStyle m_headerStyle;
        // タイトルの描画スタイルキャッシュ。
        private static GUIStyle m_titleStyle;

        /// <summary>カテゴリに対応するテーマ別アクセントを取得します。</summary>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        /// <returns>指定した配色種別のアクセント色。</returns>
        public static Color Accent(Tone tone)
        {
            bool dark = EditorGUIUtility.isProSkin;
            switch (tone)
            {
                case Tone.BASIC: return dark ? new Color(.36f,.68f,1f) : new Color(.12f,.35f,.68f);
                case Tone.REFERENCE: return dark ? new Color(.26f,.82f,.81f) : new Color(.05f,.43f,.45f);
                case Tone.DETAIL: return dark ? new Color(.8f,.65f,1f) : new Color(.43f,.23f,.70f);
                case Tone.SUCCESS: return dark ? new Color(.37f,.82f,.49f) : new Color(.12f,.48f,.22f);
                case Tone.WARNING: return dark ? new Color(1f,.74f,.35f) : new Color(.65f,.35f,.08f);
                case Tone.ERROR: return dark ? new Color(1f,.49f,.49f) : new Color(.69f,.19f,.21f);
                default: return dark ? new Color(.68f,.72f,.77f) : new Color(.37f,.40f,.44f);
            }
        }

        /// <summary>XYZ軸専用の色です。状態の色とは用途を分離します。</summary>
        /// <param name="axis">軸番号（XYZまたは6軸のインデックス）。</param>
        /// <returns>指定軸に対応したテーマ別の色。</returns>
        public static Color AxisColor(int axis)
        {
            bool dark = EditorGUIUtility.isProSkin;
            switch (axis % 3)
            {
                case 0: return dark ? new Color(1f,.40f,.42f) : new Color(.73f,.13f,.16f);
                case 1: return dark ? new Color(.36f,.85f,.48f) : new Color(.09f,.49f,.19f);
                default: return dark ? new Color(.35f,.67f,1f) : new Color(.12f,.33f,.74f);
            }
        }

        /// <summary>タイトルと用途を描画します。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="subtitle">補足説明の表示文字列。</param>
        public static void Title(string title, string subtitle)
        {
            // 必要な参照と処理条件を確認します。
            if (m_titleStyle == null)
                m_titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 17, wordWrap = true };

            // 現在の設定と操作用コントロールを描画します。
            GUILayout.Label(title, m_titleStyle);
            if (!string.IsNullOrEmpty(subtitle)) Note(subtitle);
            EditorGUILayout.Space(3f);
        }

        /// <summary>色帯とラベルを持つグループ見出しを描画します。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        public static void Header(string title, Tone tone)
        {
            // 必要な参照と処理条件を確認します。
            if (m_headerStyle == null)
                m_headerStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft };
            Rect rect = GUILayoutUtility.GetRect(1f, HEADER_HEIGHT, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                Color tint = Accent(tone);
                Color background = tint;
                background.a = .13f;
                EditorGUI.DrawRect(rect, background);
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, ACCENT_WIDTH, rect.height), tint);
            }

            // 現在の設定と操作用コントロールを描画します。
            GUI.Label(new Rect(rect.x + 10f, rect.y, Mathf.Max(0f, rect.width - 14f), rect.height), title, m_headerStyle);
        }

        /// <summary>カードの描画スコープを開始します。usingで閉じます。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        /// <returns>usingで描画領域を閉じるためのスコープ。</returns>
        public static IDisposable Card(string title, Tone tone)
        {
            return new CardScope(title, tone);
        }

        private sealed class CardScope : IDisposable
        {
            /// <summary>色分けされたカードの描画領域を開始します。</summary>
            /// <param name="title">見出しの表示文字列。</param>
            /// <param name="tone">用途に応じたEditorの配色種別。</param>
            public CardScope(string title, Tone tone)
            {
                // 現在の設定と操作用コントロールを描画します。
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                Header(title, tone);
                EditorGUILayout.Space(3f);
            }

            /// <summary>カードの描画領域を閉じて余白を調整します。</summary>
            public void Dispose()
            {
                // 現在の設定と操作用コントロールを描画します。
                EditorGUILayout.Space(3f);
                EditorGUILayout.EndVertical();
                EditorGUILayout.Space(4f);
            }
        }

        /// <summary>補足説明を折り返して表示します。</summary>
        /// <param name="text">表示する文字列。</param>
        public static void Note(string text) => EditorGUILayout.LabelField(text, EditorStyles.wordWrappedMiniLabel);

        /// <summary>カテゴリ色付きの操作ボタンを描画します。無効状態はUnity標準に従います。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        /// <param name="options">ボタンのレイアウト指定。</param>
        /// <returns>true：ボタンが押されました。false：押されていません。</returns>
        public static bool Button(string title, Tone tone, params GUILayoutOption[] options)
        {
            Color previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = Color.Lerp(Color.white, Accent(tone), .32f);
                return GUILayout.Button(title, options);
            }
            finally { GUI.backgroundColor = previous; }
        }

        /// <summary>色とテキストの両方で状態を表示します。</summary>
        /// <param name="text">表示する文字列。</param>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        public static void Status(string text, Tone tone)
        {
            MessageType type = tone == Tone.ERROR ? MessageType.Error :
                tone == Tone.WARNING ? MessageType.Warning : MessageType.None;
            if (type != MessageType.None)
            {
                EditorGUILayout.HelpBox(text, type);
                return;
            }
            using (Card(text, tone)) { }
        }

        /// <summary>SerializedPropertyを日本語ラベルと説明付きで描画します。</summary>
        /// <param name="source">読み込み・複製元の対象。</param>
        /// <param name="name">対象のプロパティ名。</param>
        /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
        /// <param name="tooltip">項目の補足説明。</param>
        /// <param name="children">子プロパティを含めて描画するか。</param>
        public static void Property(SerializedObject source, string name, string label, string tooltip = "", bool children = false)
        {
            // 処理対象の参照を取得します。
            var property = source.FindProperty(name);

            // 必要な参照と処理条件を確認します。
            if (property == null) { EditorGUILayout.HelpBox("設定項目が見つかりません: " + name, MessageType.Error); return; }

            // 現在の設定と操作用コントロールを描画します。
            EditorGUILayout.PropertyField(property, new GUIContent(label, tooltip), children);
        }

        /// <summary>確率を百分率の入力欄として編集します。保持値は0～1です。</summary>
        /// <param name="property">編集・参照対象のシリアライズプロパティ。</param>
        /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
        /// <param name="tooltip">項目の補足説明。</param>
        public static void Percent(SerializedProperty property, string label, string tooltip = "")
        {
            // 必要な参照と処理条件を確認します。
            if (property == null) return;

            // 現在の設定と操作用コントロールを描画します。
            EditorGUI.BeginChangeCheck();
            float stored = property.floatValue;
            bool valid = !float.IsNaN(stored) && !float.IsInfinity(stored) && stored >= 0f && stored <= 1f;

            // 以降の処理に必要な値を計算します。
            float value = EditorGUILayout.Slider(new GUIContent(label + " (%)", tooltip),
                valid ? stored * 100f : 0f, 0f, 100f);
            if (EditorGUI.EndChangeCheck()) property.floatValue = Mathf.Clamp01(value * .01f);
            if (!valid) EditorGUILayout.HelpBox(label + "：0〜100%の有限値を指定してください。", MessageType.Error);
        }

        /// <summary>数値を単位付きで編集し、無効な既存値を明示します。</summary>
        /// <param name="property">編集・参照対象のシリアライズプロパティ。</param>
        /// <param name="label">Inspectorやグラフ上の項目表示名。</param>
        /// <param name="min">設定または描画範囲の下限。</param>
        /// <param name="max">設定または描画範囲の上限。</param>
        public static void Number(SerializedProperty property, string label, float min, float max = float.MaxValue)
        {
            // 必要な参照と処理条件を確認します。
            if (property == null) return;
            float stored = property.floatValue;

            // 現在の設定と操作用コントロールを描画します。
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.DelayedFloatField(label, stored);
            if (EditorGUI.EndChangeCheck() && !float.IsNaN(value) && !float.IsInfinity(value))
                property.floatValue = Mathf.Clamp(value, min, max);
            if (float.IsNaN(property.floatValue) || float.IsInfinity(property.floatValue) ||
                property.floatValue < min || property.floatValue > max)
                EditorGUILayout.HelpBox(label + "：有効な数値範囲に設定してください。", MessageType.Error);
        }

        /// <summary>比率を色付きバーと凡例で表示します。</summary>
        /// <param name="labels">各項目の表示名の一覧。</param>
        /// <param name="values">各項目に対応する値の一覧。</param>
        /// <param name="tones">項目ごとに使用する配色種別の一覧。</param>
        public static void Distribution(string[] labels, float[] values, Tone[] tones)
        {
            // 必要な参照と処理条件を確認します。
            if (labels == null || values == null || tones == null ||
                labels.Length != values.Length || labels.Length != tones.Length) return;
            Rect bar = GUILayoutUtility.GetRect(1f, 15f, GUILayout.ExpandWidth(true));
            float cursor = bar.x;
            for (int index = 0; index < values.Length; ++index)
            {
                float value = Mathf.Clamp01(values[index]);
                float width = Mathf.Min(bar.xMax - cursor, bar.width * value);
                if (Event.current.type == EventType.Repaint && width > 0f)
                    EditorGUI.DrawRect(new Rect(cursor, bar.y, width, bar.height), Accent(tones[index]));
                cursor += width;
            }
            for (int index = 0; index < labels.Length; ++index)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect chip = GUILayoutUtility.GetRect(10f, 10f, GUILayout.Width(10f), GUILayout.Height(10f));
                    if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(chip, Accent(tones[index]));
                    EditorGUILayout.LabelField(labels[index], GUILayout.ExpandWidth(true));
                    GUILayout.Label($"{values[index]:P1}", EditorStyles.boldLabel, GUILayout.Width(68f));
                }
            }
        }

        /// <summary>ツール内マニュアルの分類された手順カードを表示します。</summary>
        /// <param name="title">見出しの表示文字列。</param>
        /// <param name="tone">用途に応じたEditorの配色種別。</param>
        /// <param name="steps">操作手順の説明文一覧。</param>
        public static void ManualSection(string title, Tone tone, params string[] steps)
        {
            using (Card(title, tone))
            {
                foreach (string step in steps) EditorGUILayout.LabelField("• " + step, EditorStyles.wordWrappedLabel);
            }
        }
    }
}
