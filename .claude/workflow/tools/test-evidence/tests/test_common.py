from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from support import write_text

from common import _is_ignored_hash_path, collect_file_hashes, sha256_file


class IgnoredHashPathTests(unittest.TestCase):
    def test_ignores_build_dependency_and_hidden_directories(self) -> None:
        self.assertTrue(_is_ignored_hash_path("tests/obj/Debug/net8.0/Generated.cs"))
        self.assertTrue(_is_ignored_hash_path("tests/bin/Debug/Gen.cs"))
        self.assertTrue(_is_ignored_hash_path("tests/node_modules/pkg/x.py"))
        self.assertTrue(_is_ignored_hash_path("tests/dist/a.py"))
        self.assertTrue(_is_ignored_hash_path("tests/__pycache__/cache.py"))
        self.assertTrue(_is_ignored_hash_path("tests/.hidden/h.py"))

    def test_keeps_normal_test_sources_and_file_name_segments(self) -> None:
        self.assertFalse(_is_ignored_hash_path("tests/test_sample.py"))
        self.assertFalse(_is_ignored_hash_path("tests/Support/helper.cs"))
        self.assertFalse(_is_ignored_hash_path("tests/.env.py"))
        self.assertFalse(_is_ignored_hash_path("tests/obj"))


class CollectFileHashesTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self) -> None:
        self.temp.cleanup()

    def test_hashes_test_sources_and_ignores_build_output_directories(self) -> None:
        source = write_text(self.root / "tests" / "test_sample.py", "def test_one():\n    assert True\n")
        helper = write_text(self.root / "tests" / "Support" / "helper.py", "HELPER = True\n")
        write_text(self.root / "tests" / "obj" / "Debug" / "net8.0" / "Generated.cs", "// generated\n")
        write_text(self.root / "tests" / "bin" / "Debug" / "Gen.cs", "// generated\n")
        write_text(self.root / "tests" / "node_modules" / "pkg" / "x.py", "X = 1\n")
        write_text(self.root / "tests" / "dist" / "a.py", "A = 1\n")
        write_text(self.root / "tests" / "__pycache__" / "cache.py", "C = 1\n")
        write_text(self.root / "other.txt", "not matched\n")

        hashes = collect_file_hashes(self.root, ["tests/**/*.py", "tests/**/*.cs"])

        self.assertEqual(sorted(hashes), ["tests/Support/helper.py", "tests/test_sample.py"])
        self.assertEqual(hashes["tests/test_sample.py"], sha256_file(source))
        self.assertEqual(hashes["tests/Support/helper.py"], sha256_file(helper))

    def test_explicit_hidden_directory_pattern_is_ignored(self) -> None:
        write_text(self.root / "tests" / "test_a.py", "A = 1\n")
        write_text(self.root / "tests" / ".hidden" / "h.py", "H = 1\n")

        hashes = collect_file_hashes(self.root, ["tests/*.py", "tests/.hidden/*.py"])

        self.assertEqual(list(hashes), ["tests/test_a.py"])

    def test_single_level_pattern_ignores_build_output_directories(self) -> None:
        write_text(self.root / "tests" / "test_a.py", "A = 1\n")
        write_text(self.root / "tests" / "obj" / "Generated.cs", "// generated\n")
        write_text(self.root / "tests" / "bin" / "Gen.py", "B = 1\n")

        hashes = collect_file_hashes(self.root, ["tests/*.py", "tests/*.cs"])

        self.assertEqual(list(hashes), ["tests/test_a.py"])


if __name__ == "__main__":
    unittest.main()
