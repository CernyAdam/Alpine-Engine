"""Read the pinned compiler outputs for the initial SDL graphics shader profile."""

import re


class CookError(Exception):
    pass


class BindingSlotMismatch(CookError):
    def __init__(self, layer, kind, name, expected, observed):
        super().__init__(f"{layer} {kind} slot {expected} ({name}) binding: expected slot {expected}, observed slot {observed}")
        self.layer, self.name = layer, name
        self.expected, self.observed = expected, observed


KINDS = {"uniformBuffer": "read", "sampledTexture2D": "read", "sampler": "sample"}
REGISTER = {"uniformBuffer": "b", "sampledTexture2D": "t", "sampler": "s"}
METAL_TABLE = {"uniformBuffer": "buffer", "sampledTexture2D": "texture", "sampler": "sampler"}
RESOURCE_SPACE = {"vertex": 0, "fragment": 2}
SAMPLER_SHIFT = 64
IDENTIFIER = r"[A-Za-z_][A-Za-z0-9_]*"


def require_equal(field, expected, observed):
    if expected != observed:
        raise CookError(f"{field}: expected {expected!r}, observed {observed!r}")


def validate_layout(layout):
    require_equal("layout schema", 1, layout.get("schema"))
    shaders = layout.get("shaders")
    if not isinstance(shaders, list) or not shaders:
        raise CookError("layout shaders must be a nonempty array")
    seen_ids = set()
    for shader in shaders:
        shader_id = shader["id"]
        if not re.fullmatch(r"[a-z][a-z0-9-]*\.(vert|frag)", shader_id) or shader_id in seen_ids:
            raise CookError(f"invalid or repeated shader ID {shader_id!r}")
        seen_ids.add(shader_id)
        stage = {"vert": "vertex", "frag": "fragment"}[shader_id.rsplit(".", 1)[1]]
        require_equal(f"{shader_id} stage", stage, shader["stage"])
        if not re.fullmatch(IDENTIFIER, shader["entry"]):
            raise CookError(f"{shader_id}: invalid entry {shader['entry']!r}")
        bindings = shader["bindings"]
        names = [row["name"] for row in bindings]
        if len(set(names)) != len(names):
            raise CookError(f"{shader_id}: duplicate binding name")
        for row in bindings:
            kind = row["kind"]
            if kind not in KINDS:
                raise CookError(f"{shader_id}: unsupported declared resource kind {kind!r}")
            require_equal(f"{shader_id} {row['name']} count", 1, row["count"])
            require_equal(f"{shader_id} {row['name']} access", KINDS[kind], row["access"])
            if kind == "uniformBuffer":
                for member in row["members"]:
                    require_equal(f"{shader_id} {member['name']} type", "float4", member["type"])
                    require_equal(f"{shader_id} {member['name']} size", 16, member["size"])
                    require_equal(f"{shader_id} {member['name']} offset alignment", 0, member["offset"] % 16)
        by_kind = {kind: sorted((row for row in bindings if row["kind"] == kind), key=lambda row: row["slot"])
                   for kind in KINDS}
        for kind, rows in by_kind.items():
            require_equal(f"{shader_id} {kind} slot sequence", list(range(len(rows))), [row["slot"] for row in rows])
        images, samplers = by_kind["sampledTexture2D"], by_kind["sampler"]
        require_equal(f"{shader_id} sampler count", len(images), len(samplers))
        if len(images) > SAMPLER_SHIFT or len(by_kind["uniformBuffer"]) > 4:
            raise CookError(f"{shader_id}: resource count exceeds the initial graphics profile")
        require_equal(f"{shader_id} declared sampler pairs",
                      {image["name"]: sampler["name"] for image, sampler in zip(images, samplers)},
                      pair_map(shader["samplerPairs"]))
    return shaders


def pair_map(pairs):
    result = {}
    for pair in pairs:
        result.setdefault(pair["texture"], set()).add(pair["sampler"])
    return {image: next(iter(names)) if len(names) == 1 else sorted(names) for image, names in result.items()}


def pairs_from(calls):
    return [{"texture": image, "sampler": sampler} for image, sampler in sorted(set(calls))]


def binding(name, kind, slot, physical, count=1, **layout):
    return {"name": name, "kind": kind, "slot": slot, "count": count,
            "access": KINDS.get(kind, "unknown"), "binding": physical, **layout}


def compare(shader, bindings, pairs=None, *, layer):
    observed = {}
    declared = {row["name"]: row for row in shader["bindings"]}
    for row in bindings:
        if row["name"] in observed:
            raise CookError(f"{layer} slot {row['slot']}: expected a unique binding, observed repeated {row['name']}")
        observed[row["name"]] = row
    for name in sorted(declared.keys() | observed.keys()):
        expected, actual = declared.get(name), observed.get(name)
        row = expected if expected is not None else actual
        location = f"{layer} {row['kind']} slot {row['slot']} ({name})"
        if expected is None or actual is None:
            require_equal(location, expected, actual)
        slot, kind = expected["slot"], expected["kind"]
        if slot != actual["slot"]:
            raise BindingSlotMismatch(layer, kind, name, slot, actual["slot"])
        space = RESOURCE_SPACE[shader["stage"]] + (kind == "uniformBuffer")
        if layer == "MSL":
            physical = f"{METAL_TABLE[kind]}({slot})"
        elif layer == "DXIL":
            physical = f"{REGISTER[kind]}{slot},space{space}"
        else:
            spirv_slot = slot + SAMPLER_SHIFT if kind == "sampler" else slot
            physical = f"set {space} binding {spirv_slot}"
        require_equal(f"{location} binding", physical, actual["binding"])
        for field in ("kind", "count", "access"):
            require_equal(f"{location} {field}", expected[field], actual[field])
        if kind == "uniformBuffer":
            expected_members = {member["name"]: member for member in expected["members"]}
            actual_members = {member["name"]: member for member in actual["members"]}
            for member in sorted(expected_members.keys() | actual_members.keys()):
                wanted, got = expected_members.get(member), actual_members.get(member)
                if wanted is None or got is None:
                    require_equal(f"{location} member {member}", wanted, got)
                for field in ("type", "offset", "size"):
                    require_equal(f"{location} member {member} {field}", wanted[field], got[field])
            require_equal(f"{location} byte size", expected["size"], actual["size"])
    if pairs is not None:
        wanted, got = pair_map(shader["samplerPairs"]), pair_map(pairs)
        for image in sorted(wanted.keys() | got.keys()):
            slot = observed.get(image, {}).get("slot", "unknown")
            require_equal(f"{layer} sampled texture slot {slot} ({image}) sampler", wanted.get(image), got.get(image))


def member_field(name, type_name, offset):
    return {"name": name, "type": type_name, "offset": offset, "size": 16 if type_name == "float4" else None}


def reflect_dxil(dump, entry, stage):
    expected_stage = {"vertex": "Vertex", "fragment": "Pixel"}[stage]
    if not re.search(rf"(?m)^; {expected_stage} Shader\s*$", dump):
        raise CookError(f"DXIL expected {expected_stage} shader in the runtime information")
    require_equal("DXIL entry", [entry], re.findall(r"(?m)^; EntryFunctionName: (\w+)\s*$", dump))
    table = re.search(r"(?m)^; Resource Bindings:\s*\n;\s*\n; Name [^\n]+\n; -[^\n]+\n((?:; [^\n]+\n)*)", dump)
    if not table:
        raise CookError("DXIL resource table missing or unreadable")
    bindings, ranges = [], {}
    for line in table[1].splitlines():
        fields = line.removeprefix("; ").split()
        if not fields:
            continue
        if len(fields) != 7:
            raise CookError(f"DXIL resource table row unreadable: {line}")
        name, resource, fmt, dimension, range_id, register, count = fields
        physical = re.fullmatch(r"(cb|[tsu])(\d+)(?:,space(\d+))?", register)
        if not physical:
            raise CookError(f"DXIL resource {name}: unrecognized slot {register!r}")
        prefix, slot, space = physical.groups()
        kind = {("texture", "f32", "2d"): "sampledTexture2D", ("sampler", "NA", "NA"): "sampler",
                ("cbuffer", "NA", "NA"): "uniformBuffer"}.get((resource, fmt, dimension), f"{resource}/{fmt}/{dimension}")
        layout = {}
        if kind == "uniformBuffer":
            definition = re.search(rf"(?ms)^; cbuffer {re.escape(name)}\s*\n(.*?)^;\s+\}} {re.escape(name)};"
                                   r"[^\n]*Size:\s*(\d+)\s*$", dump)
            if not definition:
                raise CookError(f"DXIL {register} ({name}): missing cbuffer layout")
            members = [member_field(member, type_name, int(offset)) for type_name, member, offset in re.findall(
                r"(?m)^;\s+(\S+)\s+(\w+);[ \t]+; Offset:[ \t]+(\d+)\s*$", definition[1])]
            layout = {"size": int(definition[2]), "members": members}
        bindings.append(binding(name, kind, int(slot), f"{prefix.removeprefix('c')}{slot},space{space or 0}",
                                int(count) if count.isdecimal() else count, **layout))
        ranges[range_id] = name

    handles = {handle: ranges.get({"0": "T", "3": "S"}[kind] + index)
               for handle, kind, index in re.findall(
                   r"(%\w+) = call %dx.types.Handle @dx\.op\.createHandle\(i32 57, i8 ([03]), i32 (\d+),", dump)}
    calls = re.findall(r"call [^\n]+ @dx\.op\.(?:sample\w*|gather\w*|textureGather\w*)\.\w+"
                       r"\(i32 \d+, %dx.types.Handle (%\w+), %dx.types.Handle (%\w+),", dump)
    if any(not handles.get(handle) for call in calls for handle in call):
        raise CookError("DXIL sampling uses a texture or sampler handle outside the reflected resource table")
    return bindings, pairs_from((handles[image], handles[sampler]) for image, sampler in calls)


def reflect_spirv(document, entry, stage):
    require_equal("SPIR-V entry", [{"name": entry, "mode": {"vertex": "vert", "fragment": "frag"}[stage]}],
                  document.get("entryPoints"))
    bindings = []
    for section, rows in document.items():
        if section in {"entryPoints", "types", "inputs", "outputs"}:
            continue
        for row in rows:
            name = row.get("name", "unnamed")
            physical = f"set {row.get('set')} binding {row.get('binding')}"
            slot = row.get("binding")
            kind = section
            layout = {}
            if section == "ubos":
                kind = "uniformBuffer"
                name = name.removeprefix("type.")
                members = document["types"][row["type"]]["members"]
                layout = {"size": row["block_size"], "members": [
                    member_field(field["name"], "float4" if field["type"] == "vec4" and "array" not in field
                                 else field["type"], field["offset"]) for field in members]}
            elif section == "separate_images" and row["type"] == "texture2D":
                kind = "sampledTexture2D"
            elif section == "separate_samplers" and row["type"] == "sampler":
                kind = "sampler"
                slot -= SAMPLER_SHIFT
            count = row.get("array", [1])
            bindings.append(binding(name, kind, slot, physical, count[0] if len(count) == 1 else count, **layout))
    return bindings


def msl_uniform_layout(msl, struct):
    declaration = re.search(rf"\bstruct {re.escape(struct)}\s*\{{([^}}]*)\}};", msl)
    if not declaration:
        raise CookError(f"MSL uniform buffer struct {struct!r} missing")
    offset, members = 0, []
    for statement in declaration[1].split(";"):
        if not statement.strip():
            continue
        field = re.fullmatch(r"\s*float4\s+(\w+)\s*", statement)
        padding = re.fullmatch(r"\s*char\s+\w+\[(\d+)\]\s*", statement)
        if field:
            offset = (offset + 15) // 16 * 16
            members.append(member_field(field[1], "float4", offset))
            offset += 16
        elif padding:
            offset += int(padding[1])
        else:
            raise CookError(f"MSL {struct}: unsupported uniform declaration {statement.strip()!r}")
    return {"members": members, "size": (offset + 15) // 16 * 16}


def reflect_msl(msl, entry, stage):
    signature = re.search(rf"(?ms)^{stage}\s+\w+\s+{re.escape(entry)}\((.*?)\)\s*\{{", msl)
    if not signature:
        raise CookError(f"MSL expected {stage} entry {entry!r} in the translated program")
    bindings = []
    for declaration, attribute in re.findall(r"([^\[\]]+)\[\[([^\[\]]+)\]\]", signature[1]):
        argument = declaration.strip().lstrip(",").strip()
        physical = re.fullmatch(r"(buffer|texture|sampler)\((\d+)\)", attribute)
        if not physical:
            if attribute not in {"stage_in", "vertex_id", "instance_id", "front_facing", "position"}:
                raise CookError(f"MSL expected a supported stage argument, observed {argument} [[{attribute}]]")
            continue
        type_name, _, name = argument.rpartition(" ")
        table, slot = physical.groups()
        kind = f"{table}/{type_name}"
        layout = {}
        uniform = re.fullmatch(r"constant\s+(\w+)\s*&", type_name)
        if table == "buffer" and uniform:
            kind = "uniformBuffer"
            layout = msl_uniform_layout(msl, uniform[1])
        elif table == "texture" and type_name in {"texture2d<float>", "texture2d<float, access::sample>"}:
            kind = "sampledTexture2D"
        elif table == "sampler" and type_name == "sampler":
            kind = "sampler"
        bindings.append(binding(name, kind, int(slot), attribute, **layout))
    calls = re.findall(r"\b(\w+)\.(?:sample|gather)\(\s*(\w+)\s*,", msl)
    return bindings, pairs_from(calls)
