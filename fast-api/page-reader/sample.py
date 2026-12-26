"""Deterministic synthetic material for the isolated File demo."""
import base64
import json
import sys

import pymupdf as pdf


PDF_KINDS = ("pdf", "logo", "photo", "drawing", "partial", "scan")


def picture(kind: str) -> bytes:
    # Synthetic raster fixtures, including a number that must never become evidence.
    with pdf.open() as art:
        page = art.new_page(width=480, height=320)
        if kind in ("partial", "scan"):
            page.insert_text((30, 90), "E001 95 C", fontsize=30)
        elif kind == "logo":
            page.insert_text((30, 200), "NX", fontsize=150)
        else:
            page.draw_rect((30, 130, 420, 280), fill=(0.4, 0.6, 0.8))
            page.draw_circle((240, 130), 80, fill=(0.8, 0.6, 0.4))
            page.insert_text((60, 250), "E001 95 C", fontsize=28)
        return page.get_pixmap().tobytes("jpeg")


def sample(kind: str, version: int = 3, limit: int = 75, *, heading: str = "") -> bytes:
    with pdf.open() as doc:
        if kind == "scan":
            page = doc.new_page(width=480, height=320)
            page.insert_image(page.rect, stream=picture(kind))
            return doc.tobytes(no_new_id=True)
        if kind in PDF_KINDS:
            for number in range(1, 33):
                page = doc.new_page(width=480, height=320)
                page.insert_text((30, 40), f"V{version} / {number}", fontsize=16)
            page.insert_text((30, 90), "E002 上限为 85℃。", fontname="china-s", fontsize=20)
            page.insert_text((30, 150), f"E001 上限为 {limit}℃。", fontname="china-s", fontsize=20)
            if heading:
                page.insert_text((30, 210), heading, fontname="china-s", fontsize=20)
            if kind == "drawing":
                page.draw_line((30, 240), (300, 240))
                page.draw_circle((310, 240), 10)
            elif kind == "photo":
                page.insert_image((270, 80, 465, 210), stream=picture(kind))
            elif kind == "logo":
                page.insert_image((420, 10, 460, 37), stream=picture(kind))
            elif kind == "partial":
                scan = doc.new_page(width=480, height=320)
                scan.insert_image(scan.rect, stream=picture(kind))
            return doc.tobytes(no_new_id=True)
        page = doc.new_page(width=300, height=60)
        page.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
        return page.get_pixmap(dpi=288).tobytes(kind)


if __name__ == "__main__":
    if sys.argv[1] == "bundle":
        files = {
            "pdf/v1": sample("pdf", 1, 50),
            "pdf/v2": sample("pdf", 2, 60),
            **{kind + "/v3": sample(kind) for kind in PDF_KINDS},
            "pdf/v4": sample("pdf", 4, 80),
            "pdf/v5": sample("pdf", 5, 55),
            "private/v3": sample("pdf", 3, 95, heading="E001 上限是多少"),
            "png/v3": sample("png"),
            "jpeg/v3": sample("jpeg"),
        }
        print(json.dumps({key: base64.b64encode(data).decode("ascii") for key, data in files.items()}))
    else:
        sys.stdout.buffer.write(sample(sys.argv[1]))
