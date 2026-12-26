"""A loopback browser tunnel through a separate site-only SSH key."""
import socketserver
import subprocess
import tempfile
from pathlib import Path

from cloud import locations
from preflight import pinned_command
from projects import InventoryError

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


def verify_sites(folder: Path) -> None:
    """Require normal CA, expiry and hostname validation and independent site keys."""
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


def browser() -> None:
    import sys
    import time

    from firefox_profile import APP

    _, folder = locations()
    firefox = APP / "firefox"
    if not firefox.is_file():
        raise InventoryError("缺少 Playwright Firefox 1495，参见 deploy/README.md")
    with tempfile.TemporaryDirectory() as tmp:
        profile = Path(tmp) / "profile"
        root = Path(__file__).resolve().parent
        subprocess.run([sys.executable, "-I", "-B", "-S", root / "firefox_profile.py", profile,
                        folder / "private-ca.crt"], check=True)
        (profile / "user.js").write_text(
            'user_pref("network.proxy.type", 0);\n'
            'user_pref("network.dns.disableIPv6", true);\n'
            'user_pref("network.dns.localDomains", "iam.localhost,sso.localhost,file.localhost");\n'
            'user_pref("browser.shell.checkDefaultBrowser", false);\n'
            'user_pref("signon.rememberSignons", false);\n'
            'user_pref("browser.aboutwelcome.enabled", false);\n')
        tunnel = subprocess.Popen([sys.executable, "-I", "-B", "-S", root, "private-site"])
        try:
            deadline = time.monotonic() + 20
            while True:
                if tunnel.poll() is not None:
                    raise InventoryError("无法打开本地隧道，请检查 SSH 出口和 18443 端口")
                try:
                    verify_sites(folder)
                    break
                except ConnectionRefusedError:
                    if time.monotonic() >= deadline:
                        raise InventoryError("本地隧道未就绪") from None
                    time.sleep(0.3)
            subprocess.run([firefox, "-no-remote", "-profile", profile,
                            "https://iam.localhost:18443/"], check=True)
        finally:
            if tunnel.poll() is None:
                import signal
                tunnel.send_signal(signal.SIGINT)
                tunnel.wait(timeout=10)
