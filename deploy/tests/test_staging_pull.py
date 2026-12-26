import hashlib
import io
import sys
import unittest
import zipfile
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from staging_pull import download, unpack, endpoint


class PullTests(unittest.TestCase):
    def test_only_https_blob_locations_without_userinfo_ports_or_fragments(self):
        self.assertEqual(endpoint("https://abc.blob.core.windows.net/pkg?x=1"),
                         ("abc.blob.core.windows.net", "/pkg?x=1"))
        for bad in ["http://abc.blob.core.windows.net/a", "https://127.0.0.1/a",
                    "https://abc.blob.core.windows.net@evil.test/a", "https://abc.blob.core.windows.net.evil.test/a",
                    "https://abc.blob.core.windows.net:8443/a", "https://abc.blob.core.windows.net/a#b"]:
            with self.assertRaises(ValueError):
                endpoint(bad)

    def test_exact_ranges_and_archive_digest(self):
        data = bytes(range(253)) * 10
        digest = hashlib.sha256(data).hexdigest()
        def read(host, path, start, end, size, output):
            self.assertEqual(size, len(data))
            output.seek(start)
            output.write(data[start:end + 1])
        with TemporaryDirectory() as tmp, patch("staging_pull.read_range", side_effect=read):
            file = Path(tmp) / "data"
            download(file, "https://abc.blob.core.windows.net/pkg", len(data), digest, workers=7)
            self.assertEqual(file.read_bytes(), data)
            file.unlink()
            with self.assertRaises(ValueError):
                download(file, "https://abc.blob.core.windows.net/pkg", len(data), "0" * 64, workers=7)

    def test_only_original_named_delivery_and_matching_commit(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            archive = root / "data"
            with zipfile.ZipFile(archive, "w") as bundle:
                bundle.writestr("delivery.tar.gz", b"test")
                bundle.writestr("commit", "a" * 40 + "\n")
                bundle.writestr("built.json", "{}")
                bundle.writestr("SHA256SUMS", "")
            for sha, size in [("b" * 40, 4), ("a" * 40, 5)]:
                with self.assertRaises(ValueError):
                    unpack(archive, root / "payload", sha, size)
            unpack(archive, root / "payload", "a" * 40, 4)
            self.assertEqual((root / "payload").read_bytes(), b"test")

    def test_proof_covers_both_delivery_and_temporary_url(self):
        import base64
        import subprocess
        from staging import pull_request
        with TemporaryDirectory() as tmp:
            key, pub = Path(tmp)/"key", Path(tmp)/"pub"
            subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", key], check=True)
            subprocess.run(["openssl", "pkey", "-in", key, "-pubout", "-out", pub], check=True)
            header, location = b"commit package signature\n", b"zip digest https://a.example/test\n"
            message = Path(tmp) / "payload"
            message.write_text(hashlib.sha256(header + location).hexdigest())
            proof = base64.b64encode(subprocess.check_output(
                ["openssl", "pkeyutl", "-sign", "-rawin", "-inkey", key, "-in", message])) + b"\n"
            self.assertEqual(pull_request(io.BytesIO(proof + header + location), pub), (header, location))
            for change in (header + b"other\n", b"other\n" + location):
                with self.assertRaises(subprocess.CalledProcessError):
                    pull_request(io.BytesIO(proof + change), pub)

    def test_redirect_incorrect_range_and_wrong_lengths_are_rejected(self):
        from staging_pull import read_range
        for status, span, length in ((302, "bytes 0-3/4", 4), (206, "bytes 0-2/4", 3), (206, "bytes 0-3/4", 9)):
            with patch("staging_pull.http.client.HTTPSConnection") as connection:
                response = connection.return_value.getresponse.return_value
                response.status = status
                response.getheader.return_value = span
                response.length = length
                with self.assertRaises(ValueError):
                    read_range("abc.blob.core.windows.net", "/pkg", 0, 3, 4, io.BytesIO())
                self.assertFalse(response.read.called)
                self.assertEqual(connection.call_count, 1)
