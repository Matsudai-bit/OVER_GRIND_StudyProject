using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

namespace MotionCurves.EditorTools
{
    /// <summary>保存済みMotionCurveAssetの時間、6軸と検証結果を表示します。</summary>
    [CustomEditor(typeof(MotionCurveAsset))]
    public sealed class MotionCurveAssetEditor : Editor
    {
        private bool m_help;
        private int m_unit = 2;
        private readonly AnimationCurve[] m_display = new AnimationCurve[MotionCurveAsset.AXIS_COUNT];
        private readonly AnimationCurve[] m_sourceCurves = new AnimationCurve[MotionCurveAsset.AXIS_COUNT];
        private MotionCurveAsset m_asset;
        private int m_cachedUnit = -1;
        private int m_dirtyCount = -1;
        private bool m_valid;
        private string m_error;
        private readonly string[] m_axisErrors = new string[MotionCurveAsset.AXIS_COUNT];
        private readonly Vector2[] m_ranges = new Vector2[MotionCurveAsset.AXIS_COUNT];

        private void OnEnable() { Undo.undoRedoPerformed += Invalidate; }
        private void OnDisable() { Undo.undoRedoPerformed -= Invalidate; }

        /// <summary>概要と個別軸を確認し、専用の作業コピー編集を開きます。</summary>
        public override void OnInspectorGUI()
        {
            var asset = target as MotionCurveAsset;
            if (asset == null) return;
            EditorUi.Title("Motion Curve Asset", "移動・回転6軸のカーブデータです。編集は専用Editorで行います。");
            int dirtyCount = EditorUtility.GetDirtyCount(asset);
            if (m_asset != asset || m_dirtyCount != dirtyCount || m_cachedUnit != m_unit || SourceChanged(asset))
                Refresh(asset);
            using (EditorUi.Card("アセット情報", Tone.BASIC))
            {
                if (!m_valid) EditorGUILayout.HelpBox(m_error, MessageType.Error);
                else EditorUi.Status("✓ カーブ設定は有効", Tone.SUCCESS);
                EditorGUILayout.LabelField("時間", $"{asset.DurationSeconds:0.###} 秒");
                EditorGUILayout.LabelField("FPS", $"{asset.FrameRate:0.###}");
                EditorGUILayout.LabelField("区間フレーム数", $"{asset.DurationSeconds * asset.FrameRate:0.###} f");
                if (!string.IsNullOrEmpty(asset.SourceLabel)) EditorUi.Note("出力元: " + asset.SourceLabel);
                if (EditorUi.Button("Motion Curve Editorで開く", Tone.REFERENCE, GUILayout.Height(28f)))
                    MotionCurveEditor.OpenAsset(asset);
            }

            m_unit = GUILayout.Toolbar(m_unit, new[] { "正規化", "秒", "フレーム" });
            float scale = m_unit == 2 ? asset.DurationSeconds * asset.FrameRate : m_unit == 1 ? asset.DurationSeconds : 1f;
            string unit = m_unit == 2 ? "f" : m_unit == 1 ? "秒" : "0〜1";
            // Inspectorは読み取り専用。作業コピー保存・Undoで元Assetが更新された場合に再生成します。
            if (m_cachedUnit != m_unit) Refresh(asset);
            using (EditorUi.Card("位置カーブ · m", Tone.REFERENCE))
                for (int index = 0; index < 3; ++index) DrawAxis(asset, index, scale, unit);
            using (EditorUi.Card("回転カーブ · deg", Tone.DETAIL))
                for (int index = 3; index < 6; ++index) DrawAxis(asset, index, scale, unit);

            m_help = EditorGUILayout.Foldout(m_help, "使い方 / 注意事項", true);
            if (m_help) EditorUi.ManualSection("専用Editor", Tone.NEUTRAL,
                "Motion Curve Editorを開くと未保存の作業コピーで編集できます。",
                "移動XYZと回転XYZは基準時間とFPSを共有します。表示単位を変えても保存値は変わりません。",
                "プレビューの目標量はAssetの基準量と別です。元の移動量を再現する場合は基準量を利用してください。");
        }

        private void DrawAxis(MotionCurveAsset asset, int index, float scale, string unit)
        {
            var axis = asset.GetAxis(index);
            string label = "XYZ"[index % 3].ToString();
            if (axis?.Curve == null) { EditorGUILayout.HelpBox(label + "軸 未設定", MessageType.Error); return; }
            EditorGUILayout.LabelField(label + "軸", axis.Mode == MotionCurveAxisMode.PROGRESS ? "進行度" : "往復変位");
            EditorUi.Note($"基準量 {axis.ReferenceAmount:0.###} / キー {axis.Curve.length} 個 / 0〜{scale:0.###}{unit}");
            if (MotionCurveAxis.IsFinite(scale) && scale > 0f)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.CurveField(GUIContent.none, m_display[index], EditorUi.AxisColor(index),
                        new Rect(0f, m_ranges[index].x, scale, m_ranges[index].y - m_ranges[index].x), GUILayout.Height(46f));
            }
            if (!string.IsNullOrEmpty(m_axisErrors[index]))
                EditorGUILayout.HelpBox(m_axisErrors[index], MessageType.Error);
        }

        private void Refresh(MotionCurveAsset asset)
        {
            m_asset = asset;
            m_cachedUnit = m_unit;
            m_dirtyCount = EditorUtility.GetDirtyCount(asset);
            m_valid = asset.TryValidate(out m_error);
            float scale = m_unit == 2 ? asset.DurationSeconds * asset.FrameRate : m_unit == 1 ? asset.DurationSeconds : 1f;
            for (int i = 0; i < m_display.Length; ++i)
            {
                var axis = asset.GetAxis(i);
                m_sourceCurves[i] = axis?.Curve;
                m_display[i] = MotionCurveEditorUtility.ScaleTime(m_sourceCurves[i], scale);
                MotionCurveEditorUtility.GetEstimatedRange(axis?.Curve, out float min, out float max);
                m_ranges[i] = new Vector2(Mathf.Min(-1f, min), Mathf.Max(2f, max));
                string error = "軸未設定";
                if (axis != null) axis.TryValidate(out error);
                m_axisErrors[i] = error;
            }
        }

        private bool SourceChanged(MotionCurveAsset asset)
        {
            for (int i = 0; i < m_sourceCurves.Length; ++i)
                if (!object.ReferenceEquals(m_sourceCurves[i], asset.GetAxis(i)?.Curve)) return true;
            return false;
        }

        private void Invalidate() { m_cachedUnit = -1; Repaint(); }
    }
}
