"""Writes the biggest picture in a Windows .ico as a PNG, so the database and shared note files get the same icons on
Linux that Explorer shows. Only the standard library: the icons are 32-bit BGRA bitmaps, read here and written out
as RGBA PNG.

Usage: ico-to-png.py <file.ico> <out.png>
"""
import struct
import sys
import zlib


def biggest(data):
    count = struct.unpack_from("<HHH", data)[2]
    frames = [struct.unpack_from("<BBBBHHII", data, 6 + 16 * i) for i in range(count)]
    width, height, _, _, _, _, size, offset = max(frames, key=lambda f: (f[0] or 256) * (f[1] or 256))
    return (width or 256), (height or 256), data[offset:offset + size]


def rgba(width, height, frame):
    if frame[:4] == b"\x89PNG":
        return None
    header, bits = struct.unpack_from("<I", frame)[0], struct.unpack_from("<H", frame, 14)[0]
    if bits != 32:
        raise SystemExit(f"only 32-bit icons are handled, this one is {bits}-bit")
    rows = []
    for y in range(height):
        # A bitmap stores its bottom row first.
        start = header + (height - 1 - y) * width * 4
        row = bytearray(frame[start:start + width * 4])
        row[0::4], row[2::4] = row[2::4], row[0::4]
        rows.append(b"\x00" + bytes(row))
    return b"".join(rows)


def png(width, height, pixels):
    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(pixels, 9)) + chunk(b"IEND", b""))


def main(source, target):
    with open(source, "rb") as f:
        width, height, frame = biggest(f.read())
    pixels = rgba(width, height, frame)
    with open(target, "wb") as f:
        f.write(frame if pixels is None else png(width, height, pixels))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
