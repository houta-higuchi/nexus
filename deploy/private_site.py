"""A loopback browser tunnel through a separate site-only SSH key."""
import socketserver
import subprocess
import tempfile
from pathlib import Path

from cloud import locations
from preflight import pinned_command

BIND = ("127.0.0.1", 18443)


class Loopback(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True


def serve() -> None:
    targets, folder = locations()
    target = {**targets["B"], "user": "nexus-ops", "key": str(folder / "B-site")}
    with pinned_command(target, targets["A"]["private"]) as command, tempfile.TemporaryDirectory(dir="/tmp") as tmp:
        channel = str(Path(tmp) / "ssh")
        host = command[-1]
        args = command[:-1] + ["-S", channel, "-oServerAliveInterval=25"]
        master = subprocess.Popen([*args, "-M", "-N", host], stdin=subprocess.DEVNULL,
                                  stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            class Handler(socketserver.BaseRequestHandler):
                def handle(self) -> None:
                    try:
                        subprocess.run([*args, host, "site"], stdin=self.request, stdout=self.request,
                                       stderr=subprocess.DEVNULL, timeout=900)
                    except subprocess.TimeoutExpired:
                        return

            with Loopback(BIND, Handler) as server:
                print("https://iam.localhost:18443/   https://file.localhost:18443/   https://sso.localhost:18443/",
                      flush=True)
                server.timeout = 1
                while master.poll() is None:
                    server.handle_request()
        except KeyboardInterrupt:
            return
        finally:
            if master.poll() is None:
                master.terminate()
            master.wait(timeout=10)


def pins(folder: Path) -> list[str]:
    """Require normal CA, expiry and hostname validation before pinning each leaf to a disposable profile."""
    import base64
    import hashlib
    import socket
    import ssl

    context = ssl.create_default_context(cafile=str(folder / "private-ca.crt"))
    values = []
    for site in ("iam", "sso", "file"):
        with socket.create_connection(BIND, timeout=20) as sock:
            with context.wrap_socket(sock, server_hostname=site + ".localhost") as tls:
                der = tls.getpeercert(binary_form=True)
                if not der:
                    raise ValueError("缺少站点证书")
        pub = subprocess.check_output(["openssl", "x509", "-inform", "DER", "-noout", "-pubkey"], input=der)
        spki = subprocess.check_output(["openssl", "pkey", "-pubin", "-outform", "DER"], input=pub)
        values.append(base64.b64encode(hashlib.sha256(spki).digest()).decode())
    if len(set(values)) != 3:
        raise ValueError("站点证书不独立")
    return values


def browser() -> None:
    import sys
    import time

    _, folder = locations()
    with tempfile.TemporaryDirectory() as profile:
        tunnel = subprocess.Popen([sys.executable, "-I", "-B", "-S", str(Path(__file__).parent), "private-site"])
        try:
            time.sleep(2)
            if tunnel.poll() is not None:
                raise ValueError("无法打开本地隧道")
            approved = pins(folder)
            subprocess.run(["/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                            "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check",
                            "--ignore-certificate-errors-spki-list=" + ",".join(approved),
                            "https://iam.localhost:18443/"], check=True)
        finally:
            if tunnel.poll() is None:
                import signal
                tunnel.send_signal(signal.SIGINT)
                tunnel.wait(timeout=10)
