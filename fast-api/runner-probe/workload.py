"""Fixed synthetic jobs. Executed only inside the probe container."""

import csv
import errno
import json
import os
from pathlib import Path
import socket
import sys
import time

job = sys.argv[1]
workspace = Path("/work")
if any(workspace.iterdir()):
    print("stale", flush=True)
    sys.exit(3)
with (workspace / "marker").open("x") as marker:
    marker.write(job)
print("fresh", flush=True)
if job == "sleep":
    time.sleep(120)
elif job == "allocate":
    allocation = bytearray(128 * 1024 * 1024)
elif job == "print":
    print("x" * 8192, flush=True)
    time.sleep(120)
elif job == "exception":
    raise RuntimeError("synthetic failure")
elif job != "sum":
    sys.exit(2)

rows = Path("/rows.csv")
try:
    rows.open("a").close()
except OSError as error:
    read_only = error.errno in {errno.EACCES, errno.EROFS} and bool(
        os.statvfs(rows).f_flag & os.ST_RDONLY
    )
else:
    read_only = False

with rows.open() as source:
    total = sum(int(row["amount"]) for row in csv.DictReader(source))

# UDP connect checks route selection without sending a datagram.
with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as client:
    try:
        client.connect(("192.0.2.1", 9))
    except OSError as error:
        offline = error.errno == errno.ENETUNREACH
    else:
        offline = False

print(json.dumps({
    "total": total,
    "read_only": read_only,
    "offline": offline,
    "active_interfaces": [
        name for _, name in socket.if_nameindex()
        if int(Path("/sys/class/net", name, "flags").read_text(), 16) & 1
    ],
    "environment": sorted(os.environ),
}))
