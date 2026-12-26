import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from packages import compare_packages


def check_inner_script(script):
    import subprocess
    inner = script.split("'NEXUS_BASE'\n")[1].split("\nNEXUS_BASE")[0]
    subprocess.run(["bash", "-n"], text=True, input=inner, check=True)


class PackageTests(unittest.TestCase):
    def test_role_requirements_do_not_cross_nodes(self):
        first = compare_packages("A", {})
        second = compare_packages("B", {})
        self.assertIn("postgresql-client-16", first)
        self.assertNotIn("certbot", first)
        self.assertIn("certbot", second)
        self.assertNotIn("postgresql-client-16", second)
        self.assertEqual("missing", second["restic"]["action"])
        with self.assertRaises(ValueError):
            compare_packages("C", {})

    def test_recheck_reuses_compatible_versions_without_replacing_other_sources(self):
        versions = {"docker-ce": "5:28.0.0-1~ubuntu", "docker-compose-plugin": "2.39.1",
                    "postgresql-client-16": "16.6-0ubuntu1", "restic": "0.16.1-1",
                    "chrony": "4.5-1ubuntu4"}
        plan = compare_packages("A", versions)
        for name in versions:
            self.assertEqual("reuse", plan[name]["action"])
        self.assertNotIn("docker.io", plan)
        self.assertNotIn("systemd-timesyncd", plan)
        del versions["restic"]
        self.assertEqual("missing", compare_packages("A", versions)["restic"]["action"])
        versions.update({"docker.io": "27.5.1", "docker-compose-plugin": "1.8.0",
                         "postgresql-client-16": "15.9"})
        for pkg in ("docker-ce", "docker-compose-plugin", "postgresql-client-16"):
            self.assertEqual("conflict", compare_packages("A", versions)[pkg]["action"])

    def test_base_install_is_role_bound_and_reuses_installed_tools(self):
        from bootstrap import selection
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={})
        self.assertEqual({"docker.io", "docker-compose-v2", "restic", "postgresql-client-16"},
                         set(selection("A", facts)))
        self.assertEqual({"docker.io", "docker-compose-v2", "restic", "certbot"},
                         set(selection("B", facts)))
        facts["software"] = dict(selection("A", facts))
        self.assertEqual({}, selection("A", facts))
        facts["software"]["docker-compose-v2"] = "1.29.0"
        with self.assertRaises(ValueError):
            selection("A", facts)
        for field in ("arch", "archive", "ubuntu"):
            with self.assertRaises(ValueError):
                selection("B", {**facts, "software": {}, field: "unknown"})

    def test_corrupt_client_is_rejected_before_ssh(self):
        from bootstrap import client_payload
        from tempfile import TemporaryDirectory
        with TemporaryDirectory() as folder:
            path = Path(folder) / "fake.deb"
            path.write_bytes(b"bad")
            with self.assertRaisesRegex(ValueError, "摘要"):
                client_payload(path)

    def test_interruption_does_not_start_next_host_or_disclose_output(self):
        from bootstrap import install_base
        from unittest.mock import patch
        from subprocess import CompletedProcess
        nodes = {n: {"facts": {"ubuntu": "26.04", "arch": "amd64", "archive": "tencent",
                               "software": {"postgresql-client-16": "16.16"}}, "packages": {}, "blocked": []}
                 for n in "AB"}
        targets = {n: {"private": n} for n in "AB"}
        error = CompletedProcess([], 1, "stage=download\nsecret=sentinel\n", "sentinel")
        with patch("bootstrap.preflight", return_value={"nodes": nodes, "ok": True}), \
                patch("bootstrap.pinned_ssh", return_value=error) as ssh:
            result = install_base(targets, {}, True, None)
            self.assertFalse(result["ok"])
            self.assertEqual("download", result["nodes"]["A"]["stage"])
            self.assertNotIn("sentinel", str(result))
            self.assertEqual(1, ssh.call_count)

    def test_only_locked_missing_packages_are_requested_after_retry(self):
        from bootstrap import build_script
        import subprocess
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent",
                     software={"docker.io": "29.1.3", "docker-compose-v2": "2.40", "restic": "0.18.1"})
        for apply in (False, True):
            script = build_script("B", facts, apply, None)
            self.assertIn("set -- certbot=", script)
            self.assertNotIn("docker.io=", script)
            self.assertIn("--no-remove", script)
            self.assertIn("--no-upgrade", script)
            self.assertNotIn("ufw enable", script)
            self.assertNotIn("docker run", script)
            subprocess.run(["sh", "-n"], text=True, input=script, check=True)
            check_inner_script(script)

    def test_apt_summary_accepts_additions_only(self):
        from bootstrap import SCRIPT
        import subprocess
        import re
        match = re.search("grep -Eq '([^']+)'", SCRIPT)
        assert match is not None
        for upgraded, added, removed, ok in ((0, 8, 0, True), (1, 8, 0, False), (0, 2, 1, False), (0, 0, 0, False)):
            summary = f"{upgraded} upgraded, {added} newly installed, {removed} to remove and 221 not upgraded."
            proc = subprocess.run(["grep", "-Eq", match[1]], input=summary+"\n", text=True)
            self.assertEqual(ok, proc.returncode == 0)

    def test_local_client_is_checked_twice_and_never_downloaded(self):
        import hashlib
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from bootstrap import build_script
        data = b"known-client-package"
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={})
        with TemporaryDirectory() as tmp, patch("bootstrap.urlopen") as fetch, \
                patch("bootstrap.CLIENT_HASH", hashlib.sha256(data).hexdigest()):
            path = Path(tmp) / "package.deb"
            path.write_bytes(data)
            script = build_script("A", facts, False, path)
            fetch.assert_not_called()
            self.assertIn("sha256sum --check --status", script)
            check_inner_script(script)
            encoded = script.split("<<'END_CLIENT'\n")[1].split("END_CLIENT")[0]
            import base64
            self.assertEqual(data, base64.b64decode(encoded))
            path.write_bytes(data + b"changed")
            with self.assertRaisesRegex(ValueError, "摘要"):
                build_script("A", facts, True, path)
            fetch.assert_not_called()

    def test_existing_docker_ce_pair_is_reused_without_adding_distro_docker(self):
        from bootstrap import selection
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent",
                     software={"docker-ce": "5:28.0", "docker-compose-plugin": "2.33.0"})
        self.assertEqual({"restic", "certbot"}, set(selection("B", facts)))
        del facts["software"]["docker-compose-plugin"]
        with self.assertRaisesRegex(ValueError, "渠道"):
            selection("B", facts)

    def test_missing_client_has_node_and_stage_without_running_install(self):
        from bootstrap import install_base
        from unittest.mock import patch
        nodes = {n: {"facts": {"ubuntu": "26.04", "arch": "amd64", "archive": "tencent",
                               "software": {}}, "packages": {}, "blocked": []} for n in "AB"}
        with patch("bootstrap.preflight", return_value={"nodes": nodes, "ok": True}), \
                patch("bootstrap.pinned_ssh") as ssh:
            result = install_base({}, {}, True, Path("/missing/sentinel"))
            self.assertFalse(result["ok"])
            self.assertEqual("client", result["nodes"]["A"]["stage"])
            self.assertNotIn("sentinel", str(result))
            ssh.assert_not_called()

    def test_later_failure_retains_previous_nodes_verified_versions(self):
        from bootstrap import install_base
        from unittest.mock import patch
        from subprocess import CompletedProcess
        nodes = {n: {"facts": {"ubuntu": "26.04", "arch": "amd64", "archive": "tencent",
                               "software": {"postgresql-client-16": "16.16"}},
                     "packages": {"restic": {"action": "missing", "detected": ""}}, "blocked": []}
                 for n in "AB"}
        targets = {n: {"private": n} for n in "AB"}
        result_a = {"packages": {"restic": {"action": "reuse", "detected": "0.18.1-3ubuntu1"}}, "blocked": []}
        with patch("bootstrap.preflight", return_value={"nodes": nodes, "ok": True}), \
                patch("bootstrap.host_report", return_value=result_a), \
                patch("bootstrap.pinned_ssh", side_effect=[CompletedProcess([], 0, "stage=done"),
                                                          CompletedProcess([], 1, "stage=install")]):
            result = install_base(targets, {}, True, None)
            self.assertFalse(result["ok"])
            self.assertEqual("installed", nodes["A"]["packages"]["restic"]["action"])
            self.assertEqual("install", nodes["B"]["stage"])

    def test_interrupted_certbot_install_resumes_only_for_owned_pending_state(self):
        from bootstrap import build_script
        from tempfile import TemporaryDirectory
        import subprocess
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={"certbot": "4.0"})
        script = build_script("B", facts, True, None)
        resume = script.split("if [[ apply == apply ]]; then")[-1].split("    stage verify")[0]
        with TemporaryDirectory() as folder:
            pending = Path(folder) / "pending"
            shell = """set -eu
pending=$1
stage() { :; }
stat() { echo 0:700; }
systemctl() { echo "$@"; }
""" + resume.replace("/etc/letsencrypt/live", '"$pending/live"')
            def run():
                return subprocess.run(["bash", "-c", shell, "test", str(pending)],
                                      text=True, capture_output=True)
            self.assertEqual("", run().stdout)
            pending.mkdir()
            (pending / "live").touch()
            self.assertNotEqual(0, run().returncode)
            (pending / "live").unlink()
            self.assertEqual("disable --now certbot.timer", run().stdout.strip())
            self.assertFalse(pending.exists())
            self.assertEqual("", run().stdout)
