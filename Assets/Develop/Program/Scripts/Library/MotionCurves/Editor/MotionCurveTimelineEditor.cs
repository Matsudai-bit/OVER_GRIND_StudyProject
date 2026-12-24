using System;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>フレーム/秒の目盛りを持つインラインカーブとキードラッグ操作を提供します。</summary>
    public sealed class MotionCurveTimelineEditor
    {
        // 曲線描画に使用する評価サンプル数。
        private const int SAMPLE_COUNT = 160;
        // 表示対象とするキーの上限。
        private const int MAX_VISIBLE_KEYS = 450;
        // グラフ左の余白。
        private const float LEFT_MARGIN = 46f;
        // グラフ右の余白。
        private const float RIGHT_MARGIN = 12f;
        // グラフ上の余白。
        private const float TOP_MARGIN = 14f;
        // グラフ下の余白。
        private const float BOTTOM_MARGIN = 24f;
        // キー選択時のクリック判定半径。
        private const float KEY_HIT_RADIUS = 7f;
        // キー時刻比較の許容誤差。
        private const float TIME_EPSILON = 0.000001f;
        // ドラッグ操作に対応するUndoグループ。
        private int m_dragGroup = -1;
        // ドラッグ開始時のキーとの位置差。
        private Vector2 m_dragOffset;
        // ドラッグ開始時の横位置。
        private float m_dragStartX;
        // ドラッグ時の表示範囲下限。
        private float m_dragMin;
        // ドラッグ時の表示範囲上限。
        private float m_dragMax;
        // ドラッグ対象キーの現在時刻。
        private bool m_draggedTime;
        // カーブ描画用の座標キャッシュ。
        private readonly Vector3[] m_line = new Vector3[SAMPLE_COUNT + 1];

        /// <summary>選択軸のカーブを描画し、空白クリックでシーク、キーをドラッグして編集します。</summary>
        /// <param name="area">グラフ全体の描画領域。</param>
        /// <param name="axis">正規化時間で保存される軸。</param>
        /// <param name="axisIndex">色を識別する軸番号。</param>
        /// <param name="scale">表示時刻の最大値（フレーム数/秒/1）。</param>
        /// <param name="unit">時間表示の単位。</param>
        /// <param name="frameCount">区間内の総フレーム数。</param>
        /// <param name="snap">フレームへスナップするか。</param>
        /// <param name="progress">現在の正規化再生時刻。</param>
        /// <param name="min">曲線Y範囲の下端。</param>
        /// <param name="max">曲線Y範囲の上端。</param>
        /// <param name="selection">選択キー番号。</param>
        /// <param name="seek">空白クリック・シーク。</param>
        /// <param name="selectTime">キー選択時刻の通知。</param>
        /// <param name="apply">編集結果を作業コピーへ適用する関数。</param>
        public void Draw(Rect area, MotionCurveAxis axis, int axisIndex, float scale, string unit,
            float frameCount, bool snap, float progress, float min, float max, ref int selection,
            Action<float> seek, Action<float> selectTime, Action<AnimationCurve> apply)
        {
            // 必要な参照と処理条件を確認します。
            if (axis?.Curve == null || area.width < LEFT_MARGIN + RIGHT_MARGIN + 40f || area.height < 80f)
                return;
            var curve = axis.Curve;
            if (curve.length == 0 || !MotionCurveAxis.IsFinite(scale) || scale <= 0f) return;

            // 以降の処理に必要な値を計算します。
            Rect plot = new Rect(area.x + LEFT_MARGIN, area.y + TOP_MARGIN,
                area.width - LEFT_MARGIN - RIGHT_MARGIN, area.height - TOP_MARGIN - BOTTOM_MARGIN);
            min = Mathf.Min(-1f, min);
            max = Mathf.Max(2f, max);
            float span = max - min;

            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(span) || span <= 0f) return;
            int control = GUIUtility.GetControlID(FocusType.Passive, area);
            Event evt = Event.current;
            selection = Mathf.Clamp(selection, 0, curve.length - 1);

            // 操作中にYの表示範囲がずれないようドラッグ開始時の範囲を固定します。
            if (GUIUtility.hotControl == control && m_dragGroup >= 0) { min = m_dragMin; max = m_dragMax; }
            if (evt.type == EventType.Repaint)
                DrawPlot(area, plot, curve, axisIndex, scale, unit, progress, min, max, selection);

            // 空の領域をクリックするとプレビュー位置だけを変更し、曲線には触りません。
            if (evt.type == EventType.MouseDown && evt.button == 0 && plot.Contains(evt.mousePosition))
            {
                int nearest = FindNearest(curve, plot, min, max, evt.mousePosition);
                if (nearest >= 0)
                {
                    selection = nearest;
                    var selectedKey = curve[selection];
                    m_dragOffset = evt.mousePosition - ToPoint(plot, min, max, selectedKey.time, selectedKey.value);
                    m_dragStartX = evt.mousePosition.x;
                    m_dragMin = min;
                    m_dragMax = max;
                    m_draggedTime = false;
                    GUIUtility.hotControl = control;
                    Undo.IncrementCurrentGroup();
                    m_dragGroup = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Motion Curve Key Drag");
                    selectTime?.Invoke(curve[nearest].time);
                }
                else seek?.Invoke(SnapTime((evt.mousePosition.x - plot.x) / plot.width, frameCount, snap));
                evt.Use();
                GUI.changed = true;
            }
            else if (GUIUtility.hotControl == control && m_dragGroup >= 0 && evt.type == EventType.MouseDrag)
            {
                var key = curve[selection];
                Vector2 point = evt.mousePosition - m_dragOffset;
                float time = SnapTime((point.x - plot.x) / plot.width, frameCount, snap);
                float value = Mathf.Lerp(max, min, Mathf.Clamp01((point.y - plot.y) / plot.height));
                if (Mathf.Abs(evt.mousePosition.x - m_dragStartX) >= 2f) m_draggedTime = true;

                // 端点と前後キーの順序を維持します。スナップで重複する場合は元の時刻を保持します。
                if (m_draggedTime && selection > 0 && selection < curve.length - 1 &&
                    time > curve[selection - 1].time + TIME_EPSILON &&
                    time < curve[selection + 1].time - TIME_EPSILON)
                    key.time = time;
                if (MotionCurveAxis.IsFinite(value))
                {
                    key.value = value;
                    var edited = MotionCurveAxis.CloneCurve(curve);
                    int movedIndex = edited.MoveKey(selection, key);
                    if (movedIndex >= 0)
                    {
                        selection = movedIndex;
                        apply?.Invoke(edited);
                        selectTime?.Invoke(key.time);
                    }
                }
                evt.Use();
                GUI.changed = true;
            }
            else if (GUIUtility.hotControl == control && (evt.type == EventType.MouseUp || evt.type == EventType.Ignore))
            {
                GUIUtility.hotControl = 0;
                FinishDrag();
                if (evt.type == EventType.MouseUp) evt.Use();
            }
        }

        /// <summary>ドラッグ時のUndo操作を一つのグループにまとめます。</summary>
        public void FinishDrag()
        {
            // 必要な参照と処理条件を確認します。
            if (m_dragGroup < 0) return;

            // Editorの変更履歴・保存対象を更新します。
            Undo.CollapseUndoOperations(m_dragGroup);
            m_dragGroup = -1;
        }

        /// <summary>フレーム境界に丸めて0〜1へ収めます。端点は必ず選択可能です。</summary>
        /// <param name="normalized">正規化した時間（0〜1）。</param>
        /// <param name="frameCount">アニメーション全体の基準フレーム数。</param>
        /// <param name="snap">フレーム境界へのスナップを適用するか。</param>
        /// <returns>0〜1に収めた正規化時刻（スナップ有効時はフレーム境界）。</returns>
        public static float SnapTime(float normalized, float frameCount, bool snap)
        {
            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(normalized)) return 0f;

            // 以降の処理に必要な値を計算します。
            float progress = Mathf.Clamp01(normalized);

            // 必要な参照と処理条件を確認します。
            if (!snap || progress <= 0f || progress >= 1f ||
                !MotionCurveAxis.IsFinite(frameCount) || frameCount <= 0f) return progress;

            // 処理結果を呼び出し元へ返します。
            return Mathf.Clamp01(Mathf.Round(progress * frameCount) / frameCount);
        }

        /// <summary>時間目盛りを視認可能な間隔に丸めます。</summary>
        /// <param name="scale">全区間に対応する表示単位の時間値。</param>
        /// <param name="frames">フレーム単位の表示か。</param>
        /// <param name="width">目盛りを表示する領域の幅（ピクセル）。</param>
        /// <returns>表示単位における時間目盛り間隔。</returns>
        public static float GetTickStep(float scale, bool frames, float width)
        {
            // 以降の処理に必要な値を計算します。
            float raw = scale / Mathf.Clamp(Mathf.Floor(width / 72f), 2f, 10f);

            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(raw) || raw <= 0f) return 1f;

            // 以降の処理に必要な値を計算します。
            float power = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));

            // 必要な参照と処理条件を確認します。
            if (power <= 0f || !MotionCurveAxis.IsFinite(power)) return raw;

            // 以降の処理に必要な値を計算します。
            float ratio = raw / power;
            float step = power * (ratio <= 1f ? 1f : ratio <= 2f ? 2f : ratio <= 5f ? 5f : 10f);

            // 処理結果を呼び出し元へ返します。
            return frames && scale >= 1f ? Mathf.Max(1f, step) : step;
        }

        /// <summary>時間目盛り、値目盛り、カーブ、キー、再生位置を描画します。</summary>
        /// <param name="area">グラフ全体の描画領域。</param>
        /// <param name="plot">カーブとキーを実際に描画する領域。</param>
        /// <param name="curve">処理対象のAnimationCurve。</param>
        /// <param name="axis">軸番号（XYZまたは6軸のインデックス）。</param>
        /// <param name="scale">全区間に対応する表示単位の時間値。</param>
        /// <param name="unit">時間表示単位のラベル。</param>
        /// <param name="progress">正規化済みの再生進行度（0〜1）。</param>
        /// <param name="min">設定または描画範囲の下限。</param>
        /// <param name="max">設定または描画範囲の上限。</param>
        /// <param name="selection">現在選択されているキー番号。</param>
        private void DrawPlot(Rect area, Rect plot, AnimationCurve curve, int axis, float scale,
            string unit, float progress, float min, float max, int selection)
        {
            bool dark = EditorGUIUtility.isProSkin;
            Color background = dark ? new Color(.115f,.13f,.155f) : new Color(.91f,.93f,.95f);
            Color grid = dark ? new Color(.28f,.31f,.35f) : new Color(.72f,.75f,.78f);
            Color zero = dark ? new Color(.46f,.49f,.53f) : new Color(.49f,.53f,.58f);

            // 現在の設定と操作用コントロールを描画します。
            EditorGUI.DrawRect(plot, background);

            // Y目盛り：推奨範囲と0/1のガイドを含めます。
            for (int i = 0; i <= 4; ++i)
            {
                float value = Mathf.Lerp(min, max, i / 4f);
                float y = ToPoint(plot, min, max, 0f, value).y;
                EditorGUI.DrawRect(new Rect(plot.x, y, plot.width, 1f), grid);
                GUI.Label(new Rect(area.x, y - 8f, LEFT_MARGIN - 3f, 16f), value.ToString("0.##"), EditorStyles.miniLabel);
            }
            for (int value = 0; value <= 1; ++value)
            {
                float y = ToPoint(plot, min, max, 0f, value).y;
                EditorGUI.DrawRect(new Rect(plot.x, y, plot.width, 1f), zero);
            }

            // 時間目盛り：端点を常に表示し、重なる中間ラベルを省きます。
            float step = GetTickStep(scale, unit == "f", plot.width);

            // 必要な参照と処理条件を確認します。
            if (MotionCurveAxis.IsFinite(step) && step > 0f)
            {
                for (int i = 0; i < 64; ++i)
                {
                    float value = i * step;
                    if (value >= scale) break;
                    float x = Mathf.Lerp(plot.x, plot.xMax, value / scale);
                    EditorGUI.DrawRect(new Rect(x, plot.y, 1f, plot.height), grid);
                    if (i == 0 || plot.xMax - x >= 52f)
                        GUI.Label(new Rect(x - 8f, plot.yMax + 2f, 64f, 18f), value.ToString("0.###") + unit, EditorStyles.miniLabel);
                }
            }

            // 現在の設定と操作用コントロールを描画します。
            GUI.Label(new Rect(plot.xMax - 55f, plot.yMax + 2f, 57f, 18f), scale.ToString("0.###") + unit, EditorStyles.miniLabel);

            Color color = EditorUi.AxisColor(axis);

            // 画面上のサンプル点を描画します。キー数が多い場合も全キーを毎回描画しません。
            for (int i = 0; i <= SAMPLE_COUNT; ++i)
            {
                float time = (float)i / SAMPLE_COUNT;
                float value = curve.Evaluate(time);
                if (!MotionCurveAxis.IsFinite(value)) value = 0f;
                m_line[i] = ToPoint(plot, min, max, time, Mathf.Clamp(value, min, max));
            }
            Handles.BeginGUI();
            Color old = Handles.color;
            try
            {
                Handles.color = color;
                Handles.DrawAAPolyLine(2f, m_line);
            }
            finally { Handles.color = old; Handles.EndGUI(); }

            // 以降の処理に必要な値を計算します。
            int stride = Mathf.Max(1, Mathf.CeilToInt(curve.length / (float)MAX_VISIBLE_KEYS));
            for (int i = 0; i < curve.length; i += stride)
                DrawKey(plot, curve[i], min, max, color, i == selection);

            // 現在の設定と操作用コントロールを描画します。
            DrawKey(plot, curve[curve.length - 1], min, max, color, selection == curve.length - 1);
            DrawKey(plot, curve[selection], min, max, color, true);

            // 以降の処理に必要な値を計算します。
            float playhead = Mathf.Lerp(plot.x, plot.xMax, Mathf.Clamp01(progress));

            // 現在の設定と操作用コントロールを描画します。
            EditorGUI.DrawRect(new Rect(playhead, plot.y, 2f, plot.height), EditorUi.Accent(EditorUi.Tone.WARNING));
        }

        /// <summary>有効なキーを選択状態に応じた色で描画します。</summary>
        /// <param name="plot">カーブとキーを実際に描画する領域。</param>
        /// <param name="key">描画するキーフレーム。</param>
        /// <param name="min">設定または描画範囲の下限。</param>
        /// <param name="max">設定または描画範囲の上限。</param>
        /// <param name="color">キーの描画色。</param>
        /// <param name="selected">指定のキーが選択されているか。</param>
        private static void DrawKey(Rect plot, Keyframe key, float min, float max, Color color, bool selected)
        {
            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(key.time) || !MotionCurveAxis.IsFinite(key.value) || key.time < 0f || key.time > 1f) return;

            // 以降の処理に必要な値を計算します。
            Vector2 point = ToPoint(plot, min, max, key.time, Mathf.Clamp(key.value, min, max));
            float size = selected ? 9f : 5f;

            // 現在の設定と操作用コントロールを描画します。
            EditorGUI.DrawRect(new Rect(point.x - size / 2f, point.y - size / 2f, size, size), selected ? Color.white : color);
            if (selected)
                EditorGUI.DrawRect(new Rect(point.x - 2.5f, point.y - 2.5f, 5f, 5f), color);
        }

        /// <summary>カーブの正規化時刻と値をグラフの描画座標に変換します。</summary>
        /// <param name="plot">カーブとキーを実際に描画する領域。</param>
        /// <param name="min">設定または描画範囲の下限。</param>
        /// <param name="max">設定または描画範囲の上限。</param>
        /// <param name="time">選択した正規化再生時刻（0〜1）。</param>
        /// <param name="value">検証・設定対象の値。</param>
        /// <returns>グラフ描画領域内での2次元座標。</returns>
        private static Vector2 ToPoint(Rect plot, float min, float max, float time, float value)
            => new Vector2(Mathf.LerpUnclamped(plot.x, plot.xMax, time),
                Mathf.LerpUnclamped(plot.yMax, plot.y, (value - min) / (max - min)));

        /// <summary>探索対象を時刻近傍に絞り、画面上で最も近いキーを取得します。</summary>
        /// <param name="curve">処理対象のAnimationCurve。</param>
        /// <param name="plot">カーブとキーを実際に描画する領域。</param>
        /// <param name="min">設定または描画範囲の下限。</param>
        /// <param name="max">設定または描画範囲の上限。</param>
        /// <param name="mouse">マウスの描画座標。</param>
        /// <returns>選択範囲内の最寄りキー番号。該当がなければ-1。</returns>
        private static int FindNearest(AnimationCurve curve, Rect plot, float min, float max, Vector2 mouse)
        {
            // 以降の処理に必要な値を計算します。
            float target = (mouse.x - plot.x) / plot.width;
            float radiusTime = KEY_HIT_RADIUS / plot.width;
            int low = 0, high = curve.length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (curve[mid].time < target - radiusTime) low = mid + 1; else high = mid;
            }
            int nearest = -1;
            float best = KEY_HIT_RADIUS * KEY_HIT_RADIUS;
            for (int i = low; i < curve.length && curve[i].time <= target + radiusTime; ++i)
            {
                var key = curve[i];
                Vector2 point = ToPoint(plot, min, max, key.time, key.value);
                float distance = (point - mouse).sqrMagnitude;
                if (distance <= best) { best = distance; nearest = i; }
            }

            // 処理結果を呼び出し元へ返します。
            return nearest;
        }
    }
}
