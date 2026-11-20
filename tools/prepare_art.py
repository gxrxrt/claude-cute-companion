"""Prepares a drawing for the app: crops it to her silhouette, shrinks it, and makes
the tray icon from her head.

    py tools/prepare_art.py <drawing.png> <out.png> [height] [--icon <icon.png>]

Standard library only. The drawing is a transparent PNG (as art/BRIEF.md asks); a
flat #FF00FF background is keyed out too. The shrink averages each output pixel's
whole source area with premultiplied alpha, so edges stay clean.
"""

import importlib.util
import os
import sys

_here = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("import_sprites", os.path.join(_here, "import_sprites.py"))
_png = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_png)
read_png, write_png = _png.read_png, _png.write_png


def key_magenta(w, h, px):
    out = bytearray(px)
    for i in range(0, len(out), 4):
        r, g, b = out[i], out[i + 1], out[i + 2]
        if r > 200 and b > 200 and g < 60:
            out[i + 3] = 0
    return bytes(out)


def bbox(w, h, px, alpha=16):
    x0, y0, x1, y1 = w, h, -1, -1
    for y in range(h):
        row = y * w * 4
        for x in range(w):
            if px[row + x * 4 + 3] > alpha:
                if x < x0: x0 = x
                if x > x1: x1 = x
                if y < y0: y0 = y
                y1 = y
    return x0, y0, x1, y1


def crop(w, h, px, x0, y0, x1, y1):
    cw, ch = x1 - x0 + 1, y1 - y0 + 1
    out = bytearray(cw * ch * 4)
    for y in range(ch):
        s = ((y0 + y) * w + x0) * 4
        out[y * cw * 4:(y + 1) * cw * 4] = px[s:s + cw * 4]
    return cw, ch, bytes(out)


def shrink(w, h, px, nw, nh):
    """Area-average resample, premultiplied alpha."""
    out = bytearray(nw * nh * 4)
    sx, sy = w / nw, h / nh
    for oy in range(nh):
        fy0, fy1 = oy * sy, (oy + 1) * sy
        for ox in range(nw):
            fx0, fx1 = ox * sx, (ox + 1) * sx
            r = g = b = a = area = 0.0
            y = int(fy0)
            while y < fy1 and y < h:
                wy = min(fy1, y + 1) - max(fy0, y)
                x = int(fx0)
                while x < fx1 and x < w:
                    wgt = wy * (min(fx1, x + 1) - max(fx0, x))
                    i = (y * w + x) * 4
                    al = px[i + 3] / 255 * wgt
                    r += px[i] * al
                    g += px[i + 1] * al
                    b += px[i + 2] * al
                    a += al
                    area += wgt
                    x += 1
                y += 1
            o = (oy * nw + ox) * 4
            if a > 0:
                out[o] = min(255, round(r / a))
                out[o + 1] = min(255, round(g / a))
                out[o + 2] = min(255, round(b / a))
                out[o + 3] = min(255, round(a / area * 255))
    return bytes(out)


def pad_square(w, h, px):
    n = max(w, h)
    out = bytearray(n * n * 4)
    ox, oy = (n - w) // 2, (n - h) // 2
    for y in range(h):
        d = ((oy + y) * n + ox) * 4
        out[d:d + w * 4] = px[y * w * 4:(y + 1) * w * 4]
    return n, bytes(out)


def main():
    args = sys.argv[1:]
    icon = None
    if "--icon" in args:
        i = args.index("--icon")
        icon = args[i + 1]
        del args[i:i + 2]
    src, dst = args[0], args[1]
    height = int(args[2]) if len(args) > 2 else 640

    w, h, px = read_png(src)
    px = key_magenta(w, h, px)
    x0, y0, x1, y1 = bbox(w, h, px)
    # a little air so the outline is never cut
    m = 4
    x0, y0, x1, y1 = max(0, x0 - m), max(0, y0 - m), min(w - 1, x1 + m), min(h - 1, y1 + m)
    cw, ch, cpx = crop(w, h, px, x0, y0, x1, y1)
    nh = min(height, ch)
    nw = max(1, round(cw * nh / ch))
    out = shrink(cw, ch, cpx, nw, nh)
    write_png(dst, nw, nh, out)
    print("%s: cropped %dx%d at (%d,%d), saved %dx%d" % (dst, cw, ch, x0, y0, nw, nh))

    if icon:
        # her head: the top of the silhouette, as wide as she is there
        hh = round(ch * 0.42)
        hx0, hy0, hx1, hy1 = bbox(cw, hh, cpx[:cw * hh * 4])
        hw, hhh, hpx = crop(cw, hh, cpx, hx0, hy0, hx1, hy1)
        n, sq = pad_square(hw, hhh, hpx)
        write_png(icon, 64, 64, shrink(n, n, sq, 64, 64))
        print("%s: head %dx%d -> 64x64" % (icon, hw, hhh))


if __name__ == "__main__":
    main()
