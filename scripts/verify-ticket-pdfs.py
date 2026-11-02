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
    assert len(reader.pages) == 1, f"{document.name}: ticket split across pages"
    text = reader.pages[0].extract_text()
    assert "TICKETFLOW" in text and "BOOKING REFERENCE" in text, document.name
    assert sum("\u0600" <= char <= "\u06ff" for char in text) > 30, "Arabic text missing"
    assert "\ufffd" not in text, "Replacement glyph in extracted text"
    compact = "".join(text.split())
    assert "".join(expected["seat"].split()) in compact, "Seat is missing"
    assert "".join(expected["amount"].split()) in compact, "Amount/currency is missing"
    assert reader.trailer["/Root"].get("/StructTreeRoot"), "PDF structure tags missing"
    fonts = reader.pages[0]["/Resources"]["/Font"].get_object()
    for font_ref in fonts.values():
        font = font_ref.get_object()
        for child in font.get("/DescendantFonts", [font]):
            child = child.get_object()
            descriptor = child.get("/FontDescriptor")
            assert descriptor and any(key in descriptor.get_object() for key in ("/FontFile", "/FontFile2", "/FontFile3")), "Font not embedded"
    prefix = document.with_suffix("")
    subprocess.run([args.pdftoppm, "-r", "180", "-singlefile", "-png", str(document), str(prefix)], check=True)
    codes = zxingcpp.read_barcodes(Image.open(prefix.with_suffix(".png")))
    assert len(codes) == 1 and codes[0].text == expected["qr"], "Printed QR does not match signed ticket"
    print(f"{document.name}: one page, embedded fonts, Arabic/English text, correct seat/amount and decoded QR")
