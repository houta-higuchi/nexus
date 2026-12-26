import base64
import json
import subprocess
import sys
import unittest
from unittest.mock import patch

import pymupdf

from reader import parse
from sample import sample


class Reader(unittest.TestCase):
    def test_demo_files_exist_before_worker_claims_a_task(self) -> None:
        files = json.loads(subprocess.check_output(
            [sys.executable, "-I", "sample.py", "bundle"], timeout=30,
        ))
        for key, header, limit in [
            ("pdf/v1", "V1", 50), ("pdf/v2", "V2", 60), ("pdf/v3", "V3", 75),
            ("pdf/v4", "V4", 80), ("pdf/v5", "V5", 55), ("private/v3", "V3", 95),
        ]:
            with pymupdf.open(stream=base64.b64decode(files[key]), filetype="pdf") as doc:
                lines = doc[31].get_text()
                self.assertIn(f"{header} / 32", lines)
                self.assertIn(f"E001 上限为 {limit}℃。", lines)
                self.assertIn("E002 上限为 85℃。", lines)
                self.assertEqual("E001 上限是多少" in lines, key == "private/v3")

    def test_pdf_coverage_never_calls_ocr(self) -> None:
        for kind, last_page in [("pdf", "none"), ("logo", "graphics"), ("photo", "graphics"),
                                ("drawing", "graphics"), ("partial", "scan"), ("scan", "scan")]:
            with self.subTest(kind=kind), patch.object(pymupdf.Page, "get_textpage_ocr") as ocr:
                pages = parse("application/pdf", sample(kind))
                ocr.assert_not_called()
                self.assertEqual(pages[-1]["coverage"], last_page)
                if last_page == "scan":
                    self.assertEqual(pages[-1]["blocks"], [])
                if kind != "scan":
                    self.assertEqual([b["text"] for b in pages[31]["blocks"]],
                                     ["V3 / 32", "E002 上限为 85℃。", "E001 上限为 75℃。"])

    def test_pdf_counts_only_reliably_located_text_once(self) -> None:
        with pymupdf.open() as doc:
            page = doc.new_page()
            page.insert_text((30, 5), "E001 95 C")
            for _ in range(2):
                page.insert_text((30, 60), "E001 75 C")
            page.insert_text((30, 120), "E001 75 C")
            page.insert_text((30, 160), "E001 85 C", render_mode=3)
            result, = parse("application/pdf", doc.tobytes())
        self.assertEqual([b["text"] for b in result["blocks"]], ["E001 75 C", "E001 75 C"])
        self.assertNotEqual(result["blocks"][0]["rect"], result["blocks"][1]["rect"])
        self.assertEqual(result["coverage"], "unreliable")

    def test_columns_overlap_local_ocr_and_rotated_page(self) -> None:
        with pymupdf.open() as doc, pymupdf.open() as scan:
            strip = scan.new_page(width=300, height=60)
            strip.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
            page = doc.new_page(width=740, height=300)
            page.insert_text((430, 55), "Right column", fontsize=20)
            page.insert_text((40, 55), "MX-10", fontsize=20)
            page.insert_text((40, 55), "MX-10", fontsize=20)
            page.insert_image((40, 120, 340, 180), pixmap=strip.get_pixmap(dpi=288))
            page.insert_text((430, 160), "MX-10", fontsize=20)
            rotated = doc.new_page(width=400, height=300)
            rotated.insert_text((40, 100), "E002 85 V", fontsize=20)
            rotated.set_rotation(90)
            first, second = parse("application/pdf", doc.tobytes(), ocr_probe=True)
        self.assertEqual([(b["method"], b["text"]) for b in first["blocks"]], [
            ("text", "MX-10"), ("ocr", "E001 75.5 kPa"),
            ("text", "Right column"), ("text", "MX-10"),
        ])
        self.assertEqual(second["blocks"][0]["text"], "E002 85 V")
        for block, x, y in [(first["blocks"][1], 80 / 740, 150 / 300),
                            (second["blocks"][0], 210 / 300, 65 / 400)]:
            left, top, right, bottom = block["rect"]
            self.assertTrue(left < x < right and top < y < bottom)
            self.assertLess((right - left) * (bottom - top), 0.1)

    def test_standalone_scan_and_format_validation(self) -> None:
        with pymupdf.open() as doc:
            page = doc.new_page(width=300, height=60)
            page.insert_text((10, 40), "E001 75.5 kPa", fontsize=30)
            for ext, mime in [("png", "image/png"), ("jpeg", "image/jpeg")]:
                data = page.get_pixmap(dpi=288).tobytes(ext)
                with self.assertRaises(ValueError):
                    parse("application/pdf", data)
                result, = parse(mime, data)
                self.assertTrue(result["preview"].startswith("iVBOR"))
                self.assertEqual(result["blocks"][0]["text"], "E001 75.5 kPa")
                self.assertEqual(result["blocks"][0]["method"], "ocr")
            for data in [b"", b"*" * (16 * 1024**2 + 1)]:
                with self.assertRaises(ValueError):
                    parse("image/png", data)

    def test_spanning_heading_does_not_interleave_columns(self) -> None:
        with pymupdf.open() as doc:
            page = doc.new_page(width=500, height=200)
            page.insert_text((30, 25), "Operational limits across the whole production line", fontsize=17)
            for x, y, text in [(310, 80, "B1"), (310, 125, "B2"), (30, 80, "A1"), (30, 125, "A2")]:
                page.insert_text((x, y), text)
            result, = parse("application/pdf", doc.tobytes())
            self.assertEqual([b["text"] for b in result["blocks"]][1:], ["A1", "A2", "B1", "B2"])

    def test_invisible_layer_is_not_visible_text(self) -> None:
        with pymupdf.open() as doc:
            page = doc.new_page(width=480, height=240)
            page.insert_text((30, 60), "E001 95 V", render_mode=3)
            page.insert_text((30, 120), "E002 85 V")
            result, = parse("application/pdf", doc.tobytes())
            self.assertEqual([b["text"] for b in result["blocks"]], ["E002 85 V"])

    def test_selected_pdf_text_and_single_page_are_independent(self) -> None:
        source = sample("partial")
        command = [sys.executable, "-I", "reader.py"]
        pages = json.loads(subprocess.check_output(command + ["pdf-text"], input=source))
        self.assertEqual(set(pages[31]), {"coverage", "blocks"})
        self.assertEqual(pages[32]["coverage"], "scan")
        with pymupdf.open(stream=source, filetype="pdf") as doc:
            expected = doc[31].get_pixmap(matrix=pymupdf.Matrix(2, 2)).tobytes("png")
        self.assertEqual(subprocess.check_output(command + ["pdf-page", "32"], input=source), expected)
        for invalid in ["0", "34", "-1"]:
            result = subprocess.run(command + ["pdf-page", invalid], input=source, capture_output=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(result.stdout, b"")
