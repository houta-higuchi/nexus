"""验证使用平台的累计桶增量估算服务分位数，独立于具体平台查询语法。"""
import unittest

from http_metrics import BOUNDS, Replica, summarize


class HttpMetrics(unittest.TestCase):
    def test_unequal_replicas(self):
        fast = Replica((0, 60), "s", {bound: 980 if bound >= .02 else 0 for bound in BOUNDS},
                       980, 980 * .02, 0)
        slow = Replica((0, 60), "s", {bound: 20 if bound >= .8 else 0 for bound in BOUNDS},
                       20, 20 * .8, 20)
        service = summarize([fast, slow])
        self.assertEqual(1000, service["requests"])
        self.assertEqual(980, service["buckets"][.5])
        self.assertAlmostEqual(16.66666667, service["qps"])
        self.assertAlmostEqual(.02, service["error_rate"])
        self.assertAlmostEqual(.0356, service["mean"])
        self.assertTrue(.01 < service["p50"] < service["p90"] < service["p95"] <= .025)
        self.assertAlmostEqual(.75, service["p99"])

    def test_incompatible_series_are_rejected(self):
        sample = Replica((0, 60), "s", dict.fromkeys(BOUNDS, 1), 1, .003, 0)
        for other in (Replica((0, 60), "ms", sample.buckets, 1, 3, 0),
                      Replica((60, 120), "s", sample.buckets, 1, .003, 0),
                      Replica((0, 60), "s", {.5: 1}, 1, .003, 0)):
            with self.assertRaises(ValueError):
                summarize([sample, other])

    def test_business_percentiles_exclude_probes_and_files_but_total_traffic_keeps_them(self):
        api = Replica((0, 60), "s", {b: 3 if b >= .02 else 0 for b in BOUNDS}, 3, .06, 0, "/api/users/{id}")
        traffic = [api] + [
            Replica((0, 60), "s", {b: 50 if b >= 4 else 0 for b in BOUNDS}, 50, 200, 0, route)
            for route in ("static", "probe")]
        self.assertEqual(summarize([api]), summarize(traffic, business_only=True))
        self.assertEqual(103, summarize(traffic)["requests"])
