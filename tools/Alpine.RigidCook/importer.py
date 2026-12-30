"""Decode the rigid/1 interchange profile to platform-independent E2 material streams."""
import math
import struct

from rigid_profile import (BASIS, IDENTITY, array, decode_png, fields, glb, index, integer, local_matrix,
                     name, number, product, require, vector)


class Streams:
    def __init__(self, doc, binary):
        buffers = array(doc["buffers"], "buffers", 1)
        fields(buffers[0], "buffers[0]", "byteLength")
        size = integer(buffers[0]["byteLength"], "buffers[0].byteLength", 1, len(binary))
        require(len(binary) - size < 4 and not any(binary[size:]), "buffers[0].byteLength", "invalid BIN padding")
        self.views = []
        self.view_roles = {}
        for i, v in enumerate(array(doc["bufferViews"], "bufferViews", 256)):
            p = f"bufferViews[{i}]"
            fields(v, p, "buffer byteLength", "byteOffset byteStride target")
            index(v["buffer"], p + ".buffer", buffers)
            start = integer(v.get("byteOffset", 0), p + ".byteOffset", 0, size)
            length = integer(v["byteLength"], p + ".byteLength", 1, size - start)
            stride = None
            if "byteStride" in v:
                stride = integer(v["byteStride"], p + ".byteStride", 4, 252)
                require(stride % 4 == 0, p + ".byteStride", "expected multiple of four")
            target = v.get("target")
            if "target" in v:
                require(type(target) is int and target in (34962, 34963), p + ".target", "unsupported")
            self.views.append((memoryview(binary)[start:start + length], start, stride, target))
        self.accessors = array(doc["accessors"], "accessors", 256)
        self.used = set()
        self.vertex_accessors = {}

    def view(self, ref, role, p):
        i = index(ref, p, self.views)
        data, start, stride, target = self.views[i]
        require(self.view_roles.setdefault(i, role) == role, p, "buffer view has mixed uses")
        expected = {"vertex": 34962, "index": 34963, "image": None}[role]
        require(target is None or target == expected, f"bufferViews[{i}].target", "incompatible use")
        require(stride is None or role == "vertex", f"bufferViews[{i}].byteStride", "only vertices may be strided")
        return data, start, stride

    def accessor(self, ref, p, semantic, remaining, expected_count=None):
        i = index(ref, p, self.accessors)
        self.used.add(i)
        a = self.accessors[i]
        p = f"accessors[{i}]"
        fields(a, p, "componentType type count bufferView", "byteOffset min max")
        indices = semantic == "indices"
        components = {"indices": 1, "POSITION": 3, "NORMAL": 3, "TANGENT": 4, "TEXCOORD_0": 2}[semantic]
        shape = "SCALAR" if indices else f"VEC{components}"
        require(a["type"] == shape, p + ".type", f"{semantic} requires {shape}")
        formats = {5121: "B", 5123: "H", 5125: "I"} if indices else {5126: "f"}
        component = a["componentType"]
        require(type(component) is int and component in formats, p + ".componentType", "unsupported for " + semantic)
        element = struct.Struct("<" + formats[component] * components)
        count = integer(a["count"], p + ".count", 1, remaining)
        require(expected_count is None or expected_count == count, p + ".count", "mismatched vertex counts")
        data, start, stride = self.view(a["bufferView"], "index" if indices else "vertex", p + ".bufferView")
        if not indices and stride is None:
            previous = self.vertex_accessors.setdefault(a["bufferView"], i)
            require(previous == i, f"bufferViews[{a['bufferView']}].byteStride", "required for shared vertex view")
        stride = stride or element.size
        offset = integer(a.get("byteOffset", 0), p + ".byteOffset", 0, len(data))
        align = element.size if indices else 4
        require(offset % align == 0 and (start + offset) % align == 0, p + ".byteOffset", "misaligned component")
        require(stride >= element.size and (count-1)*stride + element.size <= len(data)-offset,
                p + ".count", "accessor exceeds view or stride")
        values = [element.unpack_from(data, offset + j * stride) for j in range(count)]
        require(all(math.isfinite(x) for v in values for x in v), p, "nonfinite " + semantic)
        if indices:
            restart = (1 << (8 * element.size)) - 1
            require(all(v[0] != restart for v in values), p, "reserved primitive-restart index")
        for key, op in (("min", min), ("max", max)):
            if key in a or semantic == "POSITION":
                expected = vector(a.get(key), p + "." + key, components)
                if not indices:
                    expected = element.unpack(element.pack(*expected))
                require(all(x == op(v[k] for v in values) for k, x in enumerate(expected)), p + "." + key,
                        "declared bounds differ from stream")
        return values


def geometry(doc, streams, materials):
    mesh_list = array(doc["meshes"], "meshes", 1)
    mesh = mesh_list[0]
    fields(mesh, "meshes[0]", "primitives", "name")
    vertices, indices = bytearray(), bytearray()
    ranges = []
    for i, prim in enumerate(array(mesh["primitives"], "meshes[0].primitives", 32)):
        p = f"meshes[0].primitives[{i}]"
        fields(prim, p, "attributes indices material", "mode")
        integer(prim.get("mode", 4), p + ".mode", 4, 4)
        attrs = prim["attributes"]
        fields(attrs, p + ".attributes", "POSITION NORMAL TANGENT TEXCOORD_0")
        base = len(vertices) // 48
        available = 8192 - base
        pos = streams.accessor(attrs["POSITION"], p + ".attributes.POSITION", "POSITION", available)
        normal, tangent, uv = [streams.accessor(attrs[k], p + ".attributes." + k, k, available, len(pos))
                               for k in ("NORMAL", "TANGENT", "TEXCOORD_0")]
        for j, (v, n, t, st) in enumerate(zip(pos, normal, tangent, uv)):
            for attr, direction in (("NORMAL", n), ("TANGENT", t[:3])):
                require(abs(math.hypot(*direction) - 1) <= 1e-5, f"{p}.attributes.{attr}[{j}]", "expected unit vector")
            require(t[3] in (-1, 1) and abs(sum(a*b for a, b in zip(n, t))) <= 1e-5,
                    f"{p}.attributes.TANGENT[{j}]", "invalid tangent frame")
            # A proper rotation preserves winding and tangent W.
            converted = [x * sign for vec in (v, n, t[:3]) for x, sign in zip(vec, BASIS)]
            vertices.extend(struct.pack("<12f", *converted, t[3], *st))
        first = len(indices) // 2
        values = streams.accessor(prim["indices"], p + ".indices", "indices", 32768 - first)
        require(len(values) % 3 == 0, p + ".indices", "incomplete triangle")
        for j, (value,) in enumerate(values):
            require(value < len(pos), f"{p}.indices[{j}]", "index exceeds vertex count")
            indices.extend(struct.pack("<H", base + value))
        mat = materials[index(prim["material"], p + ".material", materials)]
        ranges.append(dict(firstIndex=first, indexCount=len(values), firstVertex=base,
                           vertexCount=len(pos), slotId=mat["slotId"]))
    return vertices, indices, ranges


def appearance(doc, streams, slots):
    payloads, textures, materials = {}, [], []
    images = array(doc.get("images", []), "images", 8, 0)
    for i, image in enumerate(images):
        p = f"images[{i}]"
        fields(image, p, "mimeType bufferView", "name")
        require(image["mimeType"] == "image/png", p + ".mimeType", "expected image/png")
        data, _, _ = streams.view(image["bufferView"], "image", p + ".bufferView")
        w, h, rgba = decode_png(data, p)
        key = f"image-{i}.rgba8"
        payloads[key] = rgba
        textures.append(dict(payload=key, width=w, height=h))
    samplers = []
    for i, s in enumerate(array(doc.get("samplers", []), "samplers", 8, 0)):
        p = f"samplers[{i}]"
        fields(s, p, "magFilter minFilter", "wrapS wrapT name")
        config = tuple(integer(s.get(k, 10497), p + "." + k, 0, 65535)
                       for k in ("magFilter", "minFilter", "wrapS", "wrapT"))
        modes = {(9728, 9728, 33071, 33071): "nearest/clamp", (9729, 9729, 10497, 10497): "linear/repeat"}
        require(config in modes, p, "unsupported sampler")
        samplers.append(modes[config])
    bindings = []
    for i, tex in enumerate(array(doc.get("textures", []), "textures", 16, 0)):
        p = f"textures[{i}]"
        fields(tex, p, "source sampler", "name")
        bindings.append(dict(image=index(tex["source"], p + ".source", images),
                             sampler=samplers[index(tex["sampler"], p + ".sampler", samplers)]))
    used_slots = set()
    for i, m in enumerate(array(doc["materials"], "materials", 32)):
        p = f"materials[{i}]"
        fields(m, p, "name", "pbrMetallicRoughness normalTexture occlusionTexture emissiveTexture emissiveFactor "
                             "doubleSided alphaMode alphaCutoff")
        slot = name(m["name"], p + ".name")
        require(slot in slots and slot not in used_slots, p + ".name", "missing or ambiguous stable slot")
        used_slots.add(slot)
        pbr = m.get("pbrMetallicRoughness", {})
        pp = p + ".pbrMetallicRoughness"
        fields(pbr, pp, "", "baseColorFactor metallicFactor roughnessFactor baseColorTexture metallicRoughnessTexture")
        maps = {}
        for owner, path, key, encoding, extra in (
                (pbr, pp, "baseColorTexture", "sRGB", ""), (pbr, pp, "metallicRoughnessTexture", "linear", ""),
                (m, p, "normalTexture", "linear", "scale"), (m, p, "occlusionTexture", "linear", "strength"),
                (m, p, "emissiveTexture", "sRGB", "")):
            if key in owner:
                info = owner[key]
                loc = path + "." + key
                fields(info, loc, "index", "texCoord " + extra)
                integer(info.get("texCoord", 0), loc + ".texCoord", 0, 0)
                maps[key] = dict(**bindings[index(info["index"], loc + ".index", bindings)], encoding=encoding)
                if extra:
                    maps[key][extra] = number(info.get(extra, 1), loc + "." + extra, 0, 1)
        mode = m.get("alphaMode", "OPAQUE")
        require(mode in ("OPAQUE", "MASK"), p + ".alphaMode", "unsupported alpha mode")
        sided = m.get("doubleSided", False)
        require(type(sided) is bool, p + ".doubleSided", "expected boolean")
        materials.append(dict(slotId=slots[slot], name=slot, maps=maps, alphaMode=mode, doubleSided=sided,
                              alphaCutoff=number(m.get("alphaCutoff", .5), p + ".alphaCutoff", 0, 1),
                              baseColorFactor=vector(pbr.get("baseColorFactor", [1]*4), pp + ".baseColorFactor", 4, 0, 1),
                              metallicFactor=number(pbr.get("metallicFactor", 1), pp + ".metallicFactor", 0, 1),
                              roughnessFactor=number(pbr.get("roughnessFactor", 1), pp + ".roughnessFactor", 0, 1),
                              emissiveFactor=vector(m.get("emissiveFactor", [0]*3), p + ".emissiveFactor", 3, 0, 1)))
    require(used_slots == slots.keys(), "sidecar.slots", "unresolved material name")
    return payloads, textures, materials


def hierarchy(doc, sockets):
    nodes = array(doc["nodes"], "nodes", 64)
    scenes = array(doc["scenes"], "scenes", 1)
    index(doc["scene"], "scene", scenes)
    fields(scenes[0], "scenes[0]", "nodes", "name")
    roots = array(scenes[0]["nodes"], "scenes[0].nodes", len(nodes))
    result, seen, found = [None] * len(nodes), set(), set()
    mesh_nodes = []
    names = set()

    def walk(ref, parent, edge, depth):
        i = index(ref, edge, nodes)
        require(i not in seen and depth <= 16, edge, "repeated node, cycle or depth above 16")
        seen.add(i)
        node = nodes[i]
        p = f"nodes[{i}]"
        fields(node, p, "name", "mesh children translation rotation scale matrix")
        n = name(node["name"], p + ".name")
        require(n.casefold() not in names, p + ".name", "duplicate or case-colliding node name")
        names.add(n.casefold())
        local = local_matrix(node, p)
        world = product(local, result[parent]["world"] if parent is not None else IDENTITY)
        for v in world:
            number(v, p + ".world")
        record = dict(name=n, parent=parent, local=local, world=world)
        result[i] = record
        if n in sockets:
            require(n not in found, p + ".name", "ambiguous socket")
            found.add(n)
            record["socketId"] = sockets[n]
        if "mesh" in node:
            record["mesh"] = index(node["mesh"], p + ".mesh", doc["meshes"])
            mesh_nodes.append(i)
        if "children" in node:
            for j, child in enumerate(array(node["children"], p + ".children", len(nodes))):
                walk(child, i, f"{p}.children[{j}]", depth + 1)

    for j, root in enumerate(roots):
        walk(root, None, f"scenes[0].nodes[{j}]", 1)
    require(len(seen) == len(nodes), "nodes", "unreachable nodes or disconnected cycle")
    require(found == sockets.keys(), "sidecar.sockets", "unresolved socket name")
    require(len(mesh_nodes) == 1, "nodes.mesh", "expected one rigid mesh instance")
    return result, result[mesh_nodes[0]]["world"]


def convert(data, side):
    doc, binary = glb(data)
    fields(doc, "glTF", "asset scene scenes nodes meshes materials buffers bufferViews accessors",
           "images textures samplers extensionsUsed extensionsRequired")
    fields(doc["asset"], "asset", "version", "generator copyright")
    require(doc["asset"]["version"] == "2.0", "asset.version", "expected glTF 2.0")
    required = array(doc.get("extensionsRequired", []), "extensionsRequired", 32, 0)
    require(not required, "extensionsRequired", f"unsupported required extensions {required}")
    skipped = [name(x, "extensionsUsed") for x in array(doc.get("extensionsUsed", []), "extensionsUsed", 32, 0)]

    require(len(skipped) == len(set(skipped)), "extensionsUsed", "duplicate extension")

    def check_metadata(obj, path, depth=0, extension_data=False):
        require(depth <= 32, path, "JSON nesting exceeds 32")
        if isinstance(obj, dict):
            for k, v in obj.items():
                if k == "extensions" and not extension_data:
                    require(type(v) is dict and v.keys() <= set(skipped), path + ".extensions", "undeclared extension")
                    check_metadata(v, path + ".extensions", depth + 1, True)
                elif k in ("name", "generator", "copyright") and not extension_data:
                    name(v, path + "." + k)
                else:
                    check_metadata(v, path + "." + k, depth + 1, extension_data)
        elif isinstance(obj, list):
            for i, v in enumerate(obj):
                check_metadata(v, f"{path}[{i}]", depth + 1, extension_data)
        elif type(obj) is float:
            require(math.isfinite(obj), path, "nonfinite JSON value")

    check_metadata(doc, "glTF")
    streams = Streams(doc, binary)
    files, textures, materials = appearance(doc, streams, side["slots"])
    vertices, indices, submeshes = geometry(doc, streams, materials)
    require(len(streams.used) == len(streams.accessors), "accessors", "unused accessor outside profile")
    require(len(streams.view_roles) == len(streams.views), "bufferViews", "unused view outside profile")
    nodes, world = hierarchy(doc, side["sockets"])
    bounds = [[math.inf] * 3, [-math.inf] * 3]
    for v in struct.iter_unpack("<12f", vertices):
        for j in range(3):
            x = number(world[12+j] + sum(v[k]*world[4*k+j] for k in range(3)), "mesh.worldBounds")
            bounds[0][j] = min(bounds[0][j], x)
            bounds[1][j] = max(bounds[1][j], x)
    files.update({"vertices.f32le": vertices, "indices.u16le": indices})
    scene = dict(schema=1, mesh=dict(vertices="vertices.f32le", indices="indices.u16le", submeshes=submeshes,
                                     worldBounds=bounds), images=textures, materials=materials, nodes=nodes)
    return files, scene, sorted(set(skipped))
