import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'deploy'))
from ci import verify_results, budget


class GateTests(unittest.TestCase):
    def test_expected_browser_cannot_disappear_or_skip(self):
        with TemporaryDirectory() as temp:
            report = Path(temp) / 'result.trx'
            for result in ['Failed', 'NotExecuted', 'Passed']:
                report.write_text(f'<TestRun><Results><UnitTestResult testName="test.DeliveryTests.LogIn" outcome="{result}"/></Results></TestRun>')
                summary = verify_results(Path(temp), ['DeliveryTests'])
                self.assertEqual(summary["ok"], result == 'Passed')
                self.assertFalse(verify_results(Path(temp), ['FileSsoTests'])["ok"])
            report.unlink()
            self.assertFalse(verify_results(Path(temp), [])["ok"])

    def test_budget_exhausted_blocks_before_build(self):
        for credits in ("0", "-1", "unknown"):
            with self.assertRaises(ValueError):
                budget(credits)
        budget("25")

    def test_changed_docs_block_missing_links_and_deletions_breaking_inbound_links(self):
        from ci import check_docs
        from unittest.mock import patch
        import subprocess
        with TemporaryDirectory() as directory, patch("ci.ROOT", Path(directory)):
            root = Path(directory)
            def git(*args):
                return subprocess.check_output(["git", *args], cwd=root).decode().strip()
            git("init", "-q")
            def commit():
                git("add", "-A")
                git("-c", "user.name=t", "-c", "user.email=t@example.org", "commit", "-qm", "test")
                return git("rev-parse", "HEAD")
            historical = root / "docs/test/module/changes/0001-test.md"
            historical.parent.mkdir(parents=True)
            historical.write_text("[former](../../../../former.md)")
            former = root / "former.md"
            former.touch()
            commit()
            former.unlink()
            check_docs(commit())
            misplaced = root / "docs/test/design.md"
            misplaced.touch()
            with self.assertRaisesRegex(ValueError, "目录"):
                check_docs(commit())
            misplaced.unlink()
            (root / "old.md").write_text("[history](no-longer-present)")
            (root / "guide.md").write_text("[target](target.txt#title)")
            (root / "target.txt").touch()
            base = commit()
            doc = root / "new.md"
            doc.write_text("[guide](guide.md)")
            check_docs(commit(), base)
            doc.write_text("[missing](missing)")
            with self.assertRaisesRegex(ValueError, "new.md"):
                check_docs(commit(), base)
            doc.unlink()
            (root / "target.txt").unlink()
            with self.assertRaisesRegex(ValueError, "guide.md"):
                check_docs(commit(), base)

    def test_similarly_named_classes_do_not_count_as_mandatory(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "result.trx").write_text(
                '<TestRun><Results><UnitTestResult testName="test.PeriodicWorkerTests.Run" outcome="Passed"/>'
                '<UnitTestResult testName="test.SampleArchitectureTests.Check" outcome="Passed"/></Results></TestRun>')
            self.assertFalse(verify_results(root, ["WorkerTests", "ArchitectureTests"])["ok"])
