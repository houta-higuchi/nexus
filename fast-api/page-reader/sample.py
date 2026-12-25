"""Deterministic synthetic material for the isolated File demo."""
import base64
import json
import sys

import pymupdf as pdf


def sample(kind: str, version: int = 3, limit: int = 75) -> bytes:
    with pdf.open() as doc:
        if kind == "pdf":
            for number in range(1, 33):
                page = doc.new_page(width=480, height=320)
                page.insert_text((30, 40), f"V{version} / {number}", fontsize=16)
            page.insert_text((30, 90), "E002 上限为 85℃。", fontname="china-s", fontsize=20)
            page.insert_text((30, 150), f"E001 上限为 {limit}℃。", fontname="china-s", fontsize=20)
            return doc.tobytes(no_new_id=True)
        page = doc.new_page(width=300, height=60)
        page.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
        return page.get_pixmap(dpi=288).tobytes(kind)


if __name__ == "__main__":
    if sys.argv[1] == "bundle":
        files = {
            "pdf/v2": sample("pdf", 2, 60),
            "pdf/v3": sample("pdf"),
            "pdf/v4": sample("pdf", 4, 80),
            "private/v3": sample("pdf", 3, 95),
            "png/v3": sample("png"),
            "jpeg/v3": sample("jpeg"),
        }
        print(json.dumps({key: base64.b64encode(data).decode("ascii") for key, data in files.items()}))
    else:
        sys.stdout.buffer.write(sample(sys.argv[1]))
