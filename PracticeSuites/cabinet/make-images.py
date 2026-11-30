# Extracts the survey pictures from the practice's cabinet Excel templates into images/ (run from this folder with the
# template folder as argument). The baggage picture has its printed "0.02" readings blanked, as the readings are entered per site.
import sys, zipfile, io
from PIL import Image, ImageDraw
T = sys.argv[1]
def media(name, member):
    with zipfile.ZipFile(f"{T}/{name}") as z:
        return Image.open(io.BytesIO(z.read(member))).convert("RGB")
def save(img, file, width, colors):
    img = img.resize((width, round(img.height * width / img.width)), Image.LANCZOS)
    img.quantize(colors=colors, dither=Image.Dither.NONE).save(f"images/{file}", optimize=True)
save(media("Radiographic Cabinet V6 Jan 2026.xltm", "xl/media/image5.png"), "cabinet-survey.png", 900, 16)
save(media("Radiographic Cabinet Brevera V1 Jan 2026.xltm", "xl/media/image5.png"), "brevera-survey.png", 560, 16)
bag = media("Radiographic Baggage Scanner V1 Aug 2026.xltm", "xl/media/image5.png")
d = ImageDraw.Draw(bag)
for x, y, h in [(517, 84, 15), (97, 117, 17), (379, 111, 15), (25, 197, 15), (500, 197, 15), (141, 534, 15)]:
    d.rectangle([x - 1, y, x + 38, y + h], fill=(255, 255, 255))
    d.line([(x, y + h), (x + 34, y + h)], fill=(0, 0, 0), width=1)
save(bag, "baggage-survey.png", 500, 64)
