# -*- coding: utf-8 -*-
r"""Maya transform XYZ curves -> MotionCurve JSON v1.

Maya 2022+ / Python 3. In Maya's Script Editor (Python):
    import sys
    sys.path.insert(0, r"C:\path\to\Maya")
    import MayaMotionCurveExporter as exporter
    exporter.show()

Normalization and JSON construction are also usable without Maya.
"""
import json
import math
import os
import tempfile

SCHEMA_VERSION = 1
RANGE_MIN = -1.0
RANGE_MAX = 2.0
EPSILON = 1e-8
MAX_SAMPLES = 12000
CHANNELS = ("translateX", "translateY", "translateZ", "rotateX", "rotateY", "rotateZ")
WINDOW = "motionCurveExporterWindow"


def _finite(value):
    """Convert a numeric input to a finite float."""
    value = float(value)
    if not math.isfinite(value):
        raise ValueError("NaN / Infinity は出力できません。")
    return value


def normalize_axis(values, scale_to_range=False):
    """Return raw-relative easing samples and normalization metadata.

    PROGRESS: (v - first) / (last - first), including negative displacement.
    EXCURSION: (v - first) / peak absolute displacement when endpoints agree.
    CONSTANT: all values 0; Unity generates a neutral linear progress axis.

    A uniform positive divisor fits the recommended range when requested.
    No sample is clipped. Signed referenceAmount remains in Maya UI units.
    """
    values = [_finite(value) for value in values]
    if len(values) < 2:
        raise ValueError("始点と終点の2サンプル以上が必要です。")

    first, last = values[0], values[-1]
    offsets = [_finite(value - first) for value in values]
    delta = offsets[-1]
    peak = max(abs(value) for value in offsets)
    tolerance = EPSILON * max(1.0, peak)
    if peak <= tolerance:
        mode, amount = "constant", 0.0
        canonical = [0.0] * len(values)
    elif abs(delta) <= tolerance:
        mode, amount = "excursion", peak
        canonical = [_finite(offset / peak) for offset in offsets]
    else:
        mode, amount = "progress", delta
        canonical = [_finite(offset / delta) for offset in offsets]

    low, high = min(canonical), max(canonical)
    exceeds = low < RANGE_MIN - EPSILON or high > RANGE_MAX + EPSILON
    divisor = max(1.0, high / RANGE_MAX, low / RANGE_MIN) if scale_to_range else 1.0
    normalized = [_finite(value / divisor) for value in canonical]
    meta = {
        "mode": mode,
        "sourceStart": first,
        "sourceEnd": last,
        "referenceAmount": amount,
        "canonicalMin": low,
        "canonicalMax": high,
        "rangeExceeded": exceeds,
        "rangePolicy": "scale" if scale_to_range else "keep",
        "valueDivisor": divisor,
    }
    return normalized, meta


def make_sample_times(start_frame, end_frame, step, source_keys=()):
    """Keep the range boundaries, regular samples, and original key times."""
    start_frame, end_frame, step = map(_finite, (start_frame, end_frame, step))
    if end_frame <= start_frame or step <= 0:
        raise ValueError("終了フレーム > 開始フレーム、サンプル間隔 > 0 にしてください。")
    span = end_frame - start_frame
    count = int(math.ceil(span / step))
    if count + 1 > MAX_SAMPLES:
        raise ValueError("サンプル数が多すぎます。範囲またはサンプル間隔を調整してください。")
    frames = [start_frame + index * step for index in range(count)]
    frames.extend((start_frame, end_frame))
    for key in source_keys:
        key = _finite(key)
        if start_frame <= key <= end_frame:
            frames.append(key)
    frames.sort()
    # Float丸めによるほぼ同一のフレームを統合します。端点は厳密に残します。
    merged = []
    tolerance = min(EPSILON, span * EPSILON)
    for frame in frames:
        if not merged or frame - merged[-1] > tolerance:
            merged.append(frame)
    merged[0], merged[-1] = start_frame, end_frame
    if len(merged) < 2 or len(merged) > MAX_SAMPLES:
        raise ValueError("サンプル数が上限を超えています。")
    return merged


def build_channel(attribute, frames, values, source_keys=(), scale_to_range=False):
    """Create a JSON channel, retaining raw values and original key times."""
    if attribute not in CHANNELS or len(frames) != len(values) or len(frames) < 2:
        raise ValueError("チャンネルの属性またはサンプル数が不正です。")
    frames = [_finite(frame) for frame in frames]
    if any(b <= a for a, b in zip(frames, frames[1:])):
        raise ValueError("フレームは昇順かつ重複なしにしてください。")
    normalized, meta = normalize_axis(values, scale_to_range)
    start, end = frames[0], frames[-1]
    samples = [
        {"frame": frame, "time": (frame - start) / (end - start),
         "rawValue": _finite(raw), "value": y}
        for frame, raw, y in zip(frames, values, normalized)
    ]
    # JSON float roundtripでも確実に0/1。
    samples[0]["time"], samples[-1]["time"] = 0.0, 1.0
    return {
        "attribute": attribute,
        "interpolation": "linearSampled",
        "sourceKeyFrames": sorted(set(_finite(key) for key in source_keys)),
        "normalization": meta,
        "samples": samples,
    }


def _maya():
    """Import Maya lazily so math tests run on ordinary Python."""
    import maya.cmds as cmds
    import maya.api.OpenMaya as om
    return cmds, om


def _get_selected_transform():
    cmds, _ = _maya()
    selection = cmds.ls(selection=True, long=True, objectsOnly=True) or []
    nodes = [node for node in dict.fromkeys(selection)
             if cmds.nodeType(node) in ("transform", "joint")]
    if len(nodes) != 1:
        raise ValueError("Object Modeで移動・回転の出力元Transform / Jointを1つ選択してください。")
    return nodes[0]


def export_data(node, start_frame, end_frame, step=1.0, scale_to_range=False):
    """Sample local translate/rotate plugs at time contexts without editing Maya.

    Weighted tangents/layers are represented by sampled values, not exact
    tangent metadata. Sub-frame sampling is recommended for fast motion.
    """
    cmds, om = _maya()
    if not cmds.objExists(node) or cmds.nodeType(node) not in ("transform", "joint"):
        raise ValueError("有効なTransform / Jointを指定してください。")
    start_frame, end_frame, step = map(_finite, (start_frame, end_frame, step))
    if end_frame <= start_frame or step <= 0:
        raise ValueError("終了フレーム > 開始フレーム、サンプル間隔 > 0 が必要です。")

    # MTime/MDistance/MAngleから実際のUI単位変換率を取得します。
    frame_seconds = om.MTime(1.0, om.MTime.uiUnit()).asUnits(om.MTime.kSeconds)
    time_unit = cmds.currentUnit(query=True, time=True)
    if time_unit in ("hour", "min", "sec", "millisec"):
        raise ValueError("MayaのTime単位をフレームベース（film/ntsc/60fps等）へ変更してください。")
    fps = _finite(1.0 / frame_seconds)
    meters = _finite(om.MDistance(1.0, om.MDistance.uiUnit()).asMeters())
    degrees = _finite(om.MAngle(1.0, om.MAngle.uiUnit()).asDegrees())
    if fps <= 0 or meters <= 0 or degrees <= 0:
        raise ValueError("Maya単位変換情報が不正です。")

    keys_by_attribute = {}
    all_keys = []
    for attribute in CHANNELS:
        plug = node + "." + attribute
        keys = cmds.keyframe(plug, query=True, timeChange=True, time=(start_frame, end_frame)) or []
        keys_by_attribute[attribute] = keys
        all_keys.extend(keys)
    frames = make_sample_times(start_frame, end_frame, step, all_keys)

    channels = []
    for attribute in CHANNELS:
        plug = node + "." + attribute
        # currentTimeを変更しないので選択やタイムラインを維持します。
        values = [_finite(cmds.getAttr(plug, time=frame)) for frame in frames]
        channels.append(build_channel(attribute, frames, values, keys_by_attribute[attribute], scale_to_range))

    rotate_orders = ("xyz", "yzx", "zxy", "xzy", "yxz", "zyx")
    return {
        "schemaVersion": SCHEMA_VERSION,
        "kind": "mayaMotionCurve",
        "sourceNode": node,
        "timeUnit": time_unit,
        "linearUnit": cmds.currentUnit(query=True, linear=True),
        "angularUnit": cmds.currentUnit(query=True, angle=True),
        "upAxis": cmds.upAxis(query=True, axis=True),
        "rotateOrder": rotate_orders[int(cmds.getAttr(node + ".rotateOrder"))],
        "metersPerLinearUnit": meters,
        "degreesPerAngularUnit": degrees,
        "frameRate": fps,
        "startFrame": start_frame,
        "endFrame": end_frame,
        "durationSeconds": (end_frame - start_frame) / fps,
        "sampleStepFrames": step,
        "channels": channels,
    }


def write_json(path, data, overwrite=False):
    """Write a UTF-8 JSON file atomically; do not overwrite without permission."""
    path = os.path.abspath(path)
    if os.path.exists(path) and not overwrite:
        raise FileExistsError(path)
    directory = os.path.dirname(path)
    fd, temporary = tempfile.mkstemp(prefix=".motion_curve_", suffix=".tmp", dir=directory)
    try:
        with os.fdopen(fd, "w", encoding="utf-8", newline="\n") as stream:
            json.dump(data, stream, ensure_ascii=False, indent=2, allow_nan=False)
            stream.write("\n")
        if overwrite:
            os.replace(temporary, path)
        else:
            # Exclusive creation prevents overwriting a concurrent export.
            # Same-directory hard link is atomic on supported filesystems.
            try:
                os.link(temporary, path)
            except FileExistsError:
                raise
            except OSError:
                # Filesystems without hard links: exclusive creation, then copy.
                # Remove only files that this operation created if writing fails.
                created = False
                try:
                    with open(temporary, "rb") as source:
                        with open(path, "xb") as destination:
                            created = True
                            destination.write(source.read())
                except Exception:
                    if created:
                        try:
                            os.remove(path)
                        except OSError:
                            pass
                    raise
            os.remove(temporary)
        return path
    finally:
        if os.path.exists(temporary):
            os.remove(temporary)


def show():
    """Open the Maya exporter window."""
    cmds, _ = _maya()
    if cmds.window(WINDOW, exists=True):
        cmds.deleteUI(WINDOW)
    window = cmds.window(WINDOW, title="Motion Curve Exporter | XYZ", widthHeight=(520, 360), sizeable=True)
    cmds.columnLayout(adjustableColumn=True, rowSpacing=7, columnOffset=("both", 10))
    cmds.text(label="移動・回転XYZ → Unity MotionCurve JSON", align="left", font="boldLabelFont")
    cmds.text(label="Transform / Jointを1つ指定します。元のアニメーションは変更しません。", align="left")

    node_field = cmds.textFieldButtonGrp(label="出力元", buttonLabel="選択を使用", text="")
    range_field = cmds.floatFieldGrp(label="範囲（フレーム）", numberOfFields=2,
        value1=cmds.playbackOptions(query=True, minTime=True),
        value2=cmds.playbackOptions(query=True, maxTime=True), precision=3)
    step_field = cmds.floatFieldGrp(label="サンプル間隔", numberOfFields=1, value1=1.0, precision=3)

    def select_node(*_):
        try:
            cmds.textFieldButtonGrp(node_field, edit=True, text=_get_selected_transform())
        except Exception as error:
            cmds.warning(str(error))

    cmds.textFieldButtonGrp(node_field, edit=True, buttonCommand=select_node)

    def playback_range(*_):
        cmds.floatFieldGrp(range_field, edit=True,
            value1=cmds.playbackOptions(query=True, minTime=True),
            value2=cmds.playbackOptions(query=True, maxTime=True))

    def selected_key_range(*_):
        keys = cmds.keyframe(query=True, selected=True, timeChange=True) or []
        if len(keys) < 2 or min(keys) == max(keys):
            cmds.warning("Graph Editorで異なる時刻のキーを2つ以上選択してください。")
            return
        cmds.floatFieldGrp(range_field, edit=True, value1=min(keys), value2=max(keys))

    cmds.rowLayout(numberOfColumns=2, adjustableColumn=1)
    cmds.button(label="タイムスライダー範囲", command=playback_range)
    cmds.button(label="選択キーの範囲", command=selected_key_range)
    cmds.setParent("..")
    policy = cmds.optionMenu(label="Y範囲外")
    cmds.menuItem(label="元形状を保持（範囲外を警告）")
    cmds.menuItem(label="-1～2に均一縮尺（形状保持）")
    cmds.separator(style="in", height=12)
    status = cmds.text(label="待機中", align="left", wordWrap=True)

    def run_export(*_):
        try:
            node = cmds.textFieldButtonGrp(node_field, query=True, text=True).strip() or _get_selected_transform()
            start = cmds.floatFieldGrp(range_field, query=True, value1=True)
            end = cmds.floatFieldGrp(range_field, query=True, value2=True)
            step = cmds.floatFieldGrp(step_field, query=True, value1=True)
            scale = cmds.optionMenu(policy, query=True, select=True) == 2
            selected = cmds.fileDialog2(fileMode=0, caption="MotionCurve JSONを保存", fileFilter="JSON (*.json)")
            if not selected:
                cmds.text(status, edit=True, label="保存をキャンセルしました。")
                return
            path = selected[0]
            if not path.lower().endswith(".json"):
                path += ".json"
            overwrite = False
            if os.path.exists(path):
                overwrite = cmds.confirmDialog(title="上書き確認", message=path + "\n既存JSONを上書きしますか？",
                    button=["上書き", "キャンセル"], defaultButton="キャンセル",
                    cancelButton="キャンセル", dismissString="キャンセル") == "上書き"
                if not overwrite:
                    return
            cmds.text(status, edit=True, label="サンプリング中…")
            cmds.refresh()
            data = export_data(node, start, end, step, scale)
            write_json(path, data, overwrite)
            warnings = [channel["attribute"] for channel in data["channels"]
                        if channel["normalization"]["rangeExceeded"]]
            message = "保存完了: 6軸 / {}サンプル/軸\n{}".format(len(data["channels"][0]["samples"]), path)
            if warnings:
                message += "\n初期正規化で範囲外: " + ", ".join(warnings)
                cmds.warning("MotionCurve: " + message)
            cmds.text(status, edit=True, label=message)
            print(message)
        except Exception as error:
            message = "出力失敗: " + str(error)
            cmds.text(status, edit=True, label=message)
            cmds.warning(message)

    cmds.button(label="JSONを書き出す", height=34, command=run_export)
    cmds.separator(style="in", height=12)
    cmds.frameLayout(label="ヘルプ / 基本手順", collapsable=True, collapse=True)
    cmds.columnLayout(adjustableColumn=True, rowSpacing=5)
    for line in (
        "1. ルートまたはモーション用のTransformを1つ選択。",
        "2. 開始と終了フレームを指定。小刻みな動きは間隔0.25など。",
        "3. 範囲外の扱いを選択してJSON保存。値はクリップしません。",
        "4. UnityのMotion Curve EditorでJSONを読み込んで調整。",
        "ローカルtranslate/rotateを評価します。回転順・軸変換はUnity側で確認。",
        "評価が時刻コンテキストに依存する拘束、ダイナミクス等は事前Bakeを推奨。"
    ):
        cmds.text(label=line, align="left", wordWrap=True)
    cmds.setParent("..")
    cmds.setParent("..")
    cmds.showWindow(window)
    try:
        select_node()
    except Exception:
        pass
    return window


if __name__ == "__main__":
    # Maya内で実行する場合のみUIを開きます。
    show()
