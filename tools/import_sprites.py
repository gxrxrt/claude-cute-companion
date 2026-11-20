"""Turns sprite frames (PNG) into hooks/sprites.ts, the data the mod draws.

    py tools/import_sprites.py [sprites-dir] [out-file]

Defaults: sprites/ and hooks/sprites.ts. Standard library only (no Pillow).

Layout of the sprites folder:

    sprites/
      sprite.json          optional: {"fps": {"idle": 6}, "groups": {"hair": {"hue": [340, 45], "minSat": 0.6}}}
      idle/frame_000.png   one folder per mood, frames in name order
      typing/...

All frames are drawn the same way up (facing the viewer) on canvases of one
size. The importer crops them all to one shared box, so she stands still
between moods, and stores each frame as runs of palette indices.

Skins: the base art is drawn with orange hair and a green hoodie. A color
joins a group ('hair' or 'hood') when its hue is inside the group's window and
it is saturated and bright enough (HSV); skin, which shares hair's hue, is
kept out by saturation. The mod recolors each group per skin at run time
(hooks/sprite.ts), keeping each pixel's shading relative to the group's most
common color.
"""

import base64
import colorsys
import json
import os
import struct
import sys
import zlib

# Per group, one window or a list of them: a hue range in degrees (it may
# wrap past 360), and the least HSV saturation and value a member has. Tuned
# on the PixelLab girl: her hair runs from deep red shadows (340-360) through
# orange to pale yellow highlights; her skin and blush share the reds and
# oranges but are paler, and her lips sit at 0-5; her hoodie's shadows lean
# blue up to 212, her shorts start at 228.
DEFAULT_GROUPS = {
    "hair": [
        {"hue": [335, 360], "minSat": 0.6, "minVal": 0.1},
        {"hue": [6, 30], "minSat": 0.6, "minVal": 0.1},
        {"hue": [30, 50], "minSat": 0.4, "minVal": 0.5},
    ],
    "hood": {"hue": [100, 212], "minSat": 0.4, "minVal": 0.25},
}
DEFAULT_FPS = 8


# ------------------------------------------------------------------ PNG I/O


def read_png(path):
    """RGBA rows of a non-interlaced PNG: (width, height, bytes)."""
    with open(path, "rb") as f:
        data = f.read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(path + ": not a PNG")
    pos = 8
    idat = b""
    palette = None
    trns = None
    while pos < len(data):
        (length,) = struct.unpack(">I", data[pos : pos + 4])
        kind = data[pos + 4 : pos + 8]
        body = data[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if kind == b"IHDR":
            w, h, depth, ctype, _, _, interlace = struct.unpack(">IIBBBBB", body)
            if interlace:
                raise ValueError(path + ": interlaced PNG is not supported")
        elif kind == b"PLTE":
            palette = [tuple(body[i : i + 3]) for i in range(0, len(body), 3)]
        elif kind == b"tRNS":
            trns = body
        elif kind == b"IDAT":
            idat += body
        elif kind == b"IEND":
            break
    raw = zlib.decompress(idat)
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[ctype]
    bits = depth * channels
    stride = (w * bits + 7) // 8
    bpp = max(1, bits // 8)
    rows = []
    prev = bytearray(stride)
    i = 0
    for _ in range(h):
        ftype = raw[i]
        line = bytearray(raw[i + 1 : i + 1 + stride])
        i += 1 + stride
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if ftype == 1:
                line[x] = (line[x] + a) & 255
            elif ftype == 2:
                line[x] = (line[x] + b) & 255
            elif ftype == 3:
                line[x] = (line[x] + ((a + b) >> 1)) & 255
            elif ftype == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(bytes(line))
        prev = line

    out = bytearray(w * h * 4)
    for y, line in enumerate(rows):
        for x in range(w):
            o = (y * w + x) * 4
            if ctype == 6 and depth == 8:
                out[o : o + 4] = line[x * 4 : x * 4 + 4]
            elif ctype == 2 and depth == 8:
                out[o : o + 3] = line[x * 3 : x * 3 + 3]
                out[o + 3] = 255
            elif ctype == 3:
                per = 8 // depth
                byte = line[x // per]
                shift = 8 - depth * (x % per + 1)
                idx = (byte >> shift) & ((1 << depth) - 1)
                out[o : o + 3] = bytes(palette[idx])
                out[o + 3] = trns[idx] if trns and idx < len(trns) else 255
            elif ctype == 0 and depth == 8:
                out[o : o + 3] = bytes([line[x]] * 3)
                out[o + 3] = 255
            elif ctype == 4 and depth == 8:
                out[o : o + 3] = bytes([line[x * 2]] * 3)
                out[o + 3] = line[x * 2 + 1]
            else:
                raise ValueError("%s: PNG color type %d, depth %d not supported" % (path, ctype, depth))
    return w, h, bytes(out)


def write_png(path, w, h, rgba):
    """For the preview and the test frames."""
    raw = b"".join(b"\x00" + rgba[y * w * 4 : (y + 1) * w * 4] for y in range(h))

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)))
        f.write(chunk(b"IDAT", zlib.compress(raw, 9)))
        f.write(chunk(b"IEND", b""))


# ------------------------------------------------------------------ colors


def hex_rgb(s):
    n = int(s.lstrip("#"), 16)
    return (n >> 16) & 255, (n >> 8) & 255, n & 255


def rgb_hex(c):
    return "#%02x%02x%02x" % c


def hue_sat(c):
    h, s, v = colorsys.rgb_to_hsv(c[0] / 255, c[1] / 255, c[2] / 255)
    return h * 360, s, v


def group_of(c, groups):
    h, s, v = hue_sat(c)
    for name, rules in groups.items():
        for rule in rules if isinstance(rules, list) else [rules]:
            lo, hi = rule["hue"]
            inside = lo <= h <= hi if lo <= hi else (h >= lo or h <= hi)
            if inside and s >= rule.get("minSat", 0) and v >= rule.get("minVal", 0):
                return name
    return None


# ------------------------------------------------------------------ import


def load_frames(src):
    moods = {}
    for mood in sorted(os.listdir(src)):
        folder = os.path.join(src, mood)
        if not os.path.isdir(folder) or mood.startswith((".", "_")):
            continue
        names = sorted(n for n in os.listdir(folder) if n.lower().endswith(".png"))
        if names:
            moods[mood] = [read_png(os.path.join(folder, n)) for n in names]
    return moods


def import_sprites(src, out_path):
    cfg = {}
    cfg_path = os.path.join(src, "sprite.json")
    if os.path.exists(cfg_path):
        with open(cfg_path, encoding="utf-8") as f:
            cfg = json.load(f)
    keys = dict(DEFAULT_GROUPS, **cfg.get("groups", {}))
    fps = cfg.get("fps", {})

    moods = load_frames(src)
    if not moods:
        raise SystemExit("no frames under " + src)
    sizes = {(w, h) for frames in moods.values() for (w, h, _) in frames}
    if len(sizes) != 1:
        raise SystemExit("frames differ in size: %s" % sorted(sizes))
    (W, H) = sizes.pop()

    # One box around every opaque pixel of every frame.
    x0, y0, x1, y1 = W, H, -1, -1
    for frames in moods.values():
        for (_, _, px) in frames:
            for y in range(H):
                for x in range(W):
                    if px[(y * W + x) * 4 + 3] >= 128:
                        x0, y0, x1, y1 = min(x0, x), min(y0, y), max(x1, x), max(y1, y)
    if x1 < 0:
        raise SystemExit("every frame is empty")
    bw, bh = x1 - x0 + 1, y1 - y0 + 1
    # Square, her feet on the bottom row, centered across; one pixel of air.
    S = max(bw, bh) + 2
    ox = x0 - (S - bw) // 2
    oy = y1 + 1 - (S - 1)

    palette = []
    index = {}
    packed = {}
    for mood, frames in moods.items():
        packed[mood] = []
        for (_, _, px) in frames:
            cells = bytearray(S * S)
            for y in range(S):
                for x in range(S):
                    sx, sy = x + ox, y + oy
                    if not (0 <= sx < W and 0 <= sy < H):
                        continue
                    o = (sy * W + sx) * 4
                    if px[o + 3] < 128:
                        continue
                    c = (px[o], px[o + 1], px[o + 2])
                    if c not in index:
                        palette.append(c)
                        index[c] = len(palette)
                    cells[y * S + x] = index[c]
            packed[mood].append(cells)
    if len(palette) > 255:
        raise SystemExit("%d colors; reduce them (PixelLab: max_colors) to 255 or fewer" % len(palette))

    # Runs of (length, index), base64.
    def rle(cells):
        out = bytearray()
        i = 0
        while i < len(cells):
            v = cells[i]
            n = 1
            while i + n < len(cells) and cells[i + n] == v and n < 255:
                n += 1
            out += bytes([n, v])
            i += n
        return base64.b64encode(bytes(out)).decode()

    # Per group, the color most pixels have, bright ones counting more (an
    # outline shade is common too): what the skin's own color replaces.
    counts = {}
    for frames in packed.values():
        for cells in frames:
            for v in cells:
                if v:
                    counts[v] = counts.get(v, 0) + 1
    groups = [group_of(c, keys) for c in palette]
    anchors = {}
    for name in keys:
        members = [i + 1 for i, g in enumerate(groups) if g == name]
        if members:
            anchors[name] = rgb_hex(palette[max(members, key=lambda i: counts.get(i, 0) * hue_sat(palette[i - 1])[2]) - 1])

    pack = {
        "size": S,
        "palette": [rgb_hex(c) for c in palette],
        "groups": [g or "" for g in groups],
        "anchors": anchors,
        "moods": {m: {"fps": fps.get(m, DEFAULT_FPS), "frames": [rle(c) for c in fr]} for m, fr in packed.items()},
    }
    body = json.dumps(pack, separators=(",", ":"))
    with open(out_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("// Generated by tools/import_sprites.py from sprites/. Do not edit by hand.\n")
        f.write("import type { SpritePack } from './sprite.js'\n\n")
        f.write("export const SPRITES: SpritePack | null = " + body + "\n")

    frames_total = sum(len(v) for v in packed.values())
    print("%s: %d moods, %d frames, %dx%d px, %d colors, %d KB"
          % (out_path, len(packed), frames_total, S, S, len(palette), len(body) // 1024))
    for name in keys:
        n = sum(1 for g in groups if g == name)
        print("  %s: %d colors, anchor %s" % (name, n, anchors.get(name, "none")))


if __name__ == "__main__":
    here = os.path.dirname(os.path.abspath(__file__))
    root = os.path.dirname(here)
    src = sys.argv[1] if len(sys.argv) > 1 else os.path.join(root, "sprites")
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(root, "hooks", "sprites.ts")
    import_sprites(src, out)
