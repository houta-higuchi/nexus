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
