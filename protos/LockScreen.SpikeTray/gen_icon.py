#!/usr/bin/env python3
"""Genere une icone PNG 22x22 monochrome (cadenas) pour le spike tray. Jetable."""
import struct, zlib, os

W = H = 22
# fond transparent ; dessin en noir (alpha 255)
pixels = [[0] * (W * 4) for _ in range(H)]

def set_px(x, y, a=255):
    if 0 <= x < W and 0 <= y < H:
        i = x * 4
        # RGBA noir pre-multiplie : pixel noir, alpha a
        pixels[y][i] = 0
        pixels[y][i + 1] = 0
        pixels[y][i + 2] = 0
        pixels[y][i + 3] = a

# anse (arc) : demi-cercle rayon 5, centre (11, 8), epaisseur 2
import math
for y in range(H):
    for x in range(W):
        dx, dy = x - 10.5, y - 8.5
        r = math.hypot(dx, dy)
        if 3.5 <= r <= 5.5 and y <= 8.5:
            set_px(x, y)

# corps : rectangle arrondi x 5..16, y 10..18
for y in range(10, 19):
    for x in range(5, 17):
        # coins arrondis
        if (x in (5, 16) and y in (10, 18)) or (x in (6, 15) and y in (10, 18)):
            continue
        set_px(x, y)

# trou de serrure (transparent dans le corps)
for y in range(12, 16):
    for x in range(10, 12):
        i = x * 4
        pixels[y][i + 3] = 0

def chunk(tag, data):
    c = struct.pack(">I", len(data)) + tag + data
    return c + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)

raw = b""
for row in pixels:
    raw += b"\x00" + bytes(row)

png = (b"\x89PNG\r\n\x1a\n"
       + chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 6, 0, 0, 0))
       + chunk(b"IDAT", zlib.compress(raw, 9))
       + chunk(b"IEND", b""))

out = os.path.join(os.path.dirname(__file__), "assets", "tray.png")
os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "wb") as f:
    f.write(png)
print(f"ecrit {out} ({len(png)} octets)")