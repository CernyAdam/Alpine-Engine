"""Checked input primitives for the Alpine rigid/1 offline profile."""
import json
import math
import struct
import unicodedata
import uuid
import zlib


def require(condition, path, message):
    if not condition:
        raise ValueError(f"{path}: {message}")


def parse_json(data, path):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, key, "duplicate JSON key")
            result[key] = value
        return result

    try:
        return json.loads(data.decode("utf-8"), object_pairs_hook=unique)
    except (UnicodeError, RecursionError, ValueError) as error:
        raise ValueError(f"{path}: {error}") from error


def fields(obj, path, required="", optional=""):
    require(type(obj) is dict, path, "expected object")
    for key in obj.keys() - set((required + " " + optional).split()):
        if key == "extensions":
            require(type(obj[key]) is dict, path + ".extensions", "expected object")
        else:
            raise ValueError(f"{path}.{key}: outside rigid/1 profile")
    for key in required.split():
        require(key in obj, f"{path}.{key}", "missing")


def array(value, path, maximum, minimum=1):
    require(type(value) is list and minimum <= len(value) <= maximum, path,
            f"expected {minimum}..{maximum} elements")
    return value


def integer(value, path, low, high):
    require(type(value) is int and low <= value <= high, path, f"expected integer {low}..{high}")
    return value


def index(value, path, items):
    return integer(value, path, 0, len(items) - 1)


def number(value, path, low=-3.4028234e38, high=3.4028234e38):
    require(type(value) in (float, int) and low <= value <= high, path, "number outside finite range")
    return float(value)


def vector(value, path, size, low=-3.4028234e38, high=3.4028234e38):
    return [number(v, f"{path}[{i}]", low, high) for i, v in enumerate(array(value, path, size, size))]


def name(value, path):
    require(type(value) is str and 0 < len(value) <= 128 and value.isprintable()
            and value == unicodedata.normalize("NFC", value), path, "expected printable NFC name")
    return value


def stable_ids(side):
    fields(side, "sidecar", "schema source importer rights assetId slots sockets")
    require(type(side["schema"]) is int and side["schema"] == 1, "sidecar.schema", "expected 1")
    require(side["importer"] == "alpine.rigid/1", "sidecar.importer", "unknown version")
    require(isinstance(side["rights"], str) and side["rights"].strip(), "sidecar.rights", "missing rights")
    seen = set()

    def check_id(value, path):
        try:
            require(str(uuid.UUID(str(value))) == value and value not in seen, path, "duplicate or noncanonical UUID")
        except ValueError as error:
            raise ValueError(f"{path}: invalid or duplicate UUID") from error
        seen.add(value)

    check_id(side["assetId"], "sidecar.assetId")
    for key in ("slots", "sockets"):
        mapping = side[key]
        require(type(mapping) is dict and len(mapping) <= 64, "sidecar." + key, "expected bounded name map")
        names = set()
        for spelling, ident in mapping.items():
            path = f"sidecar.{key}.{spelling}"
            folded = name(spelling, path).casefold()
            require(folded not in names, path, "ambiguous name")
            names.add(folded)
            check_id(ident, path)


def glb(data):
    require(len(data) >= 28, "GLB.header", "truncated")
    magic, version, length = struct.unpack_from("<4sII", data)
    require((magic, version, length) == (b"glTF", 2, len(data)), "GLB.header", "invalid magic/version/length")
    pos = 12
    chunks = []
    for expected in (b"JSON", b"BIN\0"):
        path = f"GLB.chunk[{len(chunks)}]"
        require(pos + 8 <= length, path, "truncated header")
        size, tag = struct.unpack_from("<I4s", data, pos)
        pos += 8
        require(tag == expected and size % 4 == 0 and size <= length - pos, path, "invalid type/extent")
        if not chunks:
            require(size <= 128 * 1024, path, "JSON exceeds 128 KiB")
        chunks.append(data[pos:pos + size])
        pos += size
    require(pos == length, "GLB.chunks", "unexpected trailing data")
    return parse_json(chunks[0], "GLB.JSON"), chunks[1]


def decode_png(data, path):
    """Single IDAT, top-down unfiltered RGBA8 rows. Check before inflating."""
    require(data[:8] == b"\x89PNG\r\n\x1a\n", path, "invalid PNG signature")
    pos = 8
    for expected in (b"IHDR", b"IDAT", b"IEND"):
        require(pos + 12 <= len(data), path, "truncated PNG chunk")
        size, tag = struct.unpack_from(">I4s", data, pos)
        require(tag == expected and size <= len(data) - pos - 12, path, "unsupported PNG chunk or extent")
        body = data[pos + 8:pos + 8 + size]
        crc, = struct.unpack_from(">I", data, pos + size + 8)
        require(crc == zlib.crc32(body, zlib.crc32(tag)), path, "PNG CRC mismatch")
        pos += size + 12
        if tag == b"IHDR":
            require(size == 13, path, "invalid IHDR size")
            w, h, *encoding = struct.unpack(">IIBBBBB", body)
            require(1 <= w <= 256 and 1 <= h <= 256 and encoding == [8, 6, 0, 0, 0],
                    path, "expected noninterlaced RGBA8, 1..256 pixels per axis")
        elif tag == b"IDAT":
            pitch = w * 4 + 1
            decoder = zlib.decompressobj()
            try:
                rows = decoder.decompress(body, pitch * h + 1)
            except zlib.error as error:
                raise ValueError(f"{path}: invalid PNG deflate stream") from error
            require(len(rows) == pitch * h and decoder.eof and not decoder.unused_data,
                    path, "incorrect inflated length or trailing stream")
            require(all(rows[i] == 0 for i in range(0, len(rows), pitch)), path, "unsupported PNG row filter")
        else:
            require(size == 0 and pos == len(data), path, "invalid PNG end")
    return w, h, b"".join(rows[i + 1:i + pitch] for i in range(0, len(rows), pitch))


BASIS = (-1, 1, -1, 1)
IDENTITY = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]


def product(a, b):
    return [sum(a[i * 4 + k] * b[k * 4 + j] for k in range(4)) for i in range(4) for j in range(4)]


def local_matrix(node, path):
    if "matrix" in node:
        require(not node.keys() & {"scale", "rotation", "translation"}, path + ".matrix", "also defines TRS")
        m = vector(node["matrix"], path + ".matrix", 16)
        require(m[3::4] == [0, 0, 0, 1], path + ".matrix", "expected affine transform")
        axes = [m[i:i + 3] for i in (0, 4, 8)]
        lengths = [math.hypot(*axis) for axis in axes]
        require(min(lengths) > 0, path + ".matrix", "singular transform")
        for i, j in ((0, 1), (0, 2), (1, 2)):
            dot = sum(a * b for a, b in zip(axes[i], axes[j]))
            require(abs(dot) <= 1e-5 * lengths[i] * lengths[j], path + ".matrix", "shear outside profile")
    else:
        s = vector(node.get("scale", [1] * 3), path + ".scale", 3)
        require(all(s), path + ".scale", "singular transform")
        t = vector(node.get("translation", [0] * 3), path + ".translation", 3)
        q = vector(node.get("rotation", [0, 0, 0, 1]), path + ".rotation", 4)
        length = math.hypot(*q)
        require(abs(length - 1) <= 1e-5, path + ".rotation", "expected unit quaternion")
        x, y, z, w = (v / length for v in q)
        m = [1-2*(y*y+z*z), 2*(x*y+z*w), 2*(x*z-y*w), 0,
             2*(x*y-z*w), 1-2*(x*x+z*z), 2*(y*z+x*w), 0,
             2*(x*z+y*w), 2*(y*z-x*w), 1-2*(x*x+y*y), 0, *t, 1]
        for i in range(12):
            m[i] *= s[i // 4]
    # A glTF column-major array already lists the rows of its row-vector transpose.
    return [v * BASIS[i // 4] * BASIS[i % 4] for i, v in enumerate(m)]
