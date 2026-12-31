import subprocess
import unittest

from runner import Result, run


class OfflineRunnerTests(unittest.TestCase):
    def run_and_check_cleanup(self, job: str) -> Result:
        result = run(job)
        self.assertTrue(result.fresh_workspace)
        containers = subprocess.check_output(
            ["docker", "ps", "-aq", "--filter", f"id={result.container}"],
            timeout=90,
        )
        self.assertEqual(containers, b"")
        return result

    def test_exception_discards_workspace_before_next_sum(self) -> None:
        result = self.run_and_check_cleanup("exception")
        self.assertEqual(result.reason, "failed")
        self.assertEqual(result.report, {})
        self.assertEqual(self.run_and_check_cleanup("sum").report["total"], 42)

    def test_offline_sum_of_read_only_rows_without_service_credentials(self) -> None:
        result = self.run_and_check_cleanup("sum")
        self.assertEqual(result.reason, "success")
        self.assertEqual(result.report, {
            "total": 42,
            "read_only": True,
            "offline": True,
            "active_interfaces": ["lo"],
            "environment": [],
        })

    def test_aborts_only_the_over_budget_job_and_allows_next_sum(self) -> None:
        for job, reason in [
            ("sleep", "time_limit"),
            ("allocate", "memory_limit"),
            ("print", "output_limit"),
        ]:
            with self.subTest(job=job):
                result = self.run_and_check_cleanup(job)
                self.assertEqual(result.reason, reason)
                self.assertEqual(result.report, {})
                self.assertEqual(self.run_and_check_cleanup("sum").report["total"], 42)
