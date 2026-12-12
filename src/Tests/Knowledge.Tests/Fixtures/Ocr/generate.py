"""Regenerate synthetic OCR images; Pillow/libraqm and the named fonts are fixture-only dependencies."""
import hashlib
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
CASES = [
    ("arabic.png", "مدة الاحتفاظ بالسجلات سبع سنوات", "rtl", 96, "/usr/share/fonts/truetype/noto/NotoNaskhArabic-Regular.ttf"),
    ("english.jpg", "Records retention is seven years.", "ltr", 64, "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"),
]

rows = []
for name, text, direction, size, font in CASES:
    canvas = Image.new("RGB", (1800, 360), "white")
    draw = ImageDraw.Draw(canvas)
    draw.text((900, 180), text, fill="black", font=ImageFont.truetype(font, size),
              anchor="mm", direction=direction, language="ar" if direction == "rtl" else "en")
    target = ROOT / name
    if target.suffix == ".jpg":
        canvas.save(target, quality=95, dpi=(200, 200))
    else:
        canvas.save(target, dpi=(200, 200))
    rows.append({"file": name, "expected_text": text, "width": 1800, "height": 360, "font": Path(font).name,
                 "sha256": hashlib.sha256(target.read_bytes()).hexdigest()})
(ROOT / "fixtures.json").write_text(json.dumps({
    "purpose": "Synthetic OCR fixtures authored for Ghayl AI tests; no personal or production documents.",
    "font_note": "Noto Naskh Arabic and DejaVu Sans; font binaries are not distributed with the fixtures.",
    "fixtures": rows,
}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
