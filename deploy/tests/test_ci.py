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

    def test_failed_trx_reports_source_without_arguments_or_error_text(self):
        with TemporaryDirectory() as temp:
            root = Path(temp)
            (root / "run.trx").write_text(
                '<TestRun xmlns="urn:test"><Results><UnitTestResult outcome="Failed" '
                'testName="Nexus.Iam.Tests.LoginTests.Password_login(secret: abc)">'
                '<Output><ErrorInfo><Message>System.TimeoutException : confidential</Message>'
                '<StackTrace>   at Nexus.Iam.Tests.LoginTests.Password_login() in '
                '/private/path/LoginTests.cs:line 82</StackTrace></ErrorInfo></Output>'
                '</UnitTestResult></Results></TestRun>')
            result = verify_results(root, [])
            self.assertFalse(result["ok"])
            self.assertEqual(result["failures"], [{"test": "Nexus.Iam.Tests.LoginTests.Password_login",
                                                  "error": "System.TimeoutException", "location": "LoginTests.cs:82"}])
            for field in ("abc", "confidential", "/private/"):
                self.assertNotIn(field, str(result))

    def test_io_failure_reports_only_known_socket_cause(self):
        with TemporaryDirectory() as temp:
            report = Path(temp) / "run.trx"
            for detail, expected in [
                ("---- Microsoft.AspNetCore.Connections.AddressInUseException", "AddressAlreadyInUse"),
                ("----> Microsoft.AspNetCore.Connections.AddressInUseException", "AddressAlreadyInUse"),
                ("----> System.IO.FileNotFoundException", None),
            ]:
                report.write_text(
                    '<TestRun><UnitTestResult outcome="Failed" testName="Nexus.Iam.Tests.FileTransferTests.Start">'
                    '<Output><ErrorInfo><Message>System.IO.IOException : private-host:54321\n'
                    f'{detail} : confidential</Message></ErrorInfo></Output></UnitTestResult></TestRun>')
                result = verify_results(Path(temp), [])
                self.assertFalse(result["ok"])
                self.assertEqual(result["failures"][0].get("cause"), expected)
                for private in ("private-host", "54321", "confidential"):
                    self.assertNotIn(private, str(result))

    def test_monitoring_failure_keeps_only_test_location_and_exception_type(self):
        import ci
        import subprocess
        from contextlib import redirect_stderr
        from io import StringIO
        from unittest.mock import patch

        def run(args, **options):
            if "unittest" not in args:
                return subprocess.CompletedProcess(args, 0)
            options["stdout"].write(b"""   at private.Confidential() in /private/path/CorrelationTests.cs:line 99
   at other.Confidential() in /private/path/OtherTests.cs:line 120
ERROR: test_alerts (test_alerts.Alerts.test_alerts)
Traceback (most recent call last):
  File "/private/path/observability/test_alerts.py", line 102, in verify
  File "/private/path/observability/signoz.py", line 40, in wait_for
TimeoutError: confidential
======================================================================
FAIL: test_secure_ingestion (test_ingestion.Ingestion)
  File "/private/path/observability/test_ingestion.py", line 60, in exercise
AssertionError: confidential
Failed never echo this line
""")
            return subprocess.CompletedProcess(args, 1)

        report = {"executed": []}
        stream = StringIO()
        with patch.object(subprocess, "run", side_effect=run), redirect_stderr(stream):
            with self.assertRaisesRegex(ci.InventoryError, "monitoring"):
                ci.run_checks({"monitoring"}, report)
        self.assertEqual(report["monitoring"]["failures"], [
            {"test": "test_alerts", "error": "TimeoutError", "location": "test_alerts.py:102"},
            {"test": "test_secure_ingestion", "error": "AssertionError", "location": "test_ingestion.py:60"},
        ])
        self.assertEqual(report["executed"][-1], {"name": "monitoring", "exit": 1})
        self.assertEqual(report["monitoring"]["correlationLines"], [99])
        self.assertNotIn("private", str(report))
        self.assertEqual(stream.getvalue(), "")

    def test_monitoring_unrecognized_output_cannot_supply_report_fields(self):
        import ci
        self.assertEqual(ci.monitoring_failures("ERROR: test_private (test_private.Password)\n"), [])
        result = ci.monitoring_failures(
            'ERROR: test_alerts (test_alerts.Alerts.test_alerts)\n'
            '  File "/private/secret.py", line 42, in run\n'
            'UnknownSecretError: confidential\n')
        self.assertEqual(result, [{"test": "test_alerts", "error": "unknown", "location": "unknown"}])

    def test_monitoring_http_error_excludes_url_and_message(self):
        import ci
        result = ci.monitoring_failures(
            'ERROR: test_secure_ingestion (test_ingestion.Ingestion.test_secure_ingestion)\n'
            'urllib.error.HTTPError: HTTP Error 400: confidential https://private/path\n')
        self.assertEqual(result, [{"test": "test_secure_ingestion", "error": "HTTPError",
                                   "location": "unknown", "status": "400"}])

    def test_monitoring_switch_identifies_replay_without_process_arguments(self):
        import ci
        for module, program in [("test_agent", "Agent"), ("test_iam", "IAM")]:
            log = f"""ERROR: test_switch (test_switch.BackendSwitch.test_switch)
  File "/private/observability/test_switch.py", line 81, in test_switch
  File "/private/observability/test_switch.py", line 64, in run_round
  File "/private/observability/{module}.py", line 30, in replay
subprocess.CalledProcessError: Command ['dotnet', 'private'] returned non-zero exit status 1.
"""
            self.assertEqual(ci.monitoring_failures(log), [{
                "test": "test_switch", "error": "CalledProcessError", "location": "test_switch.py:64",
                "caller": "test_switch.py:81", "replay": program,
            }])

    def test_ci_capacity_uses_the_small_profile(self):
        import ci
        import subprocess
        from unittest.mock import patch
        with patch.object(subprocess, "run", return_value=subprocess.CompletedProcess([], 0)) as run:
            ci.run_checks({"capacity"}, {"executed": []})
        command = run.call_args.args[0]
        self.assertEqual(command, [sys.executable, ci.FILE + "/Capacity/run.py", "ci"])

    def test_storage_tool_rejects_changed_archive_before_unpacking(self):
        from ci import storage_tool
        from unittest.mock import patch
        import subprocess
        with TemporaryDirectory() as tmp, patch.object(subprocess, "run") as run:
            folder = Path(tmp)
            (folder / "weed.tar.gz").write_bytes(b"unverified archive")
            with self.assertRaisesRegex(ValueError, "SeaweedFS"):
                storage_tool(folder)
            self.assertEqual(run.call_count, 1)
            self.assertFalse((folder / "weed").exists())

    def test_storage_failure_keeps_sanitized_trx_report_and_blocks_release(self):
        import ci
        from unittest.mock import patch
        import subprocess
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            report = {"executed": []}
            def command(args, **kwargs):
                if args[0] == "bash":
                    results = Path(kwargs["env"]["NEXUS_S3_RESULTS"])
                    results.mkdir()
                    (results / "failed.trx").write_text(
                        '<TestRun><UnitTestResult outcome="Failed" testName="Nexus.File.Tests.ResumableTests.Replay"/></TestRun>')
                return subprocess.CompletedProcess(args, int(args[0] == "bash"))
            with patch.object(ci, "BACKEND", root), patch.object(ci, "storage_tool", return_value="weed"), \
                    patch.object(subprocess, "run", side_effect=command), self.assertRaises(ValueError):
                ci.run_checks({"storage"}, report)
            self.assertEqual(report["storage"]["failures"][0]["test"], "Nexus.File.Tests.ResumableTests.Replay")
            self.assertFalse(report["storage"]["ok"])

    def test_storage_requires_fresh_results_for_each_fixture(self):
        import ci
        from unittest.mock import patch
        import subprocess
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            report = {"executed": []}
            with patch.object(ci, "BACKEND", root), patch.object(ci, "storage_tool", return_value="weed"), \
                    patch.object(subprocess, "run", return_value=subprocess.CompletedProcess([], 0)) as run, \
                    patch.object(ci, "verify_results", side_effect=[
                        {"ok": True, "actual": 50}, {"ok": True, "actual": 2}, {"ok": True, "actual": 1},
                        {"ok": True, "actual": 1}]), self.assertRaisesRegex(ValueError, "storage-cleanup"):
                ci.run_checks({"storage"}, report)
            calls = [call for call in run.call_args_list if call.args[0][0] == "bash"]
            self.assertEqual(len(calls), 4)
            self.assertEqual(len({call.kwargs["env"]["NEXUS_S3_RESULTS"] for call in calls}), 4)
            self.assertEqual(calls[2].args[0][-2:], ["virtual", "FullyQualifiedName~StorageRollbackTests"])
            self.assertEqual(calls[3].args[0][-1], "cleanup")
            self.assertFalse(report["storage-cleanup"]["ok"])

    def test_browser_diagnostics_exclude_urls_and_unknown_lines(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "run.trx").write_text(
                '<TestRun><UnitTestResult outcome="Failed" testName="Nexus.Tests.Open"/>'
                '<ResultSummary><Output><StdOut>browser-check=issuer/document/ERR_CONNECTION_REFUSED\n'
                'browser-check=iam/script/404\nbrowser-check=secret/document/403\n'
                'browser-check=issuer/document/500?secret=example\n'
                '</StdOut></Output></ResultSummary></TestRun>')
            self.assertEqual(verify_results(root, [])["browserErrors"],
                             ["iam/script/404", "issuer/document/ERR_CONNECTION_REFUSED"])

    def test_budget_exhausted_blocks_before_build(self):
        for credits in ("0", "-1", "unknown"):
            with self.assertRaises(ValueError):
                budget(credits)
        budget("25")
        budget("", public_standard=True)
        with self.assertRaises(ValueError):
            budget("")
        with self.assertRaises(ValueError):
            budget("0", public_standard=True)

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

    def test_migrated_links_require_the_original_record_and_live_targets(self):
        from ci import migrated_link
        from unittest.mock import patch

        record = "docs/platform/cicd/changes/0030-domain-spec.md"
        spec = ".scratch/platform-domain/spec.md"
        issue = ".scratch/platform-cicd/issues/25-domain.md"
        tasks = "docs/platform/cicd/tasks.md"
        current = {tasks, "docs/platform/cicd/domain-spec.md"}
        with TemporaryDirectory() as directory, patch("ci.ROOT", Path(directory)):
            index = Path(directory) / tasks
            index.parent.mkdir(parents=True)
            index.write_text("[#279](https://github.com/houta-higuchi/nexus/issues/279)")
            self.assertTrue(migrated_link(record, spec, current))
            self.assertTrue(migrated_link(record, issue, current))
            self.assertFalse(migrated_link(record, spec, {tasks}))
            self.assertFalse(migrated_link(record, issue, set()))
            self.assertFalse(migrated_link(record, issue.replace("25", "24"), current))
            self.assertFalse(migrated_link("docs/platform/cicd/changes/new.md", spec, current))
            index.write_text("[#280](https://github.com/houta-higuchi/nexus/issues/280)")
            self.assertFalse(migrated_link(record, issue, current))

    def test_similarly_named_classes_do_not_count_as_mandatory(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "result.trx").write_text(
                '<TestRun><Results><UnitTestResult testName="test.PeriodicWorkerTests.Run" outcome="Passed"/>'
                '<UnitTestResult testName="test.SampleArchitectureTests.Check" outcome="Passed"/></Results></TestRun>')
            self.assertFalse(verify_results(root, ["WorkerTests", "ArchitectureTests"])["ok"])

    def test_staging_only_delivers_exact_merged_commit(self):
        from ci import staging_merge
        sha = "a" * 40
        repo = {"full_name": "org/project"}
        base = {"ref": "staging", "repo": repo}
        pr = {"state": "closed", "merged_at": "2026-12-26T12:45:32Z", "base": base, "merge_commit_sha": sha}
        event = {"ref": "refs/heads/staging", "created": False, "forced": False, "deleted": False,
                 "repository": repo, "after": sha}
        self.assertTrue(staging_merge("push", event, sha, [pr]))
        for name in ("pull_request", "workflow_dispatch", "schedule", "pull_request_target"):
            self.assertFalse(staging_merge(name, event, sha, [pr]))
        for change in ({"created": True}, {"deleted": True}, {"forced": True}, {"ref": "refs/heads/main"},
                       {"ref": "refs/pull/1/merge"}, {"ref": "refs/tags/staging"}):
            self.assertFalse(staging_merge("push", {**event, **change}, sha, [pr]))
        self.assertFalse(staging_merge("push", event, sha, []))
        for change in ({"merged_at": None}, {"state": "open"}, {"merge_commit_sha": "b" * 40},
                       {"base": {**base, "ref": "main"}}, {"base": {**base, "repo": {"full_name": "other/project"}}}):
            self.assertFalse(staging_merge("push", event, sha, [{**pr, **change}]))
        with self.assertRaises(ValueError):
            staging_merge("push", event, "b" * 40, [pr])

    def test_staging_checks_all_sites_except_docs_only(self):
        from ci import checks_for
        self.assertEqual({"docs"}, checks_for({"docs"}, True))
        self.assertEqual({"deploy", "sso"}, checks_for({"sso"}, False))
        self.assertEqual({"iam-admin", "file-admin", "sso", "deploy", "browser", "dotnet"},
                         checks_for({"iam-admin"}, True))

    def test_only_successful_non_doc_merge_sets_delivery_output(self):
        from contextlib import redirect_stderr, redirect_stdout
        from io import StringIO
        import json
        import os
        from unittest.mock import patch
        import ci
        sha = "a" * 40
        with TemporaryDirectory() as tmp:
            event = Path(tmp) / "event"
            output = Path(tmp) / "output"
            repo = {"full_name": "org/project"}
            event.write_text(json.dumps({"ref": "refs/heads/staging", "created": False, "forced": False,
                                         "deleted": False, "repository": repo, "after": sha}))
            pulls = Path(tmp) / "pulls"
            pulls.write_text(json.dumps([{"state": "closed", "merged_at": "2026-12-26T12:45:32Z",
                                          "base": {"ref": "staging", "repo": repo}, "merge_commit_sha": sha}]))
            env = dict(CI_MINUTES="", PUBLIC_STANDARD_RUNNER="true", GITHUB_EVENT_NAME="push",
                       BASE_SHA="b" * 40, GITHUB_OUTPUT=str(output), GITHUB_EVENT_PATH=str(event),
                       STAGING_PULLS=str(pulls))
            for selected, error, delivered in [(["docs"], None, False), (["sso"], ValueError(), False),
                                               (["sso"], None, True)]:
                output.write_text("")
                plan = {"baselines": [], "verify": selected}
                with patch.dict(os.environ, env), patch("ci.git", return_value=sha), patch("ci.impact_projects"), \
                        patch("ci.analyze", return_value=plan), patch("ci.run_checks", side_effect=error), \
                        redirect_stderr(StringIO()), redirect_stdout(StringIO()):
                    self.assertEqual(1 if error else 0, ci.main())
                self.assertEqual("deliver=true\n" if delivered else "", output.read_text())

    def test_staging_result_distinguishes_confirmation_failure_and_skip(self):
        import subprocess
        import textwrap
        workflow = (ROOT / ".github/workflows/ci.yml").read_text()
        self.assertIn("\n  staging-result:\n", workflow)
        header, jobs = workflow.split("\njobs:\n")
        verify, jobs = jobs.split("\n  deploy:\n")
        deploy, report = jobs.split("\n  staging-result:\n")
        self.assertNotIn("concurrency:", header)
        self.assertIn("github.ref == 'refs/heads/staging' && github.sha || github.event.pull_request.number || github.ref", verify)
        self.assertIn("cancel-in-progress: true", verify)
        self.assertIn("queue: max", deploy)
        self.assertIn("needs: [verify, deploy]", report)
        self.assertIn("always()", report)
        self.assertIn("github.event_name == 'push' && github.ref == 'refs/heads/staging'", report)
        self.assertIn("permissions: {}", report)
        self.assertNotIn("secrets.", report)
        self.assertNotIn("uses:", report)
        self.assertIn("needs.verify.outputs.source == github.sha", deploy)
        self.assertIn('test "$receipt" = "active=$SOURCE"', deploy)
        self.assertIn('echo "release_confirmed=true" >> "$GITHUB_OUTPUT"', deploy)
        self.assertLess(deploy.index('test "$status" = "active=$SOURCE"'), deploy.index('echo "release_confirmed=true"'))
        self.assertNotIn("confirmed_sha", deploy + report)
        self.assertIn("release_confirmed: ${{ steps.activate.outputs.release_confirmed }}", deploy)
        self.assertIn("RELEASE_CONFIRMED: ${{ needs.deploy.outputs.release_confirmed }}", report)
        shell = textwrap.dedent(report.split("run: |\n")[1])
        sha = "a" * 40
        defaults = dict(VERIFY="success", DELIVERY_EXPECTED="true", DEPLOY="success",
                        RELEASE_CONFIRMED="true", REVISION="current")
        cases = [
            ("部署成功", "notice", {}),
            ("版本未确认", "error", dict(REVISION="")),
            ("版本未确认", "error", dict(RELEASE_CONFIRMED="")),
            ("版本未确认", "error", dict(RELEASE_CONFIRMED="false")),
            ("部署失败", "error", dict(DEPLOY="failure", RELEASE_CONFIRMED="")),
            ("部署未执行", "error", dict(DEPLOY="skipped", RELEASE_CONFIRMED="")),
            ("验证或打包失败", "error", dict(VERIFY="failure", DEPLOY="skipped")),
            ("跳过部署", "notice", dict(DELIVERY_EXPECTED="", DEPLOY="skipped")),
            ("已取消", "notice", dict(VERIFY="cancelled", DEPLOY="skipped")),
            ("已有更新代码", "notice", dict(REVISION="superseded", RELEASE_CONFIRMED="")),
        ]
        for message, level, overrides in cases:
            with self.subTest(message=message), TemporaryDirectory() as tmp:
                summary = Path(tmp) / "summary"
                env = dict(defaults, GITHUB_SHA=sha, GITHUB_STEP_SUMMARY=str(summary),
                           GITHUB_SERVER_URL="https://github.com", GITHUB_REPOSITORY="test/project",
                           GITHUB_RUN_ID="42", GITHUB_RUN_ATTEMPT="2", PRIVATE_KEY="confidential")
                env.update(overrides)
                proc = subprocess.run(["bash", "-eu", "-c", shell], env=env, text=True, capture_output=True)
                self.assertEqual(level == "error", proc.returncode != 0, proc.stderr)
                self.assertIn("::" + level + "::", proc.stdout)
                self.assertIn(message, proc.stdout)
                text = summary.read_text()
                self.assertIn(message, text)
                self.assertIn(sha, text)
                self.assertIn("https://github.com/test/project/actions/runs/42/attempts/2", text)
                self.assertNotIn("confidential", text + proc.stdout + proc.stderr)

    def test_serial_deployment_rechecks_head_before_downloading_or_signing(self):
        import json
        import subprocess
        import textwrap
        workflow = (ROOT / ".github/workflows/ci.yml").read_text()
        deploy = workflow.split("\n  deploy:\n")[1].split("\n  staging-result:")[0]
        self.assertEqual(3, deploy.count("if: steps.revision.outputs.state == 'current'"))
        script = textwrap.dedent(deploy.split("run: |\n", 1)[1].split("      - name:", 1)[0])
        fake_api = """gh() {
          case "$2" in
            */git/ref/heads/staging) echo "$HEAD_SHA" ;;
            */compare/*) echo "$COMPARE" ;;
            *) return 1 ;;
          esac
        }
"""
        sha = "a" * 40
        for head, files, expected in [
            (sha, [], "current"),
            ("b"*40, [{"filename":"guide.md"}], "current"),
            ("b"*40, [{"filename":"app.cs"}], "superseded"),
            ("b"*40, [{"filename":"guide.md", "previous_filename":"app.cs"}], "superseded"),
            ("b"*40, [], None),
            ("invalid", [], None),
        ]:
            with self.subTest(head=head, files=files), TemporaryDirectory() as tmp:
                output = Path(tmp) / "output"
                env = dict(GITHUB_REPOSITORY="org/project", GITHUB_SHA=sha, GITHUB_OUTPUT=str(output),
                           HEAD_SHA=head, COMPARE=json.dumps({"status":"ahead", "files":files}))
                proc = subprocess.run(["bash", "-eu", "-c", fake_api + script], env=env,
                                      text=True, capture_output=True)
                self.assertEqual(expected is not None, proc.returncode == 0, proc.stderr)
                if expected:
                    self.assertEqual("state=" + expected, output.read_text().strip())

    def test_deploy_confirms_only_when_both_server_replies_match(self):
        import subprocess
        import textwrap
        workflow = (ROOT / ".github/workflows/ci.yml").read_text()
        script = workflow.split("          unset url\n", 1)[1].split("\n  staging-result:")[0]
        shell = """set -euo pipefail
peer=(query)
query() { test "$1" = status && echo "$SERVER_STATUS"; }
""" + textwrap.dedent(script)
        source = "1" * 40
        current, previous = "active=" + source, "active=" + "2"*40
        for receipt, status in [
            (current, current), (current, "stage=sso\nstage=iam\nstage=file\n" + current), (current, previous), (previous, current),
            ("", ""), (current, ""), ("", current), (current, previous + "\n" + current)
        ]:
            with self.subTest(receipt=receipt, status=status), TemporaryDirectory() as tmp:
                output = Path(tmp) / "output"
                env = dict(SOURCE=source, receipt=receipt, SERVER_STATUS=status, GITHUB_OUTPUT=str(output))
                proc = subprocess.run(["bash", "-c", shell], env=env, text=True, capture_output=True)
                if receipt == current and status in (current, "stage=sso\nstage=iam\nstage=file\n" + current):
                    self.assertEqual(0, proc.returncode, proc.stderr)
                    self.assertEqual("release_confirmed=true\n", output.read_text())
                else:
                    self.assertNotEqual(0, proc.returncode)
                    self.assertFalse(output.exists())

    def test_three_site_suite_separates_only_opt_in_integrations(self):
        import ci
        import subprocess
        from unittest.mock import patch
        report = {"executed": []}
        with patch.object(subprocess, "run", return_value=subprocess.CompletedProcess([], 0)) as run, \
                patch.object(ci, "verify_results", return_value={"ok": True}):
            ci.run_checks({"dotnet", "browser"}, report)
        command = next(call.args[0] for call in run.call_args_list if call.args[0][:2] == ["dotnet", "test"])
        self.assertIn("NexusSuite!=IsolatedAI", command[command.index("--filter") + 1].split("&"))
        self.assertNotIn("Nexus.Iam.IntegrationTests", command[-1])
        self.assertIn("IsolatedAI", report["separateSuites"])
        self.assertIn("NexusSuite!=IsolatedS3", command[command.index("--filter") + 1].split("&"))
        self.assertIn("IsolatedS3", report["separateSuites"])
