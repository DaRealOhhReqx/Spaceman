#!/usr/bin/env python3
"""Draws the Spaceman program icon: a little astronaut sweeping the dust off the moon with a broom.

Writes src/Spaceman.Wpf/Assets/Spaceman.ico (16-256 px) and Logo.png (128 px).

No dependencies: the picture is built from signed-distance shapes, rasterized here (anti-aliased by
supersampling) and stored as PNG.
Usage: python3 tools/make-icon.py [preview.png [sheet.png]]
  preview.png  the 256 px icon
  sheet.png    the icon at several sizes on a dark and a light background (to check small sizes)
"""
import math
import multiprocessing
import struct
import sys
import zlib

ICON_SIZES = [16, 32, 64, 128, 256]
SCALE = 4


# ---------------------------------------------------------------- colors

def rgb(value):
    return ((value >> 16) & 255, (value >> 8) & 255, value & 255)


def lerp(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def vertical(top, bottom, y0, y1):
    return lambda x, y: lerp(top, bottom, (y - y0) / (y1 - y0))


def linear(c0, c1, x0, y0, x1, y1):
    dx, dy = x1 - x0, y1 - y0
    length2 = dx * dx + dy * dy
    return lambda x, y: lerp(c0, c1, ((x - x0) * dx + (y - y0) * dy) / length2)


# ---------------------------------------------------------------- shapes (signed distance: < 0 inside)

class Shape:
    def __init__(self, sd, bounds):
        self.sd = sd
        self.bounds = bounds  # x0, y0, x1, y1


def circle(cx, cy, r):
    return Shape(lambda x, y: math.hypot(x - cx, y - cy) - r, (cx - r, cy - r, cx + r, cy + r))


def ellipse(cx, cy, rx, ry):
    return Shape(lambda x, y: (math.hypot((x - cx) / rx, (y - cy) / ry) - 1) * min(rx, ry),
                 (cx - rx, cy - ry, cx + rx, cy + ry))


def rbox(x0, y0, x1, y1, r):
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    hx, hy = (x1 - x0) / 2 - r, (y1 - y0) / 2 - r

    def sd(x, y):
        qx, qy = abs(x - cx) - hx, abs(y - cy) - hy
        return math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - r

    return Shape(sd, (x0, y0, x1, y1))


def capsule(x0, y0, x1, y1, r):
    dx, dy = x1 - x0, y1 - y0
    length2 = dx * dx + dy * dy

    def sd(x, y):
        t = max(0.0, min(1.0, ((x - x0) * dx + (y - y0) * dy) / length2)) if length2 else 0.0
        return math.hypot(x - (x0 + t * dx), y - (y0 + t * dy)) - r

    return Shape(sd, (min(x0, x1) - r, min(y0, y1) - r, max(x0, x1) + r, max(y0, y1) + r))


def polygon(points):
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    edges = list(zip(points, points[1:] + points[:1]))

    def sd(x, y):
        best = 1e9
        inside = False
        for (ax, ay), (bx, by) in edges:
            dx, dy = bx - ax, by - ay
            t = max(0.0, min(1.0, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)))
            best = min(best, math.hypot(x - (ax + t * dx), y - (ay + t * dy)))
            if (ay > y) != (by > y) and x < ax + (y - ay) / (by - ay) * dx:
                inside = not inside
        return -best if inside else best

    return Shape(sd, (min(xs), min(ys), max(xs), max(ys)))


def star4(cx, cy, tip, waist):
    points = []
    for i in range(8):
        angle = math.radians(i * 45 - 90)
        radius = tip if i % 2 == 0 else waist
        points.append((cx + radius * math.cos(angle), cy + radius * math.sin(angle)))
    return polygon(points)


def difference(a, b):
    return Shape(lambda x, y: max(a.sd(x, y), -b.sd(x, y)), a.bounds)


def intersection(a, b):
    return Shape(lambda x, y: max(a.sd(x, y), b.sd(x, y)), a.bounds)


def lower_half():
    """In a local frame: everything with b > 0."""
    return Shape(lambda a, b: -b, (-1e9, -1e9, 1e9, 1e9))


def framed(shape, ox, oy, ux, uy):
    """Places a shape drawn in local coordinates (a along u, b along v) at the origin (ox, oy) of the canvas."""
    vx, vy = uy, -ux

    def sd(x, y):
        return shape.sd((x - ox) * ux + (y - oy) * uy, (x - ox) * vx + (y - oy) * vy)

    a0, b0, a1, b1 = shape.bounds
    corners = [(ox + a * ux + b * vx, oy + a * uy + b * vy) for a in (a0, a1) for b in (b0, b1)]
    return Shape(sd, (min(c[0] for c in corners), min(c[1] for c in corners),
                      max(c[0] for c in corners), max(c[1] for c in corners)))


# ---------------------------------------------------------------- the picture (256 x 256)

TILE = rbox(4, 4, 252, 252, 56)
LAYERS = []


def add(shape, fill, outline=None, width=0.0):
    x0, y0, x1, y1 = shape.bounds
    LAYERS.append((shape, fill, outline, width, (x0 - width, y0 - width, x1 + width, y1 + width)))


NAVY = rgb(0x12173F)
SUIT = linear(rgb(0xFFFFFF), rgb(0xB4BEE4), 120, 100, 190, 180)
SUIT_SHADOW = linear(rgb(0xDDE3F8), rgb(0x9AA6D6), 150, 100, 190, 180)
GOLD = vertical(rgb(0xFFE29A), rgb(0xDB8C2B), 40, 112)
GLOVE = rgb(0xFFB347)
VIOLET = linear(rgb(0x9C84FF), rgb(0x5B3FD6), 100, 196, 140, 216)
DUST = linear(rgb(0xF1E6CB), rgb(0xBFAA84), 20, 190, 70, 245)
DUST_LINE = rgb(0x5E5443)
CRUMB = rgb(0x9C7A55)

STARS = [(36, 44, 2.4), (72, 26, 1.6), (222, 34, 2.2), (240, 100, 1.6), (22, 110, 1.9), (236, 176, 2.0),
         (214, 238, 1.5), (104, 18, 1.4), (22, 160, 1.5), (246, 140, 1.4), (200, 14, 1.3), (14, 70, 1.4)]


def sky(x, y):
    color = lerp(rgb(0x3B2A8F), rgb(0x060A1C), math.hypot(x - 196, y - 60) / 270)
    for sx, sy, sr in STARS:
        if (x - sx) ** 2 + (y - sy) ** 2 <= sr * sr:
            return (245, 247, 255)
    return color


add(TILE, sky)

# sparkles: it is clean now
for cx, cy, tip in ((50, 92, 12), (228, 122, 9), (232, 198, 8), (92, 52, 7)):
    add(star4(cx, cy, tip, tip * 0.26), rgb(0xFFFFFF))

# moon surface with craters and the astronaut's shadow
MOON = circle(128, 404, 190)
add(MOON, vertical(rgb(0xAAB1D6), rgb(0x4B5486), 214, 252), rgb(0xD9DDF4), 2.0)
for cx, cy, rx, ry in ((52, 244, 17, 4), (196, 238, 13, 3.5), (132, 247, 20, 3.5), (232, 246, 10, 3)):
    add(ellipse(cx, cy, rx, ry), rgb(0x7E88B6))
add(ellipse(150, 216, 58, 6), rgb(0x3A4272))

# backpack
add(rbox(170, 118, 206, 172, 11), linear(rgb(0xA9B4E0), rgb(0x6874AC), 170, 118, 206, 172), NAVY, 3)
add(rbox(190, 146, 200, 164, 4), rgb(0x8793C6))
add(circle(195, 152, 2.6), rgb(0x35D0FF))

# far arm (behind the body)
add(capsule(178, 128, 156, 134, 9), SUIT_SHADOW, NAVY, 3)

# legs and boots
add(capsule(142, 168, 128, 197, 11), SUIT, NAVY, 3)
add(capsule(170, 168, 184, 198, 11), SUIT_SHADOW, NAVY, 3)
add(rbox(106, 195, 142, 214, 8), VIOLET, NAVY, 3)
add(rbox(174, 197, 210, 216, 8), VIOLET, NAVY, 3)

# body and neck ring
add(rbox(120, 112, 184, 178, 21), SUIT, NAVY, 3)
add(capsule(138, 118, 170, 118, 8), rgb(0x8F9BCB), NAVY, 3)
add(rbox(160, 160, 178, 170, 4), rgb(0x7C5CFF))  # belt patch

# helmet
HEAD = circle(154, 74, 46)
add(HEAD, linear(rgb(0xFFFFFF), rgb(0xA3AED9), 118, 36, 190, 112), NAVY, 3)
add(ellipse(140, 78, 38, 32), GOLD, NAVY, 3)  # visor rim
add(ellipse(140, 78, 32, 26), vertical(rgb(0x2A3C94), rgb(0x060A26), 52, 104))  # glass
add(circle(158, 86, 8.5), linear(rgb(0xFFB35A), rgb(0xBF3B2D), 150, 78, 166, 94))  # planet in the glass
ring = framed(difference(ellipse(0, 0, 17, 4.8), ellipse(0, 0, 12.5, 2.5)), 158, 86, math.cos(math.radians(-18)), math.sin(math.radians(-18)))
add(ring, rgb(0xF1DFAE))
add(circle(158, 86, 8.5), linear(rgb(0xFFB35A), rgb(0xBF3B2D), 150, 78, 166, 94))
add(framed(intersection(difference(ellipse(0, 0, 17, 4.8), ellipse(0, 0, 12.5, 2.5)), lower_half()),
           158, 86, math.cos(math.radians(-18)), math.sin(math.radians(-18))), rgb(0xF1DFAE))
add(difference(ellipse(130, 70, 24, 15), ellipse(137, 76, 24, 15)), rgb(0x8E9CE0))  # reflection crescent
add(circle(120, 94, 1.8), rgb(0xE8EEFF))
add(circle(164, 62, 1.4), rgb(0xE8EEFF))

# the broom: handle from the top end T down to the bristles, which sweep the ground
TOP = (192, 98)
JOIN = (96, 194)
U = (-math.sqrt(0.5), math.sqrt(0.5))
add(capsule(TOP[0], TOP[1], JOIN[0], JOIN[1], 5.5), linear(rgb(0xF6CF7B), rgb(0xC98A36), 96, 194, 192, 98), NAVY, 3)
add(capsule(TOP[0] - 3, TOP[1] + 3, 160, 130, 1.4), rgb(0xFFEBB8))  # light edge on the handle
add(framed(rbox(-1, -13, 10, 13, 3), *JOIN, *U), rgb(0xC8423A), NAVY, 3)  # binding
BRISTLES = polygon([(9, -12), (9, 12), (40, 23), (40, -23)])
add(framed(BRISTLES, *JOIN, *U), vertical(rgb(0xFFD35C), rgb(0xE5782A), 190, 230), NAVY, 3)
for k in (-0.75, -0.38, 0.0, 0.38, 0.75):
    add(framed(capsule(14, k * 10, 37, k * 20, 0.9), *JOIN, *U), rgb(0xCB6A24))

# near arm and gloves
add(capsule(132, 128, 133, 158, 10), SUIT, NAVY, 3)
add(rbox(122, 146, 144, 154, 4), rgb(0x7C5CFF))  # cuff
add(circle(156, 134, 10.5), GLOVE, NAVY, 3)
add(circle(133, 158, 11), GLOVE, NAVY, 3)

# the dust and the crumbs flying off to the left
for cx, cy, r in ((36, 214, 15), (54, 234, 11), (20, 198, 11), (62, 218, 9)):
    add(circle(cx, cy, r), DUST, DUST_LINE, 2.4)
for cx, cy, r in ((22, 178, 6.5), (42, 166, 5.5), (12, 192, 4.5), (60, 182, 4.5), (30, 144, 4), (54, 148, 3.5), (14, 160, 3.5), (70, 164, 3)):
    add(circle(cx, cy, r), CRUMB, DUST_LINE, 2.0)
for x0, y0, x1, y1 in ((26, 190, 14, 184), (46, 196, 40, 176), (56, 204, 64, 188)):  # puffs trailing off
    add(capsule(x0, y0, x1, y1, 1.2), rgb(0xCDBB98))


def shade(x, y):
    """Color (r, g, b) of the picture at a point of the 256 x 256 canvas, None outside the tile."""
    edge = TILE.sd(x, y)
    if edge > 0:
        return None
    color = (0, 0, 0)
    for shape, fill, outline, width, (bx0, by0, bx1, by1) in LAYERS:
        if x < bx0 or x > bx1 or y < by0 or y > by1:
            continue
        d = shape.sd(x, y)
        if d <= 0:
            color = fill(x, y) if callable(fill) else fill
        elif d <= width:
            color = outline
    if edge > -2.5:  # fine light edge of the tile
        color = lerp(color, (170, 160, 255), 0.35)
    return color


def render_row(by):
    row = []
    for bx in range(256):
        red = green = blue = covered = 0.0
        for sy in range(SCALE):
            for sx in range(SCALE):
                sample = shade((bx * SCALE + sx + 0.5) / SCALE, (by * SCALE + sy + 0.5) / SCALE)
                if sample:
                    red += sample[0]
                    green += sample[1]
                    blue += sample[2]
                    covered += 1
        if covered:
            row.append((int(red / covered), int(green / covered), int(blue / covered),
                        int(255 * covered / (SCALE * SCALE))))
        else:
            row.append((0, 0, 0, 0))
    return row


def render_master():
    try:
        with multiprocessing.get_context("fork").Pool() as pool:
            return pool.map(render_row, range(256), chunksize=4)
    except ValueError:  # no fork on this platform
        return [render_row(by) for by in range(256)]


# ---------------------------------------------------------------- image files

def downscale(image, factor):
    """Box filter on premultiplied colors."""
    size = len(image) // factor
    result = []
    for y in range(size):
        row = []
        for x in range(size):
            r = g = b = a = 0
            for dy in range(factor):
                for dx in range(factor):
                    pr, pg, pb, pa = image[y * factor + dy][x * factor + dx]
                    r += pr * pa
                    g += pg * pa
                    b += pb * pa
                    a += pa
            n = factor * factor
            row.append((int(r / a), int(g / a), int(b / a), a // n) if a else (0, 0, 0, 0))
        result.append(row)
    return result


def png(pixels):
    height = len(pixels)
    width = len(pixels[0])

    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    raw = b"".join(b"\x00" + b"".join(bytes(p) for p in row) for row in pixels)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def contact_sheet(pictures):
    """The icon at 256/128/64/32/16 px (small ones enlarged x4 without smoothing) on dark and light ground."""
    width, height = 256 + 128 + 64 + 128 + 64 + 5 * 12, 2 * 280
    sheet = [[(0, 0, 0, 255)] * width for _ in range(height)]
    for band, ground in enumerate(((22, 24, 33), (236, 238, 244))):
        for y in range(band * 280, band * 280 + 280):
            sheet[y] = [ground + (255,)] * width
        x = 12
        for size, zoom in ((256, 1), (128, 1), (64, 1), (32, 4), (16, 4)):
            picture = pictures[size]
            shown = size * zoom
            top = band * 280 + 12
            for py in range(shown):
                for px in range(shown):
                    r, g, b, a = picture[py // zoom][px // zoom]
                    br, bg, bb = ground
                    sheet[top + py][x + px] = (int((r * a + br * (255 - a)) / 255),
                                               int((g * a + bg * (255 - a)) / 255),
                                               int((b * a + bb * (255 - a)) / 255), 255)
            x += shown + 12
    return sheet


def main():
    master = render_master()
    pictures = {256: master}
    for size in ICON_SIZES:
        if size not in pictures:
            pictures[size] = downscale(master, 256 // size)
    images = [(size, png(pictures[size])) for size in ICON_SIZES]

    header = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    entries = b""
    blobs = b""
    for size, data in images:
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset + len(blobs))
        blobs += data
    with open("src/Spaceman.Wpf/Assets/Spaceman.ico", "wb") as icon:
        icon.write(header + entries + blobs)
    with open("src/Spaceman.Wpf/Assets/Logo.png", "wb") as logo:
        logo.write(dict(images)[128])
    if len(sys.argv) > 1:
        with open(sys.argv[1], "wb") as preview:
            preview.write(dict(images)[256])
    if len(sys.argv) > 2:
        with open(sys.argv[2], "wb") as sheet:
            sheet.write(png(contact_sheet(pictures)))


if __name__ == "__main__":
    main()
