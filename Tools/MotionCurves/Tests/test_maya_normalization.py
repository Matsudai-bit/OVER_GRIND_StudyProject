"""Maya不要の正規化、スキーマ生成、保存テスト。"""
from pathlib import Path
import importlib.util
import json
import math
import tempfile
import unittest

SCRIPT = Path(__file__).resolve().parents[1] / "Maya" / "MayaMotionCurveExporter.py"
SPEC = importlib.util.spec_from_file_location("exporter", SCRIPT)
exporter = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(exporter)


class MotionCurveTests(unittest.TestCase):
    def test_signed_progress(self):
        for values in ([10, 15, 20], [20, 15, 10]):
            ys, meta = exporter.normalize_axis(values)
            self.assertEqual(ys, [0, 0.5, 1])
            self.assertEqual(meta["referenceAmount"], values[-1] - values[0])

    def test_excur(self):
        ys, meta = exporter.normalize_axis([100, 130, 80, 100])
        self.assertEqual(meta["mode"], "excursion")
        self.assertEqual(meta["referenceAmount"], 30)
        for y, raw in zip(ys, [100, 130, 80, 100]):
            self.assertAlmostEqual(100 + y * 30, raw)

    def test_constant(self):
        ys, meta = exporter.normalize_axis([4, 4, 4])
        self.assertEqual(meta["mode"], "constant")
        self.assertEqual(ys, [0, 0, 0])

    def test_scale_no_clipping(self):
        values = [0, -30, 50, 10]
        ys, meta = exporter.normalize_axis(values, True)
        self.assertTrue(meta["rangeExceeded"])
        self.assertGreaterEqual(min(ys), -1)
        self.assertLessEqual(max(ys), 2)
        for y, raw in zip(ys, values):
            self.assertAlmostEqual(y * meta["valueDivisor"] * meta["referenceAmount"], raw)

    def test_keep(self):
        ys, meta = exporter.normalize_axis([0, -30, 50, 10], False)
        self.assertEqual(ys, [0, -3, 5, 1])
        self.assertTrue(meta["rangeExceeded"])

    def test_fractional_frames(self):
        frames = exporter.make_sample_times(100.25, 102.5, 1, [101.125, 102.5])
        self.assertEqual(frames, [100.25, 101.125, 101.25, 102.25, 102.5])
        ch = exporter.build_channel("translateX", frames, [0, 2, 3, 5, 6], [101.125])
        self.assertEqual(ch["samples"][0]["time"], 0)
        self.assertEqual(ch["samples"][-1]["time"], 1)

    def test_bad_inputs(self):
        for bad in (math.nan, math.inf, -math.inf):
            with self.assertRaises(ValueError):
                exporter.normalize_axis([0, bad, 1])
        with self.assertRaises(ValueError):
            exporter.make_sample_times(1, 1, 1)
        with self.assertRaises(ValueError):
            exporter.make_sample_times(0, 200000, 1)

    def test_save_exclusive(self):
        with tempfile.TemporaryDirectory() as directory:
            path = str(Path(directory) / "test.json")
            exporter.write_json(path, {"schemaVersion": 1})
            with self.assertRaises(FileExistsError):
                exporter.write_json(path, {"schemaVersion": 2})
            self.assertEqual(json.loads(Path(path).read_text())["schemaVersion"], 1)
            exporter.write_json(path, {"schemaVersion": 2}, overwrite=True)
            self.assertEqual(json.loads(Path(path).read_text())["schemaVersion"], 2)


if __name__ == "__main__":
    unittest.main()
