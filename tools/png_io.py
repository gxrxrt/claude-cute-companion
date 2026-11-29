"""PNG input and output for the desktop art pipeline."""

import struct
import zlib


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
