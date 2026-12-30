"""Original engine fixture. All dimensions below are authored in glTF meters (+Z front)."""
import argparse
import json
from pathlib import Path
import struct
import zlib


def png(width, height, pixels):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    rows = b"".join(b"\0" + pixels[y * width * 4:(y + 1) * width * 4] for y in range(height))
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b"")


def boxes(extents):
    vertices, indices = [], []
    for low, high in extents:
        for axis in range(3):
            for sign in (-1, 1):
                # cross(U, up) points out of the box. V increases down the face.
                u, up = (axis + 1) % 3, (axis + 2) % 3
                normal, tangent = [0] * 3, [0] * 3
                normal[axis], tangent[u] = sign, sign
                base = len(vertices)
                for s, t in ((0, 0), (0, 1), (1, 1), (1, 0)):
                    point = list(low)
                    point[axis] = high[axis] if sign > 0 else low[axis]
                    point[u] = high[u] if (s == 1) == (sign > 0) else low[u]
                    point[up] = low[up] if t else high[up]
                    vertices.append((*point, *normal, *tangent, -1, s, t))
                indices.extend(base + i for i in (0, 1, 2, 0, 2, 3))
    return vertices, indices


def generate():
    data, views, accessors = bytearray(), [], []

    def view(payload, **layout):
        data.extend(bytes(-len(data) % 4))
        views.append(dict(buffer=0, byteOffset=len(data), byteLength=len(payload), **layout))
        data.extend(payload)
        return len(views) - 1

    def accessor(view_index, offset, component, shape, count, **bounds):
        accessors.append(dict(bufferView=view_index, byteOffset=offset, componentType=component,
                              type=shape, count=count, **bounds))
        return len(accessors) - 1

    def primitive(extents, material):
        vertices, indices = boxes(extents)
        stream = view(b"".join(struct.pack("<12f", *v) for v in vertices), byteStride=48, target=34962)
        bounds = dict(min=[min(v[i] for v in vertices) for i in range(3)],
                      max=[max(v[i] for v in vertices) for i in range(3)])
        attrs = {semantic: accessor(stream, offset, 5126, shape, len(vertices),
                                    **(bounds if semantic == "POSITION" else {}))
                 for semantic, offset, shape in (("POSITION", 0, "VEC3"), ("NORMAL", 12, "VEC3"),
                                                 ("TANGENT", 24, "VEC4"), ("TEXCOORD_0", 40, "VEC2"))}
        # Prefix padding exercises a nonzero offset in the index accessor too.
        index_view = view(b"\0\0" + struct.pack(f"<{len(indices)}H", *indices), target=34963)
        return dict(attributes=attrs, indices=accessor(index_view, 2, 5123, "SCALAR", len(indices)), material=material)

    pads = [((-.75, 0, -.375), (.75, .125, .5)), ((-.75, .125, -.375), (.75, .75, -.25))]
    frame = [((-.6875, .125, -.25), (-.625, .4375, .375)),
             ((.625, .125, -.25), (.6875, .4375, .375)),
             ((.0625, .75, -.375), (.1875, 1.875, -.25))]
    primitives = [primitive(pads, 0), primitive(frame, 1)]
    palette = [(224, 86, 45, 255), (34, 144, 151, 255), (49, 62, 119, 255), (239, 191, 81, 255)]
    chart = bytes(c for y in range(8) for x in range(8) for c in palette[(y >= 4) * 2 + (x >= 4)])
    images = [dict(bufferView=view(png(w, w, pixels)), mimeType="image/png")
              for w, pixels in ((8, chart), (1, bytes((128, 128, 255, 255))))]
    doc = dict(asset=dict(version="2.0", generator="Alpine Engine original fixture"),
               scene=0, scenes=[dict(nodes=[0])],
               nodes=[dict(name="Carrier", translation=[0, .25, 0], children=[1]),
                      dict(name="Body", translation=[.25, .125, -.125], mesh=0, children=[2]),
                      dict(name="Grip", matrix=[1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, .125, 1.875, -.3125, 1])],
               meshes=[dict(primitives=primitives)], materials=[
                   dict(name="Upholstery", normalTexture=dict(index=1), pbrMetallicRoughness=dict(
                       baseColorTexture=dict(index=0), metallicFactor=0, roughnessFactor=.875)),
                   dict(name="Alloy", normalTexture=dict(index=1), pbrMetallicRoughness=dict(
                       baseColorFactor=[.375, .4375, .5, 1], metallicFactor=.75, roughnessFactor=.375))],
               textures=[dict(source=i, sampler=0) for i in range(2)],
               samplers=[dict(magFilter=9728, minFilter=9728, wrapS=33071, wrapT=33071)],
               images=images, buffers=[dict(byteLength=len(data))], bufferViews=views, accessors=accessors)
    description = json.dumps(doc, separators=(",", ":")).encode()
    description += b" " * (-len(description) % 4)
    data.extend(bytes(-len(data) % 4))
    return (struct.pack("<4sIII4s", b"glTF", 2, 28 + len(description) + len(data), len(description), b"JSON")
            + description + struct.pack("<I4s", len(data), b"BIN\0") + data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=Path(__file__).with_name("chair.glb"))
    parser.parse_args().out.write_bytes(generate())
