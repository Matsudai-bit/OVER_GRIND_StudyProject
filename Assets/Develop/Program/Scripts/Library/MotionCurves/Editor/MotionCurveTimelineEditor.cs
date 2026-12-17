using System;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>フレーム/秒の目盛りを持つインラインカーブとキードラッグ操作を提供します。</summary>
    public sealed class MotionCurveTimelineEditor
    {
        private const int SAMPLE_COUNT = 160;
        private const int MAX_VISIBLE_KEYS = 450;
        private const float LEFT_MARGIN = 46f;
        private const float RIGHT_MARGIN = 12f;
        private const float TOP_MARGIN = 14f;
        private const float BOTTOM_MARGIN = 24f;
        private const float KEY_HIT_RADIUS = 7f;
        private const float TIME_EPSILON = 0.000001f;
        private int m_dragGroup = -1;
        private Vector2 m_dragOffset;
        private float m_dragStartX;
        private float m_dragMin;
        private float m_dragMax;
        private bool m_draggedTime;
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
            if (axis?.Curve == null || area.width < LEFT_MARGIN + RIGHT_MARGIN + 40f || area.height < 80f)
                return;
            var curve = axis.Curve;
            if (curve.length == 0 || !MotionCurveAxis.IsFinite(scale) || scale <= 0f) return;
            Rect plot = new Rect(area.x + LEFT_MARGIN, area.y + TOP_MARGIN,
                area.width - LEFT_MARGIN - RIGHT_MARGIN, area.height - TOP_MARGIN - BOTTOM_MARGIN);
            min = Mathf.Min(-1f, min);
            max = Mathf.Max(2f, max);
            float span = max - min;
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
            if (m_dragGroup < 0) return;
            Undo.CollapseUndoOperations(m_dragGroup);
            m_dragGroup = -1;
        }

        /// <summary>フレーム境界に丸めて0〜1へ収めます。端点は必ず選択可能です。</summary>
        public static float SnapTime(float normalized, float frameCount, bool snap)
        {
            if (!MotionCurveAxis.IsFinite(normalized)) return 0f;
            float progress = Mathf.Clamp01(normalized);
            if (!snap || progress <= 0f || progress >= 1f ||
                !MotionCurveAxis.IsFinite(frameCount) || frameCount <= 0f) return progress;
            return Mathf.Clamp01(Mathf.Round(progress * frameCount) / frameCount);
        }

        /// <summary>時間目盛りを視認可能な間隔に丸めます。</summary>
        public static float GetTickStep(float scale, bool frames, float width)
        {
            float raw = scale / Mathf.Clamp(Mathf.Floor(width / 72f), 2f, 10f);
            if (!MotionCurveAxis.IsFinite(raw) || raw <= 0f) return 1f;
            float power = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            if (power <= 0f || !MotionCurveAxis.IsFinite(power)) return raw;
            float ratio = raw / power;
            float step = power * (ratio <= 1f ? 1f : ratio <= 2f ? 2f : ratio <= 5f ? 5f : 10f);
            return frames && scale >= 1f ? Mathf.Max(1f, step) : step;
        }

        private void DrawPlot(Rect area, Rect plot, AnimationCurve curve, int axis, float scale,
            string unit, float progress, float min, float max, int selection)
        {
            bool dark = EditorGUIUtility.isProSkin;
            Color background = dark ? new Color(.115f,.13f,.155f) : new Color(.91f,.93f,.95f);
            Color grid = dark ? new Color(.28f,.31f,.35f) : new Color(.72f,.75f,.78f);
            Color zero = dark ? new Color(.46f,.49f,.53f) : new Color(.49f,.53f,.58f);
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
            int stride = Mathf.Max(1, Mathf.CeilToInt(curve.length / (float)MAX_VISIBLE_KEYS));
            for (int i = 0; i < curve.length; i += stride)
                DrawKey(plot, curve[i], min, max, color, i == selection);
            DrawKey(plot, curve[curve.length - 1], min, max, color, selection == curve.length - 1);
            DrawKey(plot, curve[selection], min, max, color, true);
            float playhead = Mathf.Lerp(plot.x, plot.xMax, Mathf.Clamp01(progress));
            EditorGUI.DrawRect(new Rect(playhead, plot.y, 2f, plot.height), EditorUi.Accent(EditorUi.Tone.WARNING));
        }

        private static void DrawKey(Rect plot, Keyframe key, float min, float max, Color color, bool selected)
        {
            if (!MotionCurveAxis.IsFinite(key.time) || !MotionCurveAxis.IsFinite(key.value) || key.time < 0f || key.time > 1f) return;
            Vector2 point = ToPoint(plot, min, max, key.time, Mathf.Clamp(key.value, min, max));
            float size = selected ? 9f : 5f;
            EditorGUI.DrawRect(new Rect(point.x - size / 2f, point.y - size / 2f, size, size), selected ? Color.white : color);
            if (selected)
                EditorGUI.DrawRect(new Rect(point.x - 2.5f, point.y - 2.5f, 5f, 5f), color);
        }

        private static Vector2 ToPoint(Rect plot, float min, float max, float time, float value)
            => new Vector2(Mathf.LerpUnclamped(plot.x, plot.xMax, time),
                Mathf.LerpUnclamped(plot.yMax, plot.y, (value - min) / (max - min)));

        /// <summary>探索対象を時刻近傍に絞り、画面上で最も近いキーを取得します。</summary>
        private static int FindNearest(AnimationCurve curve, Rect plot, float min, float max, Vector2 mouse)
        {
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
            return nearest;
        }
    }
}
