using System;
using System.Text;
using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>シーンを変更せず、MotionCurveの基本ロジックを検証します。</summary>
    public static class MotionCurveCheckEditor
    {
        // Editorでのメニュー登録先。
        private const string MENU = "Tools/Animation/Motion Curve Checks";

        /// <summary>移動・回転、往復変位、時間変換、完了と中断、JSON検証を実行します。</summary>
        [MenuItem(MENU)]
        public static void Run()
        {
            EditorCheckReportEditor.Open("Motion Curve Checks", CollectChecks);
        }

        /// <summary>各検証を個別に実行し、失敗時も他の項目を確認します。</summary>
        /// <returns>各チェックの成功・失敗と詳細をまとめた一覧。</returns>
        private static List<EditorCheckReportEditor.Result> CollectChecks()
        {
            var results = new List<EditorCheckReportEditor.Result>();
            var asset = ScriptableObject.CreateInstance<MotionCurveAsset>();
            try
            {
                EditorCheckReportEditor.Check(results, "6軸姿勢評価", () => CheckEvaluation(asset));
                EditorCheckReportEditor.Check(results, "往復変位・均一縮尺", () => CheckExcursion(asset));
                EditorCheckReportEditor.Check(results, "フレーム / 秒の接線・形状変換", CheckCurveEdit);
                EditorCheckReportEditor.Check(results, "フレームスナップ・目盛り", CheckTimeline);
                EditorCheckReportEditor.Check(results, "再生終了・割り込み", () => CheckPlayback(asset));
                EditorCheckReportEditor.Check(results, "Maya JSON読込・単位変換", CheckImport);
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }

            // 処理結果を呼び出し元へ返します。
            return results;
        }

        /// <summary>端点、フレーム丸め、短い区間のグラフ目盛りを確認します。</summary>
        private static void CheckTimeline()
        {
            Require(Mathf.Abs(MotionCurveTimelineEditor.SnapTime(0.26f, 10f, true) - 0.3f) < 0.0001f, "フレーム丸め");
            Require(Mathf.Abs(MotionCurveTimelineEditor.SnapTime(0.26f, 10f, false) - 0.26f) < 0.0001f, "サブフレーム保持");
            Require(MotionCurveTimelineEditor.SnapTime(1f, 10.5f, true) == 1f, "非整数の最終フレーム");
            Require(MotionCurveTimelineEditor.GetTickStep(120f, true, 400f) >= 1f, "フレーム目盛り");
            Require(MotionCurveTimelineEditor.GetTickStep(0.2f, false, 400f) > 0f, "秒目盛り");
        }

        /// <summary>位置・回転の開始姿勢基準の評価と端点を検証します。</summary>
        /// <param name="asset">評価・表示対象のMotionCurveアセット。</param>
        private static void CheckEvaluation(MotionCurveAsset asset)
        {
            // 以降の処理に必要な値を計算します。
            var start = new Pose(new Vector3(5f, 0f, 2f), Quaternion.Euler(0f, 90f, 0f));
            Vector3 localTarget = new Vector3(0f, 0f, -4f);
            Vector3 localEuler = new Vector3(0f, 40f, 0f);
            var first = MotionCurveEvaluator.Evaluate(asset, start, localTarget, localEuler, Vector3.one, Vector3.one, 0f);
            var middle = MotionCurveEvaluator.Evaluate(asset, start, localTarget, localEuler, Vector3.one, Vector3.one, 0.5f);
            var last = MotionCurveEvaluator.Evaluate(asset, start, localTarget, localEuler, Vector3.one, Vector3.one, 1f);
            Require(Vector3.Distance(first.position, start.position) < 0.001f, "開始位置");
            Require(Vector3.Distance(middle.position, start.position + start.rotation * localTarget * 0.5f) < 0.001f, "中間位置");
            Require(Vector3.Distance(last.position, start.position + start.rotation * localTarget) < 0.001f, "終端位置");
            Require(Quaternion.Angle(last.rotation, start.rotation * Quaternion.Euler(localEuler)) < 0.01f, "終端回転");
        }

        /// <summary>往復変位カーブの中間変位と終端の独立性を検証します。</summary>
        /// <param name="asset">評価・表示対象のMotionCurveアセット。</param>
        private static void CheckExcursion(MotionCurveAsset asset)
        {
            var curve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));
            var excursion = new MotionCurveAxis(curve, MotionCurveAxisMode.EXCURSION, 2f);
            asset.SetAxis(1, excursion);
            Require(Mathf.Abs(excursion.Evaluate(0.5f, 0f) - 2f) < 0.0001f, "同じ始点・終点の途中変位");
            Require(Mathf.Abs(excursion.Evaluate(1f, 3f) - 3f) < 0.0001f, "往復型の終端保証");

            var overshoot = new MotionCurveAxis(new AnimationCurve(new Keyframe(0f, 0f),
                new Keyframe(0.5f, 5f), new Keyframe(1f, 1f)), MotionCurveAxisMode.PROGRESS, -7f);
            var fitted = MotionCurveEditorUtility.FitRecommendedRange(overshoot, out float divisor);
            Require(divisor > 1f, "範囲外の均一縮尺");
            for (int index = 0; index <= 20; ++index)
            {
                float time = index / 20f;
                Require(Mathf.Abs(overshoot.Evaluate(time, 8f) - fitted.Evaluate(time, 8f)) < 0.002f,
                    "進行度の形状保持");
            }
        }

        /// <summary>編集単位の変換と端点補正による曲線の保持を検証します。</summary>
        private static void CheckCurveEdit()
        {
            var curve = new AnimationCurve(new Keyframe(0f, 0f, 3f, 3f),
                new Keyframe(0.3f, 0.7f, 0.5f, 0.5f), new Keyframe(1f, 1f, 0f, 0f));
            var frames = MotionCurveEditorUtility.ScaleTime(curve, 120f);
            var seconds = MotionCurveEditorUtility.ScaleTime(curve, 2f);
            for (int index = 0; index <= 20; ++index)
            {
                float time = index / 20f;
                Require(Mathf.Abs(curve.Evaluate(time) - frames.Evaluate(time * 120f)) < 0.0001f,
                    "フレーム時間変換");
                Require(Mathf.Abs(curve.Evaluate(time) - seconds.Evaluate(time * 2f)) < 0.0001f,
                    "秒時間変換");
            }
        }

        /// <summary>再生区間の時間更新・物理提出・割り込みを検証します。</summary>
        /// <param name="asset">評価・表示対象のMotionCurveアセット。</param>
        private static void CheckPlayback(MotionCurveAsset asset)
        {
            var playback = new MotionCurvePlayback();

            // 以降の処理に必要な値を計算します。
            var start = new Pose(Vector3.zero, Quaternion.identity);
            Require(playback.TryStart(asset, start, Vector3.forward * 4f, new Vector3(0f, 40f, 0f),
                2f, 3f, Vector3.one, Vector3.one, out _), "再生開始");
            Require(playback.SampleNormalizedTime(1.9f) == MotionCurvePlaybackStatus.WAITING, "区間開始待ち");
            Require(playback.SampleNormalizedTime(2.5f) == MotionCurvePlaybackStatus.RUNNING, "Loop途中");
            Require(playback.TryGetPendingPose(out var middle) && Mathf.Abs(middle.position.z - 2f) < 0.0001f,
                "Loop途中の姿勢");
            playback.MarkPoseSubmitted();
            Require(!playback.IsEndPoseSubmitted, "途中終了しない");
            Require(playback.SampleNormalizedTime(3.1f) == MotionCurvePlaybackStatus.END_SAMPLED, "時間飛び越し終端");
            Require(playback.TryGetPendingPose(out var end) && Mathf.Abs(end.position.z - 4f) < 0.0001f,
                "終端姿勢");
            playback.MarkPoseSubmitted();
            Require(playback.IsEndPoseSubmitted, "物理提出完了");
            Require(playback.TryStart(asset, start, Vector3.forward, Vector3.zero, 0f, 1f,
                Vector3.one, Vector3.one, out _), "再利用");
            playback.SampleNormalizedTime(0.4f);
            playback.Cancel();
            Require(!playback.TryGetPendingPose(out _) && !playback.IsEndPoseSubmitted, "割り込みで終端へ移動しない");
        }

        /// <summary>Maya JSONの取り込みと不正入力の拒否を検証します。</summary>
        private static void CheckImport()
        {
            var json = new StringBuilder("{\"schemaVersion\":1,\"kind\":\"mayaMotionCurve\",\"sourceNode\":\"root\",\"upAxis\":\"y\",\"rotateOrder\":\"zxy\",\"metersPerLinearUnit\":0.01,\"degreesPerAngularUnit\":1,\"frameRate\":60,\"startFrame\":1,\"endFrame\":61,\"durationSeconds\":1,\"channels\":[");
            string[] names = { "translateX", "translateY", "translateZ", "rotateX", "rotateY", "rotateZ" };
            for (int index = 0; index < names.Length; ++index)
            {
                if (index != 0) json.Append(",");
                json.Append("{\"attribute\":\"").Append(names[index]).Append("\",\"interpolation\":\"linearSampled\",")
                    .Append("\"normalization\":{\"mode\":\"progress\",\"sourceStart\":0,\"sourceEnd\":100,\"referenceAmount\":100,\"valueDivisor\":1},")
                    .Append("\"samples\":[{\"frame\":1,\"time\":0,\"rawValue\":0,\"value\":0},{\"frame\":61,\"time\":1,\"rawValue\":100,\"value\":1}]}");
            }
            json.Append("]}");
            var map = new[] { MotionCurveImportAxis.X, MotionCurveImportAxis.Y, MotionCurveImportAxis.NEGATIVE_Z };
            bool imported = MotionCurveJsonImporter.TryImport(json.ToString(), map, map, out var asset, out string message);
            Require(imported, "JSONインポート: " + message);
            try
            {
                Require(Vector3.Distance(asset.ReferenceTranslation, new Vector3(1f, 1f, -1f)) < 0.0001f, "cm→m / 符号変換");
                Require(Vector3.Distance(asset.ReferenceEuler, new Vector3(100f, 100f, -100f)) < 0.0001f, "回転度 / 符号変換");
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
            Require(!MotionCurveJsonImporter.TryImport("{}", map, map, out _, out _), "不正JSONの拒否");
        }

        /// <summary>検証条件が満たされない場合に例外を送出します。</summary>
        /// <param name="valid">検証が成功したか。</param>
        /// <param name="message">表示・記録するメッセージ。</param>
        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException("[MotionCurve Check] " + message);
        }
    }
}
