// SwingMovementParameterAssetEditor.cs
// Unity 6.3 / フレーム目盛・再生ヘッド付きの移動カーブ調整
using System;
using UnityEditor;
using UnityEngine;

/// <summary>Clipの時間軸で移動カーブを編集します。</summary>
[CustomEditor(typeof(SwingMovementParameterAsset))]
public sealed class SwingMovementParameterAssetEditor : Editor
{
    private const int GRAPH_SAMPLES = 128;
    private const int GRID_DIVISIONS = 4;
    private const float GRAPH_HEIGHT = 210f;
    private const float KEY_RADIUS = 5f;
    private const float KEY_TIME_GAP = 0.0001f;
    private static readonly string[] TIME_MODES = { "正規化 0～1", "フレーム", "秒" };
    private static readonly string[] CURVE_NAMES = { "角度 / Swing", "半径 / Radius", "姿勢 / Rotation" };
    private static readonly string[] PROPERTY_NAMES = { "m_swingCurve", "m_radiusCurve", "m_rotationCurve" };
    private static readonly Color[] CURVE_COLORS = { new Color(0.25f, 0.8f, 0.95f), new Color(0.45f, 0.85f, 0.45f), new Color(1f, 0.65f, 0.25f) };
    // Inspector単独表示の設定と、選択中のカーブ・キー。
    private int m_timeMode = 1;
    private int m_selectedCurve;
    private int m_selectedKey = -1;
    private int m_dragControl;
    private float m_dragMin;
    private float m_dragMax;

    /// <summary>アセット単独のInspectorを表示します。</summary>
    public override void OnInspectorGUI()
    {
        m_timeMode = GUILayout.Toolbar(m_timeMode, TIME_MODES);
        DrawSettings(m_timeMode, 0f, false, false, null);
        if (GUILayout.Button("軌道・AnimationClip プレビューを開く"))
            SwingMovementEditor.Open((SwingMovementParameterAsset)target);
    }

    /// <summary>プレビューの現在時刻と同じ横軸でカーブを編集します。</summary>
    /// <param name="timeMode">0：正規化、1：フレーム、2：秒。</param>
    /// <param name="progress">Clipの現在の正規化時刻。</param>
    /// <param name="previewing">プレビュー中かどうか。</param>
    /// <param name="seek">グラフをクリックした際のシーク処理。</param>
    /// <returns>true：アセットが変更された。false：変更なし。</returns>
    internal bool DrawForPreview(int timeMode, float progress, bool previewing, Action<float> seek)
    {
        return DrawSettings(timeMode, progress, true, previewing, seek);
    }

    /// <summary>カーブとキーの数値編集を共通表示します。</summary>
    private bool DrawSettings(int timeMode, float progress, bool showPlayhead, bool previewing, Action<float> seek)
    {
        serializedObject.Update();
        SerializedProperty clipProperty = serializedObject.FindProperty("m_animationClip");
        using (new EditorGUI.DisabledScope(previewing))
            EditorGUILayout.PropertyField(clipProperty, new GUIContent("AnimationClip"));
        AnimationClip clip = clipProperty.objectReferenceValue as AnimationClip;
        float duration = clip != null ? clip.length : 0f;
        float frames = clip != null ? duration * clip.frameRate : 0f;
        if (frames <= 0f) timeMode = 0;
        float scale = timeMode == 1 ? frames : timeMode == 2 ? duration : 1f;
        if (scale <= 0f) scale = 1f;
        string unit = timeMode == 1 ? "F" : timeMode == 2 ? "s" : "";
        if (frames > 0f)
            EditorGUILayout.LabelField($"Clip: {duration:0.###} 秒 / {clip.frameRate:0.###} fps / 0～{frames:0.##} F", EditorStyles.miniLabel);
        else EditorGUILayout.HelpBox("Clipを設定するとフレーム・秒表示を利用できます。", MessageType.Info);

        int nextCurve = GUILayout.Toolbar(m_selectedCurve, CURVE_NAMES);
        if (nextCurve != m_selectedCurve) { m_selectedCurve = nextCurve; m_selectedKey = -1; }
        SerializedProperty property = serializedObject.FindProperty(PROPERTY_NAMES[m_selectedCurve]);
        AnimationCurve curve = property.animationCurveValue ?? new AnimationCurve();
        Color color = CURVE_COLORS[m_selectedCurve];
        if (showPlayhead)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"現在: {progress * frames:0.##} / {frames:0.##} F   |   {progress * duration:0.000} s", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"評価値: {curve.Evaluate(progress):0.####}", EditorStyles.miniLabel);
            }
        }
        bool edited = DrawGraph(curve, color, progress, showPlayhead, scale, unit, frames, seek);
        edited |= DrawKeys(curve, progress, scale, unit, frames, showPlayhead);
        // 標準のCurveEditorでは接線・Weighted Tangent等を詳細編集できる。
        EditorGUILayout.LabelField("詳細カーブ編集（接線など）", EditorStyles.miniBoldLabel);
        AnimationCurve display = ConvertTime(curve, scale);
        EditorGUI.BeginChangeCheck();
        AnimationCurve result = EditorGUILayout.CurveField(display, color, new Rect(0f, -0.5f, scale, 2f), GUILayout.Height(38f));
        if (EditorGUI.EndChangeCheck() && result != null)
        {
            curve = ConvertTime(result, 1f / scale);
            edited = true;
        }
        if (edited) property.animationCurveValue = curve;
        bool changed = serializedObject.ApplyModifiedProperties();
        if (!((SwingMovementParameterAsset)target).TryValidate(out string reason))
            EditorGUILayout.HelpBox(reason, MessageType.Warning);
        EditorGUILayout.LabelField("横軸：Clip全体の時間 / 縦軸：進行率。内部保存は0～1。角度のみ負値・1超過が有効です。", EditorStyles.wordWrappedMiniLabel);
        return changed;
    }

    /// <summary>再生ヘッド、目盛、キーを描画し、キーのドラッグまたはシークを処理します。</summary>
    private bool DrawGraph(AnimationCurve curve, Color color, float progress, bool showPlayhead,
        float scale, string unit, float frames, Action<float> seek)
    {
        Rect outer = GUILayoutUtility.GetRect(100f, GRAPH_HEIGHT, GUILayout.ExpandWidth(true));
        Rect graph = new Rect(outer.x + 40f, outer.y + 12f, Mathf.Max(1f, outer.width - 56f), outer.height - 54f);
        float minValue = -0.1f;
        float maxValue = 1.1f;
        for (int i = 0; i <= GRAPH_SAMPLES; i++)
        {
            float value = curve.Evaluate((float)i / GRAPH_SAMPLES);
            if (!float.IsNaN(value) && !float.IsInfinity(value))
            { minValue = Mathf.Min(minValue, value - 0.05f); maxValue = Mathf.Max(maxValue, value + 0.05f); }
        }
        int control = GUIUtility.GetControlID(FocusType.Passive, graph);
        if (GUIUtility.hotControl == control && m_dragControl == control)
        { minValue = m_dragMin; maxValue = m_dragMax; }
        if (Event.current.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(graph, new Color(0.105f, 0.115f, 0.13f));
            Color gridColor = new Color(1f, 1f, 1f, 0.12f);
            GUIStyle tick = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            for (int i = 0; i <= GRID_DIVISIONS; i++)
            {
                float t = (float)i / GRID_DIVISIONS;
                float x = Mathf.Lerp(graph.xMin, graph.xMax, t);
                EditorGUI.DrawRect(new Rect(x, graph.yMin, 1f, graph.height), gridColor);
                GUI.Label(new Rect(x - 25f, graph.yMax + 2f, 50f, 16f), $"{t * scale:0.##}{unit}", tick);
                if (frames > 0f && unit != "F") GUI.Label(new Rect(x - 25f, graph.yMax + 18f, 50f, 16f), $"{t * frames:0.##}F", tick);
            }
            for (int i = 0; i <= GRID_DIVISIONS; i++)
            {
                float value = (float)i / GRID_DIVISIONS;
                float y = ToPoint(graph, 0f, value, minValue, maxValue).y;
                EditorGUI.DrawRect(new Rect(graph.xMin, y, graph.width, 1f), gridColor);
                GUI.Label(new Rect(outer.x, y - 8f, 38f, 16f), value.ToString("0.##"), tick);
            }
            // EditorWindowのGUI座標で線分を描画する。SceneViewの描画状態には依存しない。
            Vector2 previous = ToPoint(graph, 0f, curve.Evaluate(0f), minValue, maxValue);
            for (int i = 1; i <= GRAPH_SAMPLES; i++)
            {
                float t = (float)i / GRAPH_SAMPLES;
                Vector2 current = ToPoint(graph, t, curve.Evaluate(t), minValue, maxValue);
                DrawGraphLine(previous, current, color);
                previous = current;
            }
            if (showPlayhead)
            {
                float x = Mathf.Lerp(graph.xMin, graph.xMax, Mathf.Clamp01(progress));
                EditorGUI.DrawRect(new Rect(x - 1f, graph.yMin, 2f, graph.height), new Color(1f, 0.72f, 0.20f));
            }
            for (int i = 0; i < curve.length; i++)
            {
                Keyframe key = curve[i];
                Vector2 p = ToPoint(graph, key.time, key.value, minValue, maxValue);
                EditorGUI.DrawRect(new Rect(p.x - KEY_RADIUS, p.y - KEY_RADIUS, KEY_RADIUS * 2f, KEY_RADIUS * 2f), i == m_selectedKey ? Color.white : color);
            }
        }
        Event e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0 && graph.Contains(e.mousePosition))
        {
            m_selectedKey = FindKey(curve, graph, e.mousePosition, minValue, maxValue);
            if (m_selectedKey >= 0)
            {
                GUIUtility.hotControl = control;
                m_dragControl = control;
                m_dragMin = minValue;
                m_dragMax = maxValue;
            }
            else if (seek != null)
            {
                float time = Mathf.InverseLerp(graph.xMin, graph.xMax, e.mousePosition.x);
                if (unit == "F" && frames > 0f) time = Mathf.Clamp01(Mathf.Round(time * frames) / frames);
                seek(time);
            }
            e.Use();
        }
        if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag && e.button == 0)
        {
            bool changed = false;
            if (m_selectedKey > 0 && m_selectedKey < curve.length - 1)
            {
                float t = Mathf.InverseLerp(graph.xMin, graph.xMax, e.mousePosition.x);
                float v = Mathf.Lerp(minValue, maxValue, Mathf.InverseLerp(graph.yMax, graph.yMin, e.mousePosition.y));
                changed = MoveSelectedKey(curve, t, v, frames, unit == "F");
            }
            e.Use();
            return changed;
        }
        if (GUIUtility.hotControl == control && e.type == EventType.MouseUp)
        { GUIUtility.hotControl = 0; m_dragControl = 0; e.Use(); }
        return false;
    }

    /// <summary>GUI上に1本の線分を描画し、GUI行列を復元します。</summary>
    private static void DrawGraphLine(Vector2 start, Vector2 end, Color color)
    {
        Vector2 delta = end - start;
        if (delta.sqrMagnitude < 0.000001f) return;
        Matrix4x4 previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, start);
        EditorGUI.DrawRect(new Rect(start.x, start.y - 1f, delta.magnitude, 2f), color);
        GUI.matrix = previous;
    }

    private static Vector2 ToPoint(Rect graph, float time, float value, float min, float max)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
        return new Vector2(Mathf.Lerp(graph.xMin, graph.xMax, time), Mathf.Lerp(graph.yMax, graph.yMin, Mathf.InverseLerp(min, max, value)));
    }

    private static int FindKey(AnimationCurve curve, Rect graph, Vector2 mouse, float min, float max)
    {
        int index = -1;
        float best = KEY_RADIUS * KEY_RADIUS * 4f;
        for (int i = 0; i < curve.length; i++)
        {
            float distance = (ToPoint(graph, curve[i].time, curve[i].value, min, max) - mouse).sqrMagnitude;
            if (distance <= best) { best = distance; index = i; }
        }
        return index;
    }

    /// <summary>選択キーの時刻と値を直接調整します。開始・終了キーは固定します。</summary>
    private bool DrawKeys(AnimationCurve curve, float progress, float scale, string unit, float frames, bool showPlayhead)
    {
        bool changed = false;
        if (curve.length == 0) m_selectedKey = -1;
        else m_selectedKey = Mathf.Clamp(m_selectedKey, -1, curve.length - 1);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("◀ キー") && curve.length > 0) m_selectedKey = Mathf.Max(0, m_selectedKey - 1);
            if (GUILayout.Button("キー ▶") && curve.length > 0) m_selectedKey = Mathf.Min(curve.length - 1, m_selectedKey + 1);
            using (new EditorGUI.DisabledScope(!showPlayhead || progress <= 0f || progress >= 1f))
            {
                if (GUILayout.Button("現在フレームにキー"))
                {
                    float t = frames > 0f ? Mathf.Round(progress * frames) / frames : progress;
                    if (t > 0f && t < 1f)
                    {
                        int index = curve.AddKey(t, curve.Evaluate(t));
                        if (index >= 0) { m_selectedKey = index; changed = true; }
                        else for (int i = 0; i < curve.length; i++) if (Mathf.Abs(curve[i].time - t) < KEY_TIME_GAP) m_selectedKey = i;
                    }
                }
            }
        }
        if (m_selectedKey < 0 || m_selectedKey >= curve.length)
        { EditorGUILayout.LabelField("グラフのキーをクリックして選択。空白クリックで再生位置を移動します。", EditorStyles.wordWrappedMiniLabel); return changed; }
        Keyframe key = curve[m_selectedKey];
        EditorGUILayout.LabelField($"キー {m_selectedKey + 1}/{curve.length}   |   {key.time * frames:0.##} F", EditorStyles.boldLabel);
        bool endpoint = m_selectedKey == 0 || m_selectedKey == curve.length - 1;
        using (new EditorGUI.DisabledScope(endpoint))
        {
            EditorGUI.BeginChangeCheck();
            float time = EditorGUILayout.DelayedFloatField("キー時刻 " + unit, key.time * scale);
            float value = EditorGUILayout.DelayedFloatField("進行率", key.value);
            if (EditorGUI.EndChangeCheck()) changed |= MoveSelectedKey(curve, time / scale, value, frames, unit == "F");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("接線を滑らかに")) { curve.SmoothTangents(m_selectedKey, 0f); changed = true; }
                if (GUILayout.Button("キー削除")) { curve.RemoveKey(m_selectedKey); m_selectedKey = -1; changed = true; }
            }
        }
        if (endpoint) EditorGUILayout.LabelField("端点は(0,0)・(1,1)固定。接線は詳細カーブ編集で調整できます。", EditorStyles.wordWrappedMiniLabel);
        return changed;
    }

    private bool MoveSelectedKey(AnimationCurve curve, float time, float value, float frames, bool snap)
    {
        if (m_selectedKey <= 0 || m_selectedKey >= curve.length - 1 || float.IsNaN(time) || float.IsInfinity(time) || float.IsNaN(value) || float.IsInfinity(value)) return false;
        if (snap && frames > 0f) time = Mathf.Round(time * frames) / frames;
        float min = curve[m_selectedKey - 1].time + KEY_TIME_GAP;
        float max = curve[m_selectedKey + 1].time - KEY_TIME_GAP;
        if (min > max) return false;
        Keyframe key = curve[m_selectedKey];
        key.time = Mathf.Clamp(time, min, max);
        key.value = m_selectedCurve == 0 ? value : Mathf.Clamp01(value);
        int index = curve.MoveKey(m_selectedKey, key);
        if (index < 0) return false;
        m_selectedKey = index;
        return true;
    }

    /// <summary>表示単位と内部時間の変換。接線の傾きも時間倍率に合わせます。</summary>
    private static AnimationCurve ConvertTime(AnimationCurve source, float scale)
    {
        if (source == null) return new AnimationCurve();
        Keyframe[] keys = source.keys;
        for (int i = 0; i < keys.Length; i++)
        {
            Keyframe key = keys[i];
            key.time *= scale;
            key.inTangent /= scale;
            key.outTangent /= scale;
            keys[i] = key;
        }
        return new AnimationCurve(keys) { preWrapMode = source.preWrapMode, postWrapMode = source.postWrapMode };
    }
}
