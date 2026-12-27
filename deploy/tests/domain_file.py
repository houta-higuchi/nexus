"""Exercise File through the offline three-site entry with a single persistent disk root."""
from contextlib import ExitStack
from uuid import uuid4

from domain_entry_integration import NAMES, request
from domain_sso import Sites


def check_ingress(sites):
    files = "/api/file/files"
    uploads = "/api/file/uploads"
    session = uploads + "/" + str(uuid4())
    part = session + "/parts/1"
    host = NAMES[3]
    # Stop after the first KiB. Only a streaming route can already return the gateway's 401.
    # The other routes must reject the declared length at the edge, before proxying.
    mib = 1024 * 1024
    for method, path, size, expected in (
        ("POST", files, 32 * mib, 401), ("PUT", part, 32 * mib, 401),
        ("POST", files, 32 * mib + 1, 413), ("PUT", part, 32 * mib + 1, 413),
        ("PUT", files, mib + 1, 413), ("POST", part, mib + 1, 413),
        ("POST", uploads, mib + 1, 413), ("POST", session + "/complete", mib + 1, 413),
    ):
        headers = {"Origin": "https://" + host, "X-Nexus-CSRF": "1", "Content-Length": str(size)}
        status, _, _ = request(host, path, method, port=sites.port, context=sites.context,
                               body=b"a" * 1024, headers=headers)
        if status != expected:
            raise AssertionError(f"{method} {size}: expected {expected}, received {status}")
    print("File: both streaming writes 401, six oversized requests 413", flush=True)


if __name__ == "__main__":
    with ExitStack() as resources:
        sites = Sites(resources)
        sites.prepare()
        sites.switch(True)
        sites.browser("prepare", "domain_file.cjs")
        sites.switch(False)
        check_ingress(sites)
        sites.browser("transfer", "domain_file.cjs")
