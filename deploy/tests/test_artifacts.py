import io
import json
import subprocess
import sys
import tarfile
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'deploy'))
from artifacts import archive_site, unpack_site, digest, stage, sign, collectable, manifest
from impact import COMPONENTS
from inventory.projects import SITES
from pack import assemble


class ArtifactTests(unittest.TestCase):
    def test_static_archive_no_escape_or_links(self):
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            dist = folder / "dist"
            dist.mkdir()
            (dist / "index.html").write_text("site")
            archive = folder / "site.tar"
            archive_site(dist, archive)
            unpack_site(archive, folder / "next")
            self.assertEqual("site", (folder / "next/index.html").read_text())
            for name, kind in [("../outside", tarfile.REGTYPE), ("/outside", tarfile.REGTYPE),
                               ("link", tarfile.SYMTYPE), ("link", tarfile.LNKTYPE)]:
                with tarfile.open(archive, "w") as tf:
                    meta = tarfile.TarInfo(name)
                    meta.type = kind
                    meta.linkname = "../outside"
                    tf.addfile(meta, io.BytesIO())
                with self.assertRaises(ValueError):
                    unpack_site(archive, folder / "new")
                self.assertFalse((folder / "outside").exists())

    def test_retention_uses_all_live_roots(self):
        history = [{"id": str(i), "success": i != 7, "digests": [str(i), "shared"]} for i in range(10)]
        self.assertEqual({"1", "2"}, collectable(history, {"0", "3", "7"}))

    def test_signed_transfer_rejects_tampering_and_preserves_old(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            private, public = root / "key", root / "public"
            subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", private], check=True)
            subprocess.run(["openssl", "pkey", "-in", private, "-pubout", "-out", public], check=True)
            incoming = root / "offline"
            incoming.mkdir()
            source = "a" * 40
            desc = {}
            base = root / "base"
            base.mkdir()
            (base / "config.json").write_text(json.dumps({"os": "linux", "architecture": "amd64",
                "config": {}, "history": [], "rootfs": {"diff_ids": []}}))
            for name in COMPONENTS:
                blob = incoming / name
                publish = root / name
                publish.mkdir()
                if name in SITES:
                    (publish / "index.html").write_text(name)
                    archive_site(publish, blob)
                    sha = digest(blob)
                    size = blob.stat().st_size
                else:
                    (publish / (name + ".dll")).write_text(name)
                    sha = assemble(base, publish, name, blob)
                    size = (blob / "blobs/sha256" / sha[7:]).stat().st_size
                blob.rename(incoming / sha[7:])
                desc[name] = {"digest": sha, "size": size, "source": source,
                              "build": "test-1", "platform": "linux/amd64"}
            value = manifest(source, "r1", None, desc, {"ok": True, "source": source},
                             {"config": "c1", "inventory": "v1", "keyRefs": ["cloud-dev/iam-api/v1"],
                              "migrations": {}, "compatibility": {}})
            sign(value, private, incoming)
            dest = root / "target"
            dest.mkdir()
            active = dest / "active"
            active.write_text("old")
            result = stage(incoming, public, dest, "linux/amd64")
            self.assertEqual(value, result)
            self.assertEqual(value, stage(incoming, public, dest, "linux/amd64"))
            with self.assertRaises(ValueError):
                stage(incoming, public, dest, "linux/arm64")
            image = incoming / desc["Nexus.WebGateway"]["digest"][7:]
            index = image / "index.json"
            original = index.read_bytes()
            index.write_text('{"schemaVersion":2,"manifests":[]}')
            with self.assertRaises(ValueError):
                stage(incoming, public, root / "corrupt", "linux/amd64")
            index.write_bytes(original)
            (incoming / desc["sso"]["digest"][7:]).write_bytes(b"bad")
            with self.assertRaises(ValueError):
                stage(incoming, public, root / "other", "linux/amd64")
            (incoming / "manifest.json").write_text(json.dumps({**value, "releaseId": "r2"}))
            with self.assertRaises(ValueError):
                stage(incoming, public, dest, "linux/amd64")
            self.assertEqual("old", active.read_text())
