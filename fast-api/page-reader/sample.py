"""Deterministic synthetic material for the isolated File demo."""
import sys

import pymupdf as pdf


def sample(kind: str) -> bytes:
    with pdf.open() as doc:
        if kind == "pdf":
            for number in range(1, 33):
                page = doc.new_page(width=480, height=320)
                page.insert_text((30, 40), f"V3 / {number}", fontsize=16)
            page.insert_text((30, 90), "E002 上限为 85℃。", fontname="china-s", fontsize=20)
            page.insert_text((30, 150), "E001 上限为 75℃。", fontname="china-s", fontsize=20)
            return doc.tobytes(no_new_id=True)
        page = doc.new_page(width=300, height=60)
        page.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
        return page.get_pixmap(dpi=288).tobytes(kind)


if __name__ == "__main__":
    sys.stdout.buffer.write(sample(sys.argv[1]))
