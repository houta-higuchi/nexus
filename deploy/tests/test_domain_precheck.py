import json
import subprocess
import unittest
from pathlib import Path

CLI = Path(__file__).resolve().parents[1] / "nexus"
SAMPLE = Path(__file__).with_name("domain-precheck.sample.json")


class DomainPrecheckTests(unittest.TestCase):
    def setUp(self):
        self.snapshot = json.loads(SAMPLE.read_text())

    def report(self, expected_exit=1):
        result = subprocess.run(
            [CLI, "domain-precheck"], input=json.dumps(self.snapshot),
            capture_output=True, text=True, check=False)
        self.assertEqual(result.stderr, "")
        self.assertEqual(result.returncode, expected_exit)
        self.assertNotIn("192.0.2.", result.stdout)
        return json.loads(result.stdout)

    def test_keep_root_and_propose_only_missing_subdomain_a_records(self):
        report = self.report()
        self.assertEqual(report["source"], "sample")
        self.assertEqual(report["target"], "B")
        self.assertEqual([
            (r["host"], r["type"], r["purpose"], r["checkedAt"], r["pointsToB"], r["status"], r["action"])
            for r in report["records"]
        ], [
            ("nekopang.site", "A", "导航到 SSO", "2026-12-26T00:00:01Z", True, "matched", "keep"),
            ("sso.nekopang.site", "A", "统一登录门户", "2026-12-26T00:00:02Z", False, "missing", "add-A"),
            ("iam.nekopang.site", "A", "IAM 管理后台", "2026-12-26T00:00:03Z", False, "missing", "add-A"),
            ("file.nekopang.site", "A", "File 管理后台", "2026-12-26T00:00:04Z", False, "missing", "add-A"),
        ])

    def test_never_suggest_overwriting_conflicts_or_failed_lookups(self):
        dns = self.snapshot["dns"]
        dns["nekopang.site"]["A"] = []
        dns["sso.nekopang.site"] = dict(dns["nekopang.site"], A=["192.0.2.10", "192.0.2.22"])
        dns["iam.nekopang.site"]["AAAA"] = "SERVFAIL"
        dns["file.nekopang.site"] = dict(dns["nekopang.site"], A=["192.0.2.11"])
        report = self.report()
        self.assertFalse(report["ok"])
        self.assertEqual([(r["status"], r["pointsToB"], r["action"]) for r in report["records"]], [
            ("missing", False, "review"), ("conflict", False, "review"),
            ("query-failed", None, "retry"), ("conflict", False, "review"),
        ])

    def test_unverified_ipv6_alias_or_other_use_require_review(self):
        dns = self.snapshot["dns"]
        dns["sso.nekopang.site"] = dict(dns["nekopang.site"], AAAA=["2001:db8::1"])
        dns["iam.nekopang.site"]["CNAME"] = ["unused.example"]
        dns["file.nekopang.site"]["otherUse"] = True
        report = self.report()
        self.assertEqual([(r["status"], r["action"]) for r in report["records"][1:]],
                         [("conflict", "review")] * 3)
        self.assertNotIn("2001:db8", json.dumps(report))
        self.assertNotIn("unused.example", json.dumps(report))

    def matching_snapshot(self):
        for host in self.snapshot["dns"].values():
            host.update(A=["192.0.2.10"], AAAA=[], CNAME=[])
        self.snapshot["conditions"] = {
            "#278": True, "dnsControl": True, "icp": True,
            "tencentAccess": True, "recoveryChannel": True, "authorization": True,
        }

    def test_each_opening_condition_blocks_independently_and_keeps_private_access(self):
        self.matching_snapshot()
        complete = self.report(expected_exit=0)
        self.assertTrue(complete["ok"])
        self.assertEqual(complete["accessMode"], "private")
        self.assertEqual(complete["publicAcceptance"], "BLOCKED")
        conditions = self.snapshot["conditions"]
        for condition in list(conditions):
            with self.subTest(condition=condition):
                del conditions[condition]
                report = self.report()
                conditions[condition] = True
                self.assertFalse(report["ok"])
                self.assertEqual(report["accessMode"], "private")
                self.assertEqual(report["publicAcceptance"], "BLOCKED")
                self.assertEqual(report["conditions"], {**conditions, condition: "unknown"})

    def test_incomplete_or_untrusted_observations_are_not_reported_as_match_or_missing(self):
        self.matching_snapshot()
        dns = self.snapshot["dns"]
        dns["nekopang.site"]["checkedAt"] = "sensitive-sentinel"
        del dns["sso.nekopang.site"]["otherUse"]
        del dns["iam.nekopang.site"]["AAAA"]
        del dns["file.nekopang.site"]
        report = self.report()
        self.assertNotIn("sensitive-sentinel", json.dumps(report))
        self.assertEqual([r["status"] for r in report["records"]],
                         ["unknown", "unknown", "query-failed", "unknown"])
        self.assertIsNone(report["records"][0]["checkedAt"])
        self.assertTrue(all(r["pointsToB"] is None for r in report["records"]))

    def test_bind_to_controlled_b_only_and_keep_unknown_inputs_private(self):
        self.matching_snapshot()
        self.snapshot["nodes"] = {"A": {"address": "192.0.2.10"}, "B": {"address": "192.0.2.13"}}
        report = self.report()
        self.assertTrue(all(r["status"] == "conflict" for r in report["records"]))
        for source, address in [("sample", None), ("snapshot", "192.0.2.10"),
                                ("snapshot", "127.0.0.1"), ("secret-sentinel", "192.0.2.10")]:
            with self.subTest(source=source, address=address):
                self.snapshot["source"] = source
                self.snapshot["nodes"]["B"]["address"] = address
                self.snapshot["conditions"].update(authorization="secret-sentinel", icp=1, dnsControl=False)
                report = self.report()
                self.assertNotIn("secret-sentinel", json.dumps(report))
                self.assertFalse(report["targetKnown"])
                self.assertEqual(report["conditions"]["authorization"], "unknown")
                self.assertEqual(report["conditions"]["icp"], "unknown")
                self.assertIs(report["conditions"]["dnsControl"], False)
                self.assertTrue(all(r["status"] == "unknown" for r in report["records"]))

    def test_show_measured_types_without_echoing_destinations(self):
        self.matching_snapshot()
        dns = self.snapshot["dns"]
        dns["sso.nekopang.site"]["AAAA"] = ["2001:db8::1"]
        dns["iam.nekopang.site"].update(A=[], CNAME=["other.example"])
        dns["file.nekopang.site"]["A"] = []
        report = self.report()
        self.assertEqual([r["observedTypes"] for r in report["records"]],
                         [["A"], ["A", "AAAA"], ["CNAME"], []])
        self.assertEqual([r["status"] for r in report["records"]],
                         ["matched", "conflict", "conflict", "missing"])

    def test_conflicting_or_extra_observation_data_cannot_silently_pass(self):
        self.matching_snapshot()
        dns = self.snapshot["dns"]
        dns["nekopang.site"]["A"] = "NXDOMAIN"
        dns["sso.nekopang.site"]["status"] = "TIMEOUT"
        dns["iam.nekopang.site"]["MX"] = ["secret-sentinel"]
        dns["file.nekopang.site"]["checkedAt"] = "2999-01-01T00:00:00Z"
        report = self.report()
        self.assertNotIn("secret-sentinel", json.dumps(report))
        self.assertEqual([r["status"] for r in report["records"]],
                         ["query-failed", "unknown", "unknown", "unknown"])
