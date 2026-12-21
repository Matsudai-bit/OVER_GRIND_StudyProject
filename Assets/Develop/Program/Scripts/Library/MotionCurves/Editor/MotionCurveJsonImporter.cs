using System;
using System.Collections.Generic;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>MayaのJSON v1を検証し、未保存のMotionCurveAssetに変換します。</summary>
    public static class MotionCurveJsonImporter
    {
        // 入力として許容する最大キー数。
        private const int MAX_KEYS = 12000;
        // 時刻比較に使用する許容誤差。
        private const float TIME_EPSILON = 0.00001f;
        // JSONの移動・回転チャンネル名。
        private static readonly string[] CHANNEL_NAMES =
        {
            "translateX", "translateY", "translateZ", "rotateX", "rotateY", "rotateZ"
        };

        // JSONの外部契約と同名のDTOフィールドのみm_を使用しません。
        [Serializable]
        private sealed class JsonData
        {
            public int schemaVersion;
            public string kind;
            public string sourceNode;
            public string upAxis;
            public string rotateOrder;
            public double metersPerLinearUnit;
            public double degreesPerAngularUnit;
            public double frameRate;
            public double startFrame;
            public double endFrame;
            public double durationSeconds;
            public JsonChannel[] channels;
        }

        [Serializable]
        private sealed class JsonChannel
        {
            public string attribute;
            public string interpolation;
            public JsonNormalization normalization;
            public JsonSample[] samples;
        }

        [Serializable]
        private sealed class JsonNormalization
        {
            public string mode;
            public double sourceStart;
            public double sourceEnd;
            public double referenceAmount;
            public double valueDivisor;
            public bool rangeExceeded;
        }

        [Serializable]
        private sealed class JsonSample
        {
            public double frame;
            public double time;
            public double rawValue;
            public double value;
        }

        /// <summary>JSONを検証して未保存アセットを作成します。呼び出し元が破棄・保存を担当します。</summary>
        /// <param name="json">JSON文字列。</param>
        /// <param name="translationMapping">Unity移動XYZに対応するMaya軸。</param>
        /// <param name="rotationMapping">Unity回転XYZに対応するMaya軸。</param>
        /// <param name="asset">生成した一時アセット。</param>
        /// <param name="message">警告またはエラー。</param>
        /// <returns>true：変換成功。false：変換失敗。</returns>
        public static bool TryImport(string json, MotionCurveImportAxis[] translationMapping,
            MotionCurveImportAxis[] rotationMapping, out MotionCurveAsset asset, out string message)
        {
            // 失敗時に旧データを誤って返さないよう、出力引数を初期化します。
            asset = null;
            message = string.Empty;
            try
            {
                // 軸対応の重複とJSONスキーマ・基準時間の妥当性を検証します。
                if (!ValidateMapping(translationMapping) || !ValidateMapping(rotationMapping))
                    throw new FormatException("XYZマッピングは同じ元軸を重複指定できません。");
                var data = JsonUtility.FromJson<JsonData>((json ?? string.Empty).TrimStart('\uFEFF'));
                ValidateMetadata(data);

                // 名前の重複や未対応チャンネルを排除し、6軸を識別できる辞書を作成します。
                var channels = new Dictionary<string, JsonChannel>();
                foreach (JsonChannel channel in data.channels)
                {
                    if (channel == null || string.IsNullOrEmpty(channel.attribute) ||
                        Array.IndexOf(CHANNEL_NAMES, channel.attribute) < 0 || channels.ContainsKey(channel.attribute))
                        throw new FormatException("チャンネル名が不正または重複しています。");
                    ValidateChannel(channel, data);
                    channels.Add(channel.attribute, channel);
                }

                // 保存前の作業用Assetに時間情報を設定し、座標系に関する警告を収集します。
                asset = ScriptableObject.CreateInstance<MotionCurveAsset>();
                asset.hideFlags = HideFlags.HideAndDontSave;
                asset.SetTiming((float)data.durationSeconds, (float)data.frameRate);
                asset.SetSourceLabel($"{data.sourceNode} (Maya / {data.startFrame:g}–{data.endFrame:g}f)");
                var warnings = new List<string>();
                if (data.upAxis != "y")
                    warnings.Add("MayaがY-upではありません。軸と符号の設定を確認してください。");
                if (data.rotateOrder != "zxy")
                    warnings.Add("Maya回転順とUnityのEuler回転順が異なります。複合回転はプレビューで確認してください。");

                // 指定された軸対応・符号・単位に従って各チャンネルをUnity用カーブへ変換します。
                for (int index = 0; index < MotionCurveAsset.AXIS_COUNT; ++index)
                {
                    bool rotation = index >= 3;
                    var mapping = rotation ? rotationMapping[index - 3] : translationMapping[index];
                    int sourceIndex = (int)mapping % 3 + (rotation ? 3 : 0);
                    float sign = (int)mapping >= 3 ? -1f : 1f;
                    var channel = channels[CHANNEL_NAMES[sourceIndex]];
                    double units = rotation ? data.degreesPerAngularUnit : data.metersPerLinearUnit;
                    asset.SetAxis(index, ConvertChannel(channel, units * sign));
                    if (channel.normalization.rangeExceeded)
                        warnings.Add(channel.attribute + " は元の正規化でY範囲を超えています（切り捨てなし）。");
                }

                // 変換結果を最終検証し、範囲超過などの警告を返します。
                if (!asset.TryValidate(out string error)) throw new FormatException(error);
                message = warnings.Count == 0 ? "6軸の読み込み完了。" : string.Join("\n", warnings);
                return true;
            }
            catch (Exception exception)
            {
                // 読み込み途中のAssetを破棄し、失敗理由を返します。
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
                asset = null;
                message = "JSON読み込み失敗: " + exception.Message;
                return false;
            }
        }

        /// <summary>単位、時間、スキーマ、チャンネル数を確認します。</summary>
        /// <param name="data">JSONから読み込んだメタデータ。</param>
        private static void ValidateMetadata(JsonData data)
        {
            // 必要な参照と処理条件を確認します。
            if (data == null || data.schemaVersion != 1 || data.kind != "mayaMotionCurve")
                throw new FormatException("mayaMotionCurve / schemaVersion=1 が必要です。");
            if (data.channels == null || data.channels.Length != MotionCurveAsset.AXIS_COUNT)
                throw new FormatException("移動・回転の6チャンネルが必要です。");
            if (!Finite(data.frameRate) || data.frameRate <= 0 || !Finite(data.durationSeconds) ||
                data.durationSeconds <= 0 || !Finite(data.startFrame) || !Finite(data.endFrame) ||
                data.endFrame <= data.startFrame || !Finite(data.metersPerLinearUnit) ||
                data.metersPerLinearUnit <= 0 || !Finite(data.degreesPerAngularUnit) || data.degreesPerAngularUnit <= 0)
                throw new FormatException("時間または単位のメタデータが不正です。");

            // 以降の処理に必要な値を計算します。
            double expected = (data.endFrame - data.startFrame) / data.frameRate;
            if (!Near(expected, data.durationSeconds))
                throw new FormatException("durationSecondsとフレーム範囲/FPSが一致しません。");
        }

        /// <summary>軸のサンプルと正規化情報を確認します。</summary>
        /// <param name="channel">変換・検証対象のMaya軸チャンネル。</param>
        /// <param name="data">チャンネルが所属するJSON全体のデータ。</param>
        private static void ValidateChannel(JsonChannel channel, JsonData data)
        {
            var norm = channel.normalization;

            // 必要な参照と処理条件を確認します。
            if (channel.interpolation != "linearSampled" || norm == null ||
                channel.samples == null || channel.samples.Length < 2 || channel.samples.Length > MAX_KEYS)
                throw new FormatException(channel.attribute + ": サンプルまたは補間形式が不正です。");
            if (norm.mode != "progress" && norm.mode != "excursion" && norm.mode != "constant")
                throw new FormatException(channel.attribute + ": 未対応の正規化モード。");
            if (!Finite(norm.sourceStart) || !Finite(norm.sourceEnd) || !Finite(norm.referenceAmount) ||
                !Finite(norm.valueDivisor) || norm.valueDivisor < 1 ||
                (norm.mode != "constant" && norm.referenceAmount == 0))
                throw new FormatException(channel.attribute + ": 正規化情報が不正です。");

            // 以降の処理に必要な値を計算します。
            double frameSpan = data.endFrame - data.startFrame;
            float previousTime = -1f;
            double peak = 0.0;
            foreach (var sample in channel.samples)
            {
                if (sample == null || !Finite(sample.frame) || !Finite(sample.time) ||
                    !Finite(sample.rawValue) || !Finite(sample.value) ||
                    sample.time < 0 || sample.time > 1 || (float)sample.time <= previousTime ||
                    !MotionCurveAxis.IsFinite((float)sample.value) ||
                    !Near((sample.frame - data.startFrame) / frameSpan, sample.time))
                    throw new FormatException(channel.attribute + ": サンプル時刻・数値が不正です。");

                double offset = sample.rawValue - norm.sourceStart;
                if (!Finite(offset))
                    throw new FormatException(channel.attribute + ": 変位が不正です。");
                peak = Math.Max(peak, Math.Abs(offset));
                double expectedValue = norm.mode == "constant" ? 0 :
                    offset / norm.referenceAmount / norm.valueDivisor;
                if (!Near(sample.value, expectedValue))
                    throw new FormatException(channel.attribute + ": rawValueと正規化値が一致しません。");
                previousTime = (float)sample.time;
            }

            var first = channel.samples[0];
            var last = channel.samples[channel.samples.Length - 1];
            if (first.time != 0 || last.time != 1 ||
                !Near(first.rawValue, norm.sourceStart) || !Near(last.rawValue, norm.sourceEnd))
                throw new FormatException(channel.attribute + ": 始端/終端が不正です。");

            double delta = norm.sourceEnd - norm.sourceStart;
            double tolerance = 1e-8 * Math.Max(1.0, peak);

            // 必要な参照と処理条件を確認します。
            if ((norm.mode == "progress" && (Math.Abs(delta) <= tolerance || !Near(delta, norm.referenceAmount))) ||
                (norm.mode == "excursion" && (Math.Abs(delta) > tolerance || peak <= tolerance || !Near(peak, norm.referenceAmount))) ||
                (norm.mode == "constant" && (peak > tolerance || norm.referenceAmount != 0)))
                throw new FormatException(channel.attribute + ": 正規化モードと変位が一致しません。");
        }

        /// <summary>単位と符号を反映し、サンプル間の線形補間を保持します。</summary>
        /// <param name="channel">変換・検証対象のMaya軸チャンネル。</param>
        /// <param name="scale">単位・軸の符号を含めた変換倍率。</param>
        /// <returns>Unityの単位と軸の符号を反映した軸カーブ。</returns>
        private static MotionCurveAxis ConvertChannel(JsonChannel channel, double scale)
        {
            var norm = channel.normalization;
            if (norm.mode == "constant")
                return new MotionCurveAxis(AnimationCurve.Linear(0f, 0f, 1f, 1f), MotionCurveAxisMode.PROGRESS, 0f);

            int count = channel.samples.Length;
            var keys = new Keyframe[count];
            for (int index = 0; index < count; ++index)
            {
                float time = (float)channel.samples[index].time;
                float value = (float)channel.samples[index].value;
                float inSlope = index == 0 ? Slope(channel, 0, 1) : Slope(channel, index - 1, index);
                float outSlope = index == count - 1 ? inSlope : Slope(channel, index, index + 1);
                keys[index] = new Keyframe(time, value, inSlope, outSlope);
            }

            var mode = norm.mode == "progress" ? MotionCurveAxisMode.PROGRESS : MotionCurveAxisMode.EXCURSION;

            // 進行度は端点差で再正規化される。往復型は振幅に縮尺を戻します。
            double reference = norm.referenceAmount * scale *
                (mode == MotionCurveAxisMode.EXCURSION ? norm.valueDivisor : 1.0);

            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite((float)reference))
                throw new FormatException(channel.attribute + ": 変位量がUnityの数値範囲外です。");

            // 極端な縮尺でendpoint spanがfloatの有効範囲を下回る場合は拒否。
            var result = new MotionCurveAxis(new AnimationCurve(keys), mode, (float)reference);
            if (!result.TryValidate(out string error))
                throw new FormatException(channel.attribute + ": " + error);

            // 処理結果を呼び出し元へ返します。
            return result;
        }

        /// <summary>隣接するサンプルの値と時刻から線形接線を計算します。</summary>
        /// <param name="channel">変換・検証対象のMaya軸チャンネル。</param>
        /// <param name="first">傾き計算に用いる先頭サンプルの番号。</param>
        /// <param name="second">傾き計算に用いる後方サンプルの番号。</param>
        /// <returns>2サンプル間の値の傾き。</returns>
        private static float Slope(JsonChannel channel, int first, int second)
        {
            // Unityのfloat時間で線形となるよう、変換後の値で接線を計算します。
            float dt = (float)channel.samples[second].time - (float)channel.samples[first].time;
            float dy = (float)channel.samples[second].value - (float)channel.samples[first].value;
            float slope = dy / dt;

            // 必要な参照と処理条件を確認します。
            if (!MotionCurveAxis.IsFinite(slope))
                throw new FormatException(channel.attribute + ": 接線が数値範囲外です。");

            // 処理結果を呼び出し元へ返します。
            return slope;
        }

        /// <summary>インポートの軸対応が有効で重複していないか確認します。</summary>
        /// <param name="mapping">Unity各軸に対応するMaya軸と符号の設定。</param>
        /// <returns>true：3軸の対応が有効で重複がありません。false：対応が不正です。</returns>
        private static bool ValidateMapping(MotionCurveImportAxis[] mapping)
        {
            // 必要な参照と処理条件を確認します。
            if (mapping == null || mapping.Length != 3) return false;
            var used = new HashSet<int>();
            foreach (var axis in mapping)
            {
                int index = (int)axis;
                if (index < 0 || index > 5 || !used.Add(index % 3)) return false;
            }

            // 処理結果を呼び出し元へ返します。
            return true;
        }

        /// <summary>数値がNaN・無限大でないことを確認します。</summary>
        /// <param name="value">検証・設定対象の値。</param>
        /// <returns>true：有限値です。false：NaNまたは無限大です。</returns>
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        /// <summary>2つの有限値が相対許容誤差内にあるか判定します。</summary>
        /// <param name="a">比較する1つ目の値。</param>
        /// <param name="b">比較する2つ目の値。</param>
        /// <returns>true：2値が相対許容誤差内です。false：誤差外または非有限値です。</returns>
        private static bool Near(double a, double b) => Finite(a) && Finite(b) &&
            Math.Abs(a - b) <= TIME_EPSILON * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
    }
}
