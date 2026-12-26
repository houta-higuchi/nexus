import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from configuration import reconcile, apply_snapshot, version


class ConfigurationTests(unittest.TestCase):
    def test_merge_changes_per_key_and_preserve_console_override(self):
        base = {"Audit": {"RetentionDays": 90}, "File": {"Limit": 1}}
        console = {**base, "File": {"Limit": 2}}
        candidate = {**base, "Audit": {"RetentionDays": 100}}
        self.assertEqual(reconcile(base, base, candidate)[0], candidate)
        note = {"File:Limit": {"ticket": "OPS-45", "expiresAt": "2027-01-01T01:00:00Z"}}
        with self.assertRaisesRegex(ValueError, "到期"):
            reconcile(base, console, base)
        self.assertEqual(reconcile(base, console, base, note)[0], console)
        self.assertEqual(reconcile(base, base, base)[0], base)
        value, report = reconcile(base, console, candidate, note)
        self.assertEqual(value, {"Audit": {"RetentionDays": 100}, "File": {"Limit": 2}})
        self.assertEqual(report["preserved"], ["File:Limit"])
        with self.assertRaisesRegex(ValueError, "冲突.*File:Limit") as failure:
            reconcile(base, console, {**base, "File": {"Limit": "canary"}})
        self.assertNotIn("canary", str(failure.exception))
        with self.assertRaisesRegex(ValueError, "保留期"):
            reconcile(base, base, {"Audit": {"RetentionDays": 30}})
        with self.assertRaisesRegex(ValueError, "敏感"):
            reconcile({}, {}, {"IAM": {"ClientSecret": "canary"}})

    def test_mismatch_or_partial_restart_never_commits(self):
        old, new = {"Limit": 1}, {"Limit": 2}
        class Store:
            value = old
            def read(self):
                return self.value
            def compare_exchange(self, expected, value):
                if version(self.value) != expected:
                    return False
                self.value = value
                return True
        store = Store()
        attempts = []
        def activate(checksum, refs):
            attempts.append((checksum, refs))
            return [checksum, version(old)]
        with self.assertRaisesRegex(ValueError, "副本"):
            apply_snapshot(store, old, new, 2, ["v1"], ["v2"], activate)
        self.assertEqual(old, store.read())
        self.assertEqual((version(old), ["v1"]), attempts[-1])
        store.value = {"Limit": 3}
        with self.assertRaisesRegex(ValueError, "并发"):
            apply_snapshot(store, old, new, 2, ["v1"], ["v2"], activate)
        self.assertEqual(len(attempts), 2)

    def test_preserved_console_value_carries_expiry_and_ticket_only(self):
        note = {"File:Limit": {"ticket": "OPS-45", "expiresAt": "2027-01-01T01:00:00Z"}}
        base = {"File": {"Limit": 2}}
        current = {"File": {"Limit": 3}}
        value, report = reconcile(base, current, base, note)
        self.assertEqual(current, value)
        self.assertEqual(note, report["overrides"])
        with self.assertRaisesRegex(ValueError, "到期"):
            reconcile(base, current, base, {"File:Limit": {"ticket": "sentinel", "expiresAt": "never"}})

    def test_direct_apply_or_console_edits_cannot_shorten_retention(self):
        base = {"Audit": {"RetentionDays": 90}}
        short = {"Audit": {"RetentionDays": 1}}
        with self.assertRaisesRegex(ValueError, "保留期"):
            reconcile(base, short, base)
        with self.assertRaisesRegex(ValueError, "保留期"):
            apply_snapshot(None, base, short, 1, ["v1"], ["v1"], None)

    def test_wrong_readback_prevents_activation(self):
        class Store:
            value = {"Limit": 1}
            def read(self):
                return self.value
            def compare_exchange(self, expected, value):
                self.value = {"Limit": 99}
                return True
        with self.assertRaisesRegex(ValueError, "写后"):
            apply_snapshot(Store(), {"Limit": 1}, {"Limit": 2}, 1, ["v1"], ["v2"], self.fail)

    def test_reject_host_owned_keys_before_any_write(self):
        for name in ("SigningKey", "EncryptionKey", "ContentRoot", "Signing-Key", "Encryption.Key"):
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "敏感"):
                apply_snapshot(None, {}, {"Service": {name: "canary"}}, 1, ["v1"], ["v1"], self.fail)
