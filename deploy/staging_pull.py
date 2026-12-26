"""Read a signed GitHub Actions artifact in bounded ranges without forwarding credentials."""
from __future__ import annotations

import concurrent.futures
import http.client
import re
import shutil
import ssl
import tempfile
import time
import zipfile
from pathlib import Path
from typing import BinaryIO

from cloud_host import require
from cloud_receive import checksum


def endpoint(url: str) -> tuple[str, str]:
    match = re.fullmatch(r"https://([a-z0-9]{3,24}[.]blob[.]core[.]windows[.]net)(/[A-Za-z0-9._%/:?&=+,-]+)", url)
    if not match:
        raise ValueError("unexpected artifact endpoint")
    return match[1], match[2]


def read_range(host: str, path: str, start: int, end: int, size: int, output: BinaryIO) -> None:
    for attempt in range(3):
        conn = http.client.HTTPSConnection(host, timeout=60)
        try:
            conn.request("GET", path, headers={"Range": f"bytes={start}-{end}"})
            response = conn.getresponse()
            require(response.status == 206 and response.getheader("Content-Range") == f"bytes {start}-{end}/{size}")
            require(response.length == end - start + 1)
            output.seek(start)
            while start <= end:
                block = response.read(min(65536, end - start + 1))
                if not block:
                    raise EOFError()
                require(output.write(block) == len(block))
                start += len(block)
            return
        except ssl.SSLCertVerificationError:
            raise
        except (ConnectionError, TimeoutError, EOFError, http.client.IncompleteRead):
            if attempt == 2:
                raise
            time.sleep(1)
        finally:
            conn.close()


def download(archive: Path, url: str, size: int, digest: str, workers: int = 48) -> None:
    host, path = endpoint(url)
    with archive.open("xb") as out:
        out.truncate(size)
    count = min(workers, size)

    def part(index: int) -> None:
        with archive.open("r+b") as handle:
            read_range(host, path, index * size // count, (index + 1) * size // count - 1, size, handle)

    with concurrent.futures.ThreadPoolExecutor(count) as pool:
        list(pool.map(part, range(count)))
    require(checksum(archive) == "sha256:" + digest)


def unpack(archive: Path, target: Path, source: str, length: int) -> None:
    with zipfile.ZipFile(archive) as bundle:
        require(sorted(bundle.namelist()) == ["SHA256SUMS", "built.json", "commit", "delivery.tar.gz"])
        require(bundle.getinfo("commit").file_size <= 41 and bundle.read("commit").strip() == source.encode())
        require(bundle.getinfo("delivery.tar.gz").file_size == length)
        with bundle.open("delivery.tar.gz") as reader, target.open("xb") as output:
            shutil.copyfileobj(reader, output, 1024 * 1024)


def fetch(row: bytes, target: Path, source: str, length: int) -> None:
    match = re.fullmatch(rb"([1-9][0-9]{0,9}) ([a-f0-9]{64}) ([!-~]{1,4096})\n", row)
    if not match or not length <= int(match[1]) <= length + 1024 ** 2:
        raise ValueError("invalid artifact metadata")
    size, digest, url = int(match[1]), match[2].decode(), match[3].decode()
    with tempfile.TemporaryDirectory(dir=target.parent) as folder:
        archive = Path(folder) / "bundle.zip"
        download(archive, url, size, digest)
        unpack(archive, target, source, length)
