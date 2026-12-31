import subprocess
import unittest

from analysis import analyze, verify_image


class AnalysisTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.image = verify_image()

    def execute(self, code: str, **options) -> dict:
        result = analyze(self.image, "lab", code, [{"a": 39}, {"a": 3}], **options)
        containers = subprocess.check_output(
            ["docker", "ps", "-aq", "--filter", "label=nexus.analysis"],
            timeout=30,
        )
        self.assertEqual(containers, b"")
        return result

    def test_read_only_offline_fresh_and_no_credentials(self) -> None:
        for _ in range(2):
            result = self.execute("""
import errno, os, socket
assert not os.environ and os.getuid() == 65534
assert not os.path.exists('/var/run/docker.sock')
assert not os.path.exists('/Users') and not os.path.exists('/host')
assert not os.listdir('/work')
open('/work/marker', 'x').write('private')
try:
    open(INPUT, 'w')
except OSError as error:
    assert error.errno in {errno.EPERM, errno.EACCES, errno.EROFS}
else:
    raise AssertionError()
with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
    try:
        sock.connect(('192.0.2.1', 9))
    except OSError as error:
        assert error.errno == errno.ENETUNREACH
    else:
        raise AssertionError()
rows = json.load(open(INPUT))
export({'metrics': {'total': sum(row['a'] for row in rows)}, 'rows': [1, 2]})
""")
            self.assertEqual(result, {
                "reason": "success", "image": self.image,
                "data": {"metrics": {"total": 42}, "rows": [1, 2]},
            })

    def test_enforces_limits_and_discards_partial_results(self) -> None:
        for code, reason in [
            ("while True: pass", "cpu_limit"),
            ("import time; time.sleep(120)", "time_limit"),
            ("x = bytearray(128 * 1024 * 1024)", "memory_limit"),
            ("import os, time\nfor _ in range(8):\n if not os.fork(): time.sleep(120)", "process_limit"),
            ("open('/work/x', 'wb').write(bytes(2 * 1024 * 1024))", "disk_limit"),
            ("print('x' * 20000)", "output_limit"),
            ("raise ValueError('private')", "failed"),
        ]:
            with self.subTest(reason=reason):
                self.assertEqual(self.execute(code), {"reason": reason})

    def test_classifies_only_repairable_errors_without_details(self) -> None:
        for code, reason in [
            ("if", "syntax_error"),
            ("'private' + 1", "type_error"),
            ("raise PermissionError('private')", "failed"),
        ]:
            with self.subTest(reason=reason):
                self.assertEqual(self.execute(code), {"reason": reason})

    def test_cancellation_frees_tenant_slot(self) -> None:
        from concurrent.futures import ThreadPoolExecutor
        from threading import Event

        cancel = Event()
        with ThreadPoolExecutor(max_workers=1) as pool:
            pending = pool.submit(self.execute, "import time; time.sleep(120)", cancel=cancel)
            try:
                self.wait_for_job()
                result = analyze(self.image, "lab", "pass", [])
                self.assertEqual(result, {"reason": "concurrency_limit"})
            finally:
                cancel.set()
            self.assertEqual(pending.result(), {"reason": "cancelled"})
        self.assertEqual(self.execute("raise RuntimeError()"), {"reason": "failed"})

    def wait_for_job(self) -> None:
        from time import sleep
        for _ in range(30):
            if subprocess.check_output(["docker", "ps", "-q", "--filter", "label=nexus.analysis"]):
                return
            sleep(0.2)
        self.fail("analysis did not start")

    def test_rejects_invalid_exports(self) -> None:
        for code in [
            "export(data, path='../result.json')",
            "export(data, media_type='text/html')",
            "export({'metrics': {'total': 'x'}, 'rows': [1]})",
            "export({'metrics': {'total': 1}, 'rows': [1]*1025})",
            "export(data); export(data)",
        ]:
            with self.subTest(code=code):
                prefix = "data = {'metrics': {'total': 1}, 'rows': [1]}\n"
                self.assertEqual(self.execute(prefix + code), {"reason": "invalid_output"})

    def test_unapproved_image_is_unavailable(self) -> None:
        self.assertEqual(analyze("sha256:" + "0" * 64, "lab", "pass", []),
                         {"reason": "unavailable"})
