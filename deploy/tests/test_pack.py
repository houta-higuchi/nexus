import io
import json
import sys
import tarfile
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from pack import oci_layout, inspect_layout


class OciTests(unittest.TestCase):
    def test_oci_digest_platform_and_corrupt_descriptor(self):
        import hashlib
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            export = folder / "docker.tar"
            layer = b"layer bytes"
            config = {"os": "linux", "architecture": "amd64",
                      "rootfs": {"diff_ids": ["sha256:" + hashlib.sha256(layer).hexdigest()]}}
            with tarfile.open(export, "w") as writer:
                for name, data in [("manifest.json", b'[{"Config":"config.json","Layers":["layer.tar"]}]'),
                                   ("config.json", json.dumps(config).encode()), ("layer.tar", layer)]:
                    entry = tarfile.TarInfo(name)
                    entry.size = len(data)
                    writer.addfile(entry, io.BytesIO(data))
            layout = folder / "layout"
            expected = oci_layout(export, layout)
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
