"""Initialize an empty macOS Playwright Firefox profile using that build's own NSS."""
import ctypes as c
import sys
from pathlib import Path
from typing import Any

APP = Path.home() / "Library/Caches/ms-playwright/firefox-1495/firefox/Nightly.app/Contents/MacOS"


def initialize(profile: Path, certificate: Path) -> None:
    # Never import trust into an existing browser profile. NSS lives in this helper process only.
    profile.mkdir(mode=0o700)
    ca = certificate.read_bytes()
    glue = c.CDLL(str(APP / "libmozglue.dylib"), mode=c.RTLD_GLOBAL)
    nss = c.CDLL(str(APP / "libnss3.dylib"))
    pointer, string, integer = c.c_void_p, c.c_char_p, c.c_int

    def call(name: str, result: Any, types: list[Any], *args: Any) -> Any:
        function = getattr(nss, name)
        function.restype = result
        function.argtypes = types
        value = function(*args)
        if (result is pointer and not value) or (result is integer and value):
            raise ValueError(name)
        return value

    call("NSS_InitReadWrite", integer, [string], ("sql:" + str(profile.resolve())).encode())
    db = call("CERT_GetDefaultCertDB", pointer, [])
    cert = call("CERT_DecodeCertFromPackage", pointer, [string, integer], ca, len(ca))
    slot = call("PK11_GetInternalKeySlot", pointer, [])
    if nss.PK11_NeedUserInit(pointer(slot)):
        call("PK11_InitPin", integer, [pointer, string, string], slot, None, b"")
    name = b"Nexus Private"
    call("PK11_ImportCert", integer, [pointer, pointer, c.c_ulong, string, integer], slot, cert, 0, name, 0)
    call("CERT_DestroyCertificate", None, [pointer], cert)
    stored = call("CERT_FindCertByNickname", pointer, [pointer, string], db, name)
    flags = (c.c_uint * 3)()
    call("CERT_DecodeTrustString", integer, [pointer, string], c.byref(flags), b"C,,")
    call("CERT_ChangeCertTrust", integer, [pointer, pointer, pointer], db, stored, c.byref(flags))
    call("CERT_DestroyCertificate", None, [pointer], stored)
    call("PK11_FreeSlot", None, [pointer], slot)
    call("NSS_Shutdown", integer, [])
    del glue


if __name__ == "__main__":
    initialize(Path(sys.argv[1]), Path(sys.argv[2]))
