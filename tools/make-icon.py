#!/usr/bin/env python3
"""Draws the Spaceman program icon: the chibi astronaut of the program sweeping the moon dust away with a broom.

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


NAVY = rgb(0x1B2140)
SUIT = linear(rgb(0xFFFFFF), rgb(0xB4BEE4), 120, 100, 190, 180)
SUIT_SHADOW = linear(rgb(0xDDE3F8), rgb(0x9AA6D6), 150, 100, 190, 180)
GOLD = vertical(rgb(0xE2C27E), rgb(0xB88C3E), 40, 112)
GLOVE = rgb(0xDDE1EC)
VIOLET = linear(rgb(0x50566F), rgb(0x2C3045), 100, 196, 140, 216)
DUST = linear(rgb(0xE8E6E2), rgb(0xA9A7A3), 20, 190, 70, 245)
DUST_LINE = rgb(0x4A4C58)
CRUMB = rgb(0x8C8F9C)

STARS = [(36, 44, 2.4), (72, 26, 1.6), (222, 34, 2.2), (240, 100, 1.6), (22, 110, 1.9), (236, 176, 2.0),
         (214, 238, 1.5), (104, 18, 1.4), (22, 160, 1.5), (246, 140, 1.4), (200, 14, 1.3), (14, 70, 1.4)]


def sky(x, y):
    color = lerp(rgb(0x2C3180), rgb(0x070A1A), math.hypot(x - 196, y - 60) / 270)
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
add(ellipse(150, 219, 56, 6), rgb(0x3A4272))

# ---- the chibi astronaut, drawn in the figure coordinates of the program's spaceman (looking left)
OX, OY, K = 150, 126, 2.25
LINE = rgb(0x1C1C2A)


def at(x, y):
    return OX + K * x, OY + K * y


def joint(a, b, upper, lower, bend):
    """Elbow or knee between a and b (figure coordinates)."""
    dx, dy = b[0] - a[0], b[1] - a[1]
    d = max(1e-3, min(math.hypot(dx, dy), upper + lower - 0.01))
    angle = math.atan2(dy, dx) + bend * math.acos(max(-1, min(1, (upper * upper + d * d - lower * lower) / (2 * upper * d))))
    return a[0] + upper * math.cos(angle), a[1] + upper * math.sin(angle)


def limb(a, b, r, fill):
    add(capsule(*at(*a), *at(*b), K * r), fill, LINE, 2.6)


def radial(colors, cx, cy, r):
    """Round shading: colors from the light spot (cx, cy) outwards over radius r."""
    def fill(x, y):
        t = min(1.0, math.hypot(x - cx, y - cy) / r) * (len(colors) - 1)
        i = min(int(t), len(colors) - 2)
        return lerp(colors[i], colors[i + 1], t - i)
    return fill


def bands(colors, y0, y1):
    def fill(x, y):
        t = max(0.0, min(1.0, (y - y0) / (y1 - y0)))
        for (t0, c0), (t1, c1) in zip(colors, colors[1:]):
            if t <= t1:
                return lerp(c0, c1, (t - t0) / (t1 - t0) if t1 > t0 else 0)
        return colors[-1][1]
    return fill


def figure_ellipse(cx, cy, rx, ry):
    return ellipse(*at(cx, cy), K * rx, K * ry)


def figure_box(x0, y0, x1, y1, r):
    return rbox(*at(x0, y0), *at(x1, y1), K * r)


def broom_point(a, b):
    """A point of the broom head (a along the handle towards the tip, b across) in figure coordinates."""
    return -24 - a * math.sqrt(0.5) + b * math.sqrt(0.5), 24 + a * math.sqrt(0.5) + b * math.sqrt(0.5)


def curve(p0, p1, p2, n=8):
    return [((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t * t * p2[0],
             (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t * t * p2[1]) for t in (i / n for i in range(1, n + 1))]


WHITE_SUIT = [rgb(0xFFFFFF), rgb(0xE6E4DE), rgb(0xA9A7A1), rgb(0x7A7873)]
FAR_SUIT = rgb(0xB9B7B1)
METAL = None  # set below per shape (vertical gradient over the shape)

# far arm (behind the body)
BACK_HAND, FRONT_HAND = (4, -4), (-9, 9)
elbow = joint((10, -3), BACK_HAND, 7, 7, -1)
limb((10, -3), elbow, 4.25, FAR_SUIT)
limb(elbow, BACK_HAND, 4.25, FAR_SUIT)

# backpack with a red beacon on its antenna, vents and two nozzles
add(capsule(*at(22, -8), *at(24, -17), 1.4), rgb(0x787C86), LINE, 1.6)
add(circle(*at(24.2, -17.8), 6.5), rgb(0x5A2A3A))
add(circle(*at(24.2, -17.8), 3.4), rgb(0xFF5A4A), LINE, 1.6)
x0, y0 = at(11, -9)
x1, y1 = at(26, 18)
add(figure_box(11, -9, 26, 18, 4.5), linear(rgb(0xF2F0EA), rgb(0x8D8A84), x0, y0 + 20, x1, y1 - 20), LINE, 2.6)
add(intersection(figure_box(21, -9, 26, 18, 3), figure_box(11, -9, 26, 18, 4.5)), rgb(0x8A8781))
for vy in (-2, 1, 4):
    add(capsule(*at(13.5, vy), *at(19.5, vy), 0.9), rgb(0x55555E))
for nx in (14.5, 22.5):
    add(figure_box(nx - 2.5, 17, nx + 2.5, 20, 1), vertical(rgb(0xD5D7DC), rgb(0x7E828B), *at(0, 17)[1:], *at(0, 20)[1:]), LINE, 2.0)

# short legs with big boots
for hip, foot, fill in (((8, 18), (10, 34), FAR_SUIT), ((-5, 18), (-8, 34), None)):
    knee = joint(hip, foot, 8.5, 8.5, 1)
    shade = fill or radial(WHITE_SUIT, *at(hip[0] - 6, hip[1] - 2), 34)
    limb(hip, knee, 5.25, shade)
    limb(knee, foot, 5.0, shade)
    if fill is None:
        add(capsule(*at(hip[0] - 5, hip[1] + 5), *at(hip[0] + 4.5, hip[1] + 6), 1.9), rgb(0xB02A30))
    bx, by = foot[0] - 2, foot[1] + 3
    boot = polygon([at(*p) for p in [(bx - 8.5, by + 4)] + curve((bx - 8.5, by + 4), (bx - 10, by - 5.5), (bx - 1, by - 5.5))
                    + [(bx + 3, by - 5.5)] + curve((bx + 3, by - 5.5), (bx + 7.5, by - 5.5), (bx + 7.5, by + 1)) + [(bx + 7.5, by + 4)]])
    top = at(bx - 8, by - 5.5)
    bottom = at(bx, by + 4)
    add(boot, linear(rgb(0xF6F4EE) if fill is None else rgb(0xCBC9C3), rgb(0x7D7B76), top[0], top[1], bottom[0] + 8, bottom[1]), LINE, 2.6)
    add(figure_box(bx - 9, by + 2.5, bx + 8, by + 5.9, 1.5), vertical(rgb(0x55555C), rgb(0x232327), at(0, by + 2.5)[1], at(0, by + 5.9)[1]), LINE, 2.0)
    add(capsule(*at(bx - 6, by - 2.5), *at(bx - 2, by - 4.2), 1.1), rgb(0xFFFFFF))

# round body: helmet shadow, belt with a gold buckle, chest module, mission patch
BODY = figure_ellipse(2, 6, 15, 15.5)
add(BODY, radial(WHITE_SUIT, *at(-5, -2), 42), LINE, 2.6)
add(intersection(figure_ellipse(1, -6, 16, 6), BODY), rgb(0xB9B7B1))
add(figure_box(-12, 13.5, 16, 18.1, 2), vertical(rgb(0xD5D7DC), rgb(0x7E828B), at(0, 13.5)[1], at(0, 18.1)[1]), LINE, 2.0)
add(figure_box(-2.4, 14.1, 2.4, 17.5, 0.8), vertical(rgb(0xFFE38A), rgb(0xB8862A), at(0, 14.1)[1], at(0, 17.5)[1]), LINE, 1.6)
add(figure_box(0.5, 1.5, 11.5, 10, 2), linear(rgb(0xDADCE1), rgb(0x6F737C), *at(0.5, 1.5), *at(8, 10)), LINE, 2.0)
add(figure_box(2, 3, 7, 6, 0.7), rgb(0x16202C))
add(capsule(*at(2.8, 4.5), *at(5.6, 4.5), 1.0), rgb(0x6BE38A))
add(circle(*at(9, 4.5), K * 1.2), rgb(0xE0482E))
add(figure_ellipse(-9.5, -2.5, 3, 2.8), radial([rgb(0x5A88E8), rgb(0x1A3478)], *at(-10.5, -3.5), 8), LINE, 1.6)

# big helmet with a side lamp
add(figure_ellipse(1, -6, 12, 3.4), vertical(rgb(0xD8DAE0), rgb(0x6E727B), at(0, -9.4)[1], at(0, -2.6)[1]), LINE, 2.4)
add(circle(*at(0, -28), K * 23), radial([rgb(0xFFFFFF), rgb(0xEAE8E3), rgb(0xBDBBB6), rgb(0x8A8883)], *at(-9, -40), 66), LINE, 3)
add(figure_box(17, -35, 23, -23, 2.5), linear(rgb(0xDADCE1), rgb(0x7E828B), *at(17, -35), *at(23, -23)), LINE, 2.2)
add(figure_ellipse(18.4, -29, 1.6, 3.2), rgb(0xFFF6D8))

# gold visor in a metal frame: black space with stars and the Earth above, the bright lunar surface below, the sun
add(figure_ellipse(-6, -27, 17.8, 15.8), linear(rgb(0xE4E6EA), rgb(0x6C7079), *at(-14, -42), *at(2, -11)), LINE, 2.6)
VISOR = figure_ellipse(-6, -27, 15.2, 13.3)
add(VISOR, bands([(0, rgb(0x150E04)), (0.4, rgb(0x4E340C)), (0.5, rgb(0xC8913A)), (0.62, rgb(0xEBC77A)), (1, rgb(0xB9873A))],
                 at(0, -40.3)[1], at(0, -13.7)[1]), LINE, 2.4)
add(intersection(difference(figure_ellipse(-6, -21.5, 14.6, 4.2), figure_ellipse(-6, -20.4, 14.6, 4.2)), VISOR), rgb(0xFFE9B8))
for sx, sy in ((-6, -37), (-1, -33), (2, -36), (-9, -34.5)):
    add(circle(*at(sx, sy), 1.1), rgb(0xFFF2D6))
add(circle(*at(-11, -30.5), K * 1.8), radial([rgb(0x9AD8FF), rgb(0x2E6FC8), rgb(0x163A78)], *at(-11.6, -31.2), 6))
add(intersection(difference(figure_ellipse(-6, -27, 13, 11.2), figure_ellipse(-4.4, -25.4, 13, 11.2)), VISOR), rgb(0x8C7A5A))
add(star4(*at(-15, -34), 9, 2.2), rgb(0xFFFFFF))
add(circle(*at(-15, -34), 2.6), rgb(0xFFFFFF))

# the broom: wooden handle, straw head with single straws, three red bindings
add(capsule(*at(14, -14), *at(-24, 24), K * 1.6), linear(rgb(0xD69C60), rgb(0x6E4220), *at(14, -14), *at(-24, 24)), LINE, 2.4)
head = [broom_point(4, -6)] + curve(broom_point(4, -6), broom_point(10, -9.5), broom_point(18, -10.5)) \
    + curve(broom_point(18, -10.5), broom_point(21.5, 0), broom_point(18, 10.5), 10) \
    + curve(broom_point(18, 10.5), broom_point(10, 9.5), broom_point(4, 6))
head_top = at(*broom_point(4, -6))
head_end = at(*broom_point(20, 6))
add(polygon([at(*p) for p in head]), linear(rgb(0xF6DE98), rgb(0x9C6E28), head_top[0], head_top[1], head_end[0], head_end[1]), LINE, 2.6)
for i in range(7):
    k = -0.75 + 1.5 * i / 6
    add(capsule(*at(*broom_point(6, k * 6)), *at(*broom_point(18 - abs(k) * 1.5, k * 10)), 0.7), rgb(0xB0812F))
for a0 in (-0.2, 1.6):
    band = polygon([at(*broom_point(a0, -5 - a0 * 0.3)), at(*broom_point(a0, 5 + a0 * 0.3)),
                    at(*broom_point(a0 + 1.3, 5.3 + a0 * 0.3)), at(*broom_point(a0 + 1.3, -5.3 - a0 * 0.3))])
    add(band, rgb(0x9A3A30), LINE, 1.6)

# mittens: the far one on the handle, then the near arm over everything
add(circle(*at(*BACK_HAND), K * 5), radial([rgb(0xF0F1F4), rgb(0xB4B8C0), rgb(0x6A6F78)], *at(2.5, -6), 22), LINE, 2.6)
elbow = joint((-9, -2), FRONT_HAND, 7, 7, 1)
arm = radial(WHITE_SUIT, *at(-14, -4), 30)
limb((-9, -2), elbow, 4.5, arm)
limb(elbow, FRONT_HAND, 4.5, arm)
add(figure_ellipse(FRONT_HAND[0] + 1.5, FRONT_HAND[1] - 3.8, 4.4, 2.3), vertical(rgb(0xC9CDD4), rgb(0x5E636C), *at(0, 3)[1:], *at(0, 7.5)[1:]), LINE, 2.0)
add(circle(*at(*FRONT_HAND), K * 5.3), radial([rgb(0xF4F5F8), rgb(0xBFC3CA), rgb(0x70757E)], *at(-11, 7), 24), LINE, 2.6)

# the dust and the crumbs flying off to the left
for cx, cy, r in ((36, 214, 15), (54, 234, 11), (20, 198, 11), (62, 218, 9)):
    add(circle(cx, cy, r), DUST, DUST_LINE, 2.4)
for cx, cy, r in ((22, 178, 6.5), (42, 166, 5.5), (12, 192, 4.5), (60, 182, 4.5), (30, 144, 4), (54, 148, 3.5), (14, 160, 3.5), (70, 164, 3)):
    add(circle(cx, cy, r), CRUMB, DUST_LINE, 2.0)
for x0, y0, x1, y1 in ((26, 190, 14, 184), (46, 196, 40, 176), (56, 204, 64, 188)):  # puffs trailing off
    add(capsule(x0, y0, x1, y1, 1.2), rgb(0xC4C3C0))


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
