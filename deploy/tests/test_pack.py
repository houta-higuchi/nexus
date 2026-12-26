import json
import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from pack import assemble, inspect_layout


class OciTests(unittest.TestCase):
    def test_oci_digest_platform_and_corrupt_descriptor(self):
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            base = folder / "base"
            base.mkdir()
            (base / "config.json").write_text(json.dumps({"os": "linux", "architecture": "amd64",
                "config": {}, "history": [], "rootfs": {"diff_ids": []}}))
            publish = folder / "publish"
            publish.mkdir()
            (publish / "host.dll").write_bytes(b"test")
            layout = folder / "layout"
            expected = assemble(base, publish, "host", layout)
            self.assertEqual(expected, inspect_layout(layout, "linux/amd64"))
            with self.assertRaises(ValueError):
                inspect_layout(layout, "linux/arm64")
            (layout / "blobs/sha256" / expected[7:]).write_text("tamper")
            with self.assertRaises(ValueError):
                inspect_layout(layout, "linux/amd64")

    def test_base_must_match_the_pinned_release_before_import(self):
        from pack import base_layout
        with TemporaryDirectory() as temp:
            root = Path(temp)
            (root / "index.json").write_text("{}")
            with self.assertRaisesRegex(ValueError, "基础镜像"):
                base_layout(root, root / "layout")
