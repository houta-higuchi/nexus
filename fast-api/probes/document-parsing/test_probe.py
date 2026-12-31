import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import pymupdf


class DocumentProbe(unittest.TestCase):
    def setUp(self) -> None:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)

    def run_probe(self, source: Path) -> dict:
        result = subprocess.run(
            [sys.executable, "probe.py", source], text=True, capture_output=True, timeout=30
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        report = json.loads(result.stdout)
        print(report, flush=True)
        self.assertGreater(report["peakMiB"], 0)
        self.assertGreater(report["ms"], 0)
        return report

    def test_mixed_and_rotated_page_coordinates(self) -> None:
        source = self.folder / "manual.pdf"
        with pymupdf.open() as scan, pymupdf.open() as doc:
            strip = scan.new_page(width=300, height=60)
            strip.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
            page = doc.new_page(width=400, height=300)
            page.insert_text((40, 55), "MX-10", fontsize=20)
            page.insert_image((40, 120, 340, 180), pixmap=strip.get_pixmap(dpi=288))
            rotated = doc.new_page(width=400, height=300)
            rotated.insert_text((40, 100), "E002 85 V", fontsize=20)
            rotated.set_rotation(90)
            doc.save(source)

        blocks = self.run_probe(source)["blocks"]
        self.assertEqual(
            [(b["page"], b["kind"], b["text"]) for b in blocks],
            [(1, "text", "MX-10"), (1, "ocr", "E001 75.5 kPa"), (2, "text", "E002 85 V")],
        )
        # Display coordinates, in points from the top left after page rotation.
        for b, (x, y) in zip(blocks, [(50, 50), (80, 150), (210, 65)], strict=True):
            left, top, right, bottom = b["rect"]
            self.assertTrue(left < x < right and top < y < bottom)
            self.assertLess((right - left) * (bottom - top), 10000)

    def test_formula_cache_and_source_rows(self) -> None:
        import xlsxwriter

        source = self.folder / "readings.xlsx"
        with xlsxwriter.Workbook(source) as workbook:
            sheet = workbook.add_worksheet("压力")
            sheet.write_row("A1", ["编号", "读数", "单位", "双倍值"])
            for row, cache in [(2, 151), (4, ""), (5, 171)]:
                sheet.write_row(f"A{row}", ["E001", 75.5, "kPa"])
                sheet.write_formula(f"D{row}", f"=B{row}*2", None, cache)

        result = self.run_probe(source)
        self.assertEqual(result["sheet"], "压力")
        self.assertEqual(result["rows"], [
            [2, "E001", 75.5, "kPa", "D2", "=B2*2", 151, "verified"],
            [4, "E001", 75.5, "kPa", "D4", "=B4*2", None, "missing"],
            [5, "E001", 75.5, "kPa", "D5", "=B5*2", 171, "stale"],
        ])

    def test_large_csv_keeps_source_line(self) -> None:
        source = self.folder / "events.csv"
        with source.open("w", encoding="utf8", newline="") as out:
            out.write("id,alarm,reading,unit\n")
            for number in range(1, 500_000):
                out.write(f"{number},E002,45.0,kPa\n")
            out.write("500000,E001,75.5,kPa\n")
        result = self.run_probe(source)
        self.assertEqual(result["count"], 500_000)
        self.assertEqual(result["last"], [500_001, "500000", "E001", "75.5", "kPa"])

    def test_size_limit_and_unsupported_format_are_distinct(self) -> None:
        source = self.folder / "oversize.csv"
        with source.open("wb") as out:
            out.truncate(16 * 1024**2 + 1)
        self.assertEqual(self.run_probe(source)["error"], "file_too_large")
        legacy = self.folder / "legacy.xls"
        legacy.touch()
        self.assertEqual(self.run_probe(legacy)["error"], "unsupported")

    def test_sheet_expansion_is_bounded(self) -> None:
        from zipfile import ZIP_DEFLATED, ZipFile

        source = self.folder / "expanded.xlsx"
        with ZipFile(source, "w", ZIP_DEFLATED) as archive:
            for number in range(17):
                archive.writestr(f"xl/worksheets/sheet{number}.xml", b" " * 1024**2)
        self.assertEqual(self.run_probe(source)["error"], "expanded_too_large")
