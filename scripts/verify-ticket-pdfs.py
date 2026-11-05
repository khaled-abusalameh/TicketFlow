"""Validate actual output bytes; never print the signed admission payload."""
import argparse
import json
import subprocess
from pathlib import Path

from PIL import Image
from pypdf import PdfReader
import zxingcpp

parser = argparse.ArgumentParser()
parser.add_argument("directory", type=Path)
parser.add_argument("--pdftoppm", default="pdftoppm")
args = parser.parse_args()
documents = list(args.directory.rglob("*.pdf"))
assert documents, "No generated ticket PDFs found"
for document in documents:
    expected = json.loads(document.with_suffix(".json").read_text(encoding="utf-8"))
    reader = PdfReader(document)
    pages = expected.get("pages", [expected])
    assert len(reader.pages) == len(pages), f"{document.name}: expected one page per seat"
    assert reader.trailer["/Root"].get("/StructTreeRoot"), "PDF structure tags missing"
    decoded = []
    for index, (page, target) in enumerate(zip(reader.pages, pages), 1):
        text = page.extract_text()
        assert "TICKETFLOW" in text and "BOOKING REFERENCE" in text, document.name
        assert sum("\u0600" <= char <= "\u06ff" for char in text) > 30, "Arabic text missing"
        assert "\ufffd" not in text, "Replacement glyph in extracted text"
        compact = "".join(text.split())
        assert "".join(target["seat"].split()) in compact, "Seat is missing"
        assert "".join(target["amount"].split()) in compact, "Amount/currency is missing"
        fonts = page["/Resources"]["/Font"].get_object()
        for font_ref in fonts.values():
            font = font_ref.get_object()
            for child in font.get("/DescendantFonts", [font]):
                descriptor = child.get_object().get("/FontDescriptor")
                assert descriptor and any(key in descriptor.get_object() for key in ("/FontFile", "/FontFile2", "/FontFile3")), "Font not embedded"
        prefix = document.with_name(document.stem + f"-page-{index}")
        subprocess.run([args.pdftoppm, "-r", "180", "-f", str(index), "-l", str(index), "-singlefile", "-png", str(document), str(prefix)], check=True)
        codes = zxingcpp.read_barcodes(Image.open(prefix.with_suffix(".png")))
        assert len(codes) == 1 and codes[0].text == target["qr"], "Printed QR does not match its seat ticket"
        decoded.append(codes[0].text)
    assert len(set(decoded)) == len(decoded), "Different pages repeat the same admission QR"
    print(f"{document.name}: {len(pages)} page(s), embedded fonts, Arabic/English text, correct seat/amount and unique decoded QR per page")
