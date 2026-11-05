#!/usr/bin/env python3
"""Draws the Spaceman program icon (a small treemap) and writes src/Spaceman.Wpf/Assets/Spaceman.ico.

No dependencies: the pictures are rasterized here and stored as PNG inside the .ico file.
Usage: python3 tools/make-icon.py [preview.png]
"""
import struct
import sys
import zlib

SIZES = [16, 32, 48, 64, 128, 256]
BACKGROUND = (0x1B, 0x1F, 0x24)
# (x, y, width, height, color) on a 256 x 256 canvas: the colors of the treemap legend
TILES = [
    (28, 28, 116, 200, (0xC0, 0x50, 0x4D)),   # video
    (148, 28, 80, 104, (0xD0, 0x8A, 0x2E)),   # archives
    (148, 136, 44, 92, (0x3A, 0x9B, 0x6F)),   # images
    (196, 136, 32, 44, (0x3F, 0x7F, 0xBF)),   # documents
    (196, 184, 32, 44, (0x8E, 0x6B, 0xBF)),   # audio
]


def inside_rounded(px, py, x, y, w, h, r):
    if px < x or py < y or px >= x + w or py >= y + h:
        return False
    cx = min(max(px, x + r), x + w - r)
    cy = min(max(py, y + r), y + h - r)
    return (px - cx) ** 2 + (py - cy) ** 2 <= r * r


def render(size, scale=4):
    """RGBA pixels of the icon at the given size, anti-aliased by supersampling."""
    big = size * scale
    factor = 256 / big
    pixels = []
    for by in range(size):
        row = []
        for bx in range(size):
            red = green = blue = alpha = 0
            for sy in range(scale):
                for sx in range(scale):
                    px = (bx * scale + sx + 0.5) * factor
                    py = (by * scale + sy + 0.5) * factor
                    color = None
                    if inside_rounded(px, py, 4, 4, 248, 248, 44):
                        color = BACKGROUND
                        for x, y, w, h, tile in TILES:
                            if inside_rounded(px, py, x, y, w, h, 10):
                                color = tile
                                break
                    if color:
                        red += color[0]
                        green += color[1]
                        blue += color[2]
                        alpha += 1
            samples = scale * scale
            if alpha:
                row.append((red // alpha, green // alpha, blue // alpha, 255 * alpha // samples))
            else:
                row.append((0, 0, 0, 0))
        pixels.append(row)
    return pixels


def png(size, pixels):
    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + b"".join(bytes(p) for p in row) for row in pixels)
    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )


def main():
    images = [(size, png(size, render(size))) for size in SIZES]
    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = b""
    blobs = b""
    for size, data in images:
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset + len(blobs))
        blobs += data
    with open("src/Spaceman.Wpf/Assets/Spaceman.ico", "wb") as icon:
        icon.write(header + entries + blobs)
    if len(sys.argv) > 1:
        with open(sys.argv[1], "wb") as preview:
            preview.write(dict(images)[256])


main()
