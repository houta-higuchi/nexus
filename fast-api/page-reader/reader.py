"""Bounded, local page extraction. Coordinates use the displayed page."""
import base64
import json
import sys

import pymupdf as pdf


def reading_order(lines: list[dict]) -> list[dict]:
    # Split at whitespace spanning all rows. A full-width heading starts its own band.
    if len(lines) < 2:
        return lines
    ordered = sorted(lines, key=lambda b: b["box"].x0)
    right = ordered[0]["box"].x1
    for i, item in enumerate(ordered[1:], 1):
        box = item["box"]
        if box.x0 - right > box.height:
            return reading_order(ordered[:i]) + reading_order(ordered[i:])
        right = max(right, box.x1)
    rows = sorted(lines, key=lambda b: (b["box"].y0, b["box"].x0))
    bottom = rows[0]["box"].y1
    for i, item in enumerate(rows[1:], 1):
        if item["box"].y0 > bottom:
            return reading_order(rows[:i]) + reading_order(rows[i:])
        bottom = max(bottom, item["box"].y1)
    return rows


def checked_images(page: pdf.Page) -> list[dict]:
    images = page.get_image_info()
    if (sum(i["width"] * i["height"] for i in images) > 16_000_000
            or max(page.rect.width, page.rect.height) > 16_384):
        raise ValueError("oversized page")
    return images


def render(page: pdf.Page) -> bytes:
    zoom = min(2, 1600 / max(page.rect.width, page.rect.height))
    return page.get_pixmap(matrix=pdf.Matrix(zoom, zoom)).tobytes("png")


def extract(page: pdf.Page, *, allow_ocr: bool, preview: bool) -> dict:
    images = checked_images(page)
    use_ocr = allow_ocr and bool(images)
    text_page = (page.get_textpage_ocr(language="eng+chi_sim", full=False)
                 if use_ocr else page.get_textpage())
    lines = []
    coverage = "none"
    for block in text_page.extractDICT()["blocks"]:
        for line in block.get("lines", []):
            spans = line["spans"]
            text = "".join(s["text"] for s in spans).strip()
            if not text:
                continue
            box = pdf.Rect(line["bbox"])
            method = "ocr" if any(s["font"] == "GlyphLessFont" for s in spans) else "text"
            if method == "text" and any(s["alpha"] == 0 for s in spans):
                continue
            displayed = box * page.rotation_matrix
            if not allow_ocr and (method == "ocr" or "\ufffd" in text or displayed.is_empty
                                  or not page.rect.contains(displayed)):
                coverage = "unreliable"
                continue
            if any(item["text"] == text and abs(item["box"] & box) >= 0.7 * abs(box)
                   for item in lines):
                continue
            if len(lines) >= 512 or len(text) > 1024:
                raise ValueError("oversized text")
            lines.append({"text": text, "box": box, "method": method})
    blocks = reading_order(lines)
    for item in blocks:
        rect = item.pop("box") * page.rotation_matrix
        if not rect.is_empty and page.rect.contains(rect):
            item["rect"] = [rect.x0 / page.rect.width, rect.y0 / page.rect.height,
                            rect.x1 / page.rect.width, rect.y1 / page.rect.height]
    if not allow_ocr:
        # Without visual analysis we cannot safely classify an image as decoration.
        if images and not blocks:
            coverage = "scan"
        elif images or page.get_cdrawings():
            coverage = "graphics"
    result = {"blocks": blocks, "coverage": coverage}
    if preview:
        result["preview"] = base64.b64encode(render(page)).decode("ascii")
    return result


MAX_INPUT = 16 * 1024**2
MAGIC = {"application/pdf": b"%PDF-", "image/png": b"\x89PNG\r\n\x1a\n", "image/jpeg": b"\xff\xd8\xff"}


def parse(mime: str, data: bytes, *, ocr_probe: bool = False, preview: bool = True) -> list[dict]:
    if mime not in MAGIC or len(data) > MAX_INPUT or not data.startswith(MAGIC[mime]):
        raise ValueError("invalid input")
    if mime != "application/pdf":
        with pdf.open(stream=data, filetype=mime.split("/")[1]) as image:
            if image.page_count != 1:
                raise ValueError("invalid image")
            data = image.convert_to_pdf()
    with pdf.open(stream=data, filetype="pdf") as doc:
        if doc.needs_pass or not 1 <= doc.page_count <= 128:
            raise ValueError("invalid document")
        pages = []
        for page in doc:
            pages.append(extract(page, allow_ocr=mime != "application/pdf" or ocr_probe, preview=preview))
            if preview and sum(len(p["preview"]) for p in pages) > 12 * 1024**2:
                raise ValueError("oversized preview")
        return pages


if __name__ == "__main__":
    pdf.TOOLS.mupdf_display_errors(False)
    pdf.TOOLS.mupdf_display_warnings(False)
    try:
        data = sys.stdin.buffer.read(MAX_INPUT + 1)
        if sys.argv[1] == "pdf-page":
            number = int(sys.argv[2])
            if len(data) > MAX_INPUT or not data.startswith(b"%PDF-"):
                raise ValueError("invalid input")
            with pdf.open(stream=data, filetype="pdf") as doc:
                if doc.needs_pass or not 1 <= number <= doc.page_count <= 128:
                    raise ValueError("invalid page")
                page = doc[number - 1]
                checked_images(page)
                sys.stdout.buffer.write(render(page))
        else:
            text_only = sys.argv[1] == "pdf-text"
            pages = parse("application/pdf" if text_only else sys.argv[1], data, preview=not text_only)
            json.dump(pages, sys.stdout, allow_nan=False)
    except Exception:
        sys.exit(1)
