# © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
# Рисует app/app.ico: python tools/make_icon.py (нужен Pillow)
import io, struct
from PIL import Image, ImageDraw, PngImagePlugin

S = 1024
img = Image.new("RGBA", (S, S))
d = ImageDraw.Draw(img)
d.rounded_rectangle((32, 32, S - 32, S - 32), 220, fill="#14315c")
d.arc((170, 170, S - 170, S - 170), 30, 330, fill="#38d6c4", width=80)   # петля (loop)
d.polygon([(590, 170), (320, 570), (490, 570), (420, 860), (710, 440), (530, 440)], fill="#ffd34d")  # скорость

info = PngImagePlugin.PngInfo()
info.add_text("Copyright", "PsyGioX LoopDNS https://github.com/PsyGioX/LoopDNS")
sizes, blobs = [16, 20, 24, 32, 48, 64, 128, 256], []
for n in sizes:
    b = io.BytesIO()
    img.resize((n, n), Image.LANCZOS).save(b, "PNG", pnginfo=info)
    blobs.append(b.getvalue())
offset = 6 + 16 * len(sizes)
head = struct.pack("<HHH", 0, 1, len(sizes))
for n, b in zip(sizes, blobs):
    head += struct.pack("<BBBBHHII", n % 256, n % 256, 0, 0, 1, 32, len(b), offset)
    offset += len(b)
open("app/app.ico", "wb").write(head + b"".join(blobs))
