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
        self.assertNotIn("certbot", first)
        self.assertIn("certbot", second)
        for node in (first, second):
            self.assertFalse({"postgresql-client-16", "restic"} & node.keys())
        with self.assertRaises(ValueError):
            compare_packages("C", {})

    def test_recheck_reuses_compatible_versions_without_replacing_other_sources(self):
        versions = {"docker-ce": "5:28.0.0-1~ubuntu", "docker-compose-plugin": "2.39.1",
                    "chrony": "4.5-1ubuntu4"}
        plan = compare_packages("A", versions)
        for name in versions:
            self.assertEqual("reuse", plan[name]["action"])
        self.assertNotIn("docker.io", plan)
        self.assertNotIn("systemd-timesyncd", plan)
        self.assertEqual(plan, compare_packages("A", {**versions, "restic": "old", "postgresql-client-16": "15"}))
        versions.update({"docker.io": "27.5.1", "docker-compose-plugin": "1.8.0"})
        for pkg in ("docker-ce", "docker-compose-plugin"):
            self.assertEqual("conflict", compare_packages("A", versions)[pkg]["action"])

    def test_base_install_is_role_bound_and_reuses_installed_tools(self):
        from bootstrap import selection
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={})
        self.assertEqual({"docker.io", "docker-compose-v2"},
                         set(selection("A", facts)))
        self.assertEqual({"docker.io", "docker-compose-v2", "certbot"},
                         set(selection("B", facts)))
        facts["software"] = dict(selection("A", facts))
        self.assertEqual({}, selection("A", facts))
        facts["software"]["docker-compose-v2"] = "1.29.0"
        with self.assertRaises(ValueError):
            selection("A", facts)
        for field in ("arch", "archive", "ubuntu"):
            with self.assertRaises(ValueError):
                selection("B", {**facts, "software": {}, field: "unknown"})

    def test_no_backup_packages_or_export_steps_on_either_host(self):
        from bootstrap import build_script
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={})
        for node in "AB":
            for apply in (True, False):
                script = build_script(node, facts, apply)
                for old in ("pg_dump", "pg_restore", "restic", "client.deb"):
                    self.assertNotIn(old, script)
                check_inner_script(script)

    def test_interruption_does_not_start_next_host_or_disclose_output(self):
        from bootstrap import install_base
        from unittest.mock import patch
        from subprocess import CompletedProcess
        nodes = {n: {"facts": {"ubuntu": "26.04", "arch": "amd64", "archive": "tencent",
                               "software": {}}, "packages": {}, "blocked": []}
                 for n in "AB"}
        targets = {n: {"private": n} for n in "AB"}
        error = CompletedProcess([], 1, "stage=download\nsecret=sentinel\n", "sentinel")
        with patch("bootstrap.preflight", return_value={"nodes": nodes, "ok": True}), \
                patch("bootstrap.pinned_ssh", return_value=error) as ssh:
            result = install_base(targets, {}, True)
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
            script = build_script("B", facts, apply)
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

    def test_existing_docker_ce_pair_is_reused_without_adding_distro_docker(self):
        from bootstrap import selection
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent",
                     software={"docker-ce": "5:28.0", "docker-compose-plugin": "2.33.0"})
        self.assertEqual({"certbot"}, set(selection("B", facts)))
        del facts["software"]["docker-compose-plugin"]
        with self.assertRaisesRegex(ValueError, "渠道"):
            selection("B", facts)

    def test_later_failure_retains_previous_nodes_verified_versions(self):
        from bootstrap import install_base
        from unittest.mock import patch
        from subprocess import CompletedProcess
        nodes = {n: {"facts": {"ubuntu": "26.04", "arch": "amd64", "archive": "tencent",
                               "software": {}},
                     "packages": {"docker.io": {"action": "missing", "detected": ""}}, "blocked": []}
                 for n in "AB"}
        targets = {n: {"private": n} for n in "AB"}
        result_a = {"packages": {"docker.io": {"action": "reuse", "detected": "29.1.3-0ubuntu4.1"}}, "blocked": []}
        with patch("bootstrap.preflight", return_value={"nodes": nodes, "ok": True}), \
                patch("bootstrap.host_report", return_value=result_a), \
                patch("bootstrap.pinned_ssh", side_effect=[CompletedProcess([], 0, "stage=done"),
                                                          CompletedProcess([], 1, "stage=install")]):
            result = install_base(targets, {}, True)
            self.assertFalse(result["ok"])
            self.assertEqual("installed", nodes["A"]["packages"]["docker.io"]["action"])
            self.assertEqual("install", nodes["B"]["stage"])

    def test_interrupted_certbot_install_resumes_only_for_owned_pending_state(self):
        from bootstrap import build_script
        from tempfile import TemporaryDirectory
        import subprocess
        facts = dict(arch="amd64", ubuntu="26.04", archive="tencent", software={"certbot": "4.0"})
        script = build_script("B", facts, True)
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
