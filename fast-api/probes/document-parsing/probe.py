"""Run one synthetic fixture per process so peak RSS is independent."""

import csv
import json
import resource
import sys
import time
from pathlib import Path
from zipfile import ZipFile

MAX_BYTES = 16 * 1024**2


def read_pdf(source: Path) -> dict:
    import pymupdf

    blocks = []
    with pymupdf.open(source) as doc:
        for number, page in enumerate(doc, 1):
            text = page.get_textpage_ocr(language="eng", full=False)
            for block in text.extractDICT(sort=True)["blocks"]:
                for line in block["lines"]:
                    spans = line["spans"]
                    rect = pymupdf.Rect(line["bbox"]) * page.rotation_matrix
                    blocks.append({
                        "page": number,
                        "kind": "ocr" if spans[0]["font"] == "GlyphLessFont" else "text",
                        "text": "".join(span["text"] for span in spans).strip(),
                        "rect": [round(coord, 1) for coord in rect],
                    })
    return {"blocks": blocks}


def read_sheet(source: Path) -> dict:
    from openpyxl import load_workbook

    sheet = load_workbook(source, keep_links=False).active
    cached = load_workbook(source, data_only=True, keep_links=False).active
    rows = []
    for code, value, unit, formula in sheet.iter_rows(min_row=2, max_col=4):
        if code.value is None:
            continue
        stored = cached[formula.coordinate].value
        # Only this synthetic formula is checkable. Never evaluate arbitrary cells.
        if stored is None:
            status = "missing"
        elif formula.value != f"=B{value.row}*2":
            status = "unknown"
        else:
            status = "verified" if stored == value.value * 2 else "stale"
        rows.append([code.row, code.value, value.value, unit.value,
                     formula.coordinate, formula.value, stored, status])
    return {"sheet": sheet.title, "rows": rows}


def probe(source: Path) -> dict:
    if source.stat().st_size > MAX_BYTES:
        return {"error": "file_too_large"}
    if source.suffix == ".pdf":
        return read_pdf(source)
    if source.suffix == ".xlsx":
        with ZipFile(source) as archive:
            if sum(entry.file_size for entry in archive.infolist()) > MAX_BYTES:
                return {"error": "expanded_too_large"}
        return read_sheet(source)
    if source.suffix == ".csv":
        with source.open(encoding="utf8", newline="") as stream:
            reader = csv.reader(stream)
            next(reader)
            count, last = 0, None
            for row in reader:
                count += 1
                last = [reader.line_num, *row]
        return {"count": count, "last": last}
    return {"error": "unsupported"}


if __name__ == "__main__":
    path = Path(sys.argv[1])
    start = time.perf_counter()
    result = probe(path)
    elapsed = time.perf_counter() - start
    rss = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
    print(json.dumps({
        "file": path.name, "bytes": path.stat().st_size,
        "ms": round(elapsed * 1000, 3),
        "peakMiB": round(rss / (2**20 if sys.platform == "darwin" else 1024), 2),
        **result,
    }))
