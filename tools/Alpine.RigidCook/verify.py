"""Display-free acceptance for the original chair and the public cook transaction."""
import errno
import hashlib
import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch
import zipfile
import zlib

import cook

FIXTURE = cook.ROOT / "content" / "fixtures" / "chair"
ASSET = "461daa4a-9c38-4490-90a0-169a5e282520"
PAD = "cccc9222-474f-4efb-8491-ddc40c907f68"
FRAME = "56dc7640-ec97-48ba-b9b2-7cb52d4748d2"
GRIP = "42631588-60d4-462f-8db0-5d292633430a"


def read_bundle(path):
    with zipfile.ZipFile(path) as bundle:
        return {key: bundle.read(key) for key in bundle.namelist()}


def edit_glb(source, change):
    size, = struct.unpack_from("<I", source, 12)
    doc = json.loads(source[20:20 + size])
    binary = bytearray(source[28 + size:])
    change(doc, binary)
    desc = json.dumps(doc, separators=(",", ":")).encode()
    desc += b" " * (-len(desc) % 4)
    header = struct.pack("<4sIII4s", b"glTF", 2, 28 + len(desc) + len(binary), len(desc), b"JSON")
    return header + desc + struct.pack("<I4s", len(binary), b"BIN\0") + binary


class CookTests(unittest.TestCase):
    def setUp(self):
        cache_root = cook.ROOT / "artifacts" / "e2-08"
        cache_root.mkdir(parents=True, exist_ok=True)
        temp = tempfile.TemporaryDirectory(dir=cache_root)
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name)
        self.folder = self.temp / "Siège des Alpes"
        self.folder.mkdir()
        self.side = self.folder / "chair.asset.json"
        self.glb = self.folder / "chair.glb"
        shutil.copyfile(FIXTURE / self.side.name, self.side)
        shutil.copyfile(FIXTURE / self.glb.name, self.glb)
        self.source = self.glb.read_bytes()
        self.cache = self.temp / "Dépôt A"
        self.bundle = self.cache / (ASSET + ".rigid")

    def publish(self):
        return cook.cook(self.side, self.cache)

    def test_clean_cooks_and_source_recipe(self):
        regenerated = self.temp / "regenerated.glb"
        subprocess.run([sys.executable, FIXTURE / "generate.py", "--out", regenerated], check=True)
        self.assertEqual(self.source, regenerated.read_bytes())
        self.publish()
        second = cook.cook(FIXTURE / self.side.name, self.temp / "B")
        self.assertEqual(read_bundle(self.bundle), read_bundle(second["output"]))
        self.assertEqual(self.bundle.read_bytes(), Path(second["output"]).read_bytes())

    def test_cpu_load(self):
        self.publish()
        members = read_bundle(self.bundle)
        manifest = json.loads(members.pop("manifest.json"))
        self.assertEqual((1, ASSET, []), (manifest["schema"], manifest["assetId"], manifest["skippedOptionalExtensions"]))
        self.assertEqual(hashlib.sha256(self.source).hexdigest(), manifest["sourceSha256"])
        self.assertEqual(manifest["files"], {k: {"bytes": len(v), "sha256": hashlib.sha256(v).hexdigest()}
                                            for k, v in members.items()})
        scene = json.loads(members["scene.json"])
        self.assertEqual(scene["schema"], 1)
        mesh = scene["mesh"]
        vertices = list(struct.iter_unpack("<12f", members[mesh["vertices"]]))
        indices = [i for i, in struct.iter_unpack("<H", members[mesh["indices"]])]
        self.assertEqual((120, 180), (len(vertices), len(indices)))
        self.assertEqual([(0, 72, 0, 48, PAD), (72, 108, 48, 72, FRAME)],
                         [(s["firstIndex"], s["indexCount"], s["firstVertex"], s["vertexCount"], s["slotId"])
                          for s in mesh["submeshes"]])
        self.assertEqual(set(indices[:72]), set(range(48)))
        self.assertEqual(set(indices[72:]), set(range(48, 120)))
        # Every authored triangle has outward winding relative to its stored normal.
        for i in range(0, len(indices), 3):
            a, b, c = [vertices[j] for j in indices[i:i+3]]
            ab = [b[k]-a[k] for k in range(3)]
            ac = [c[k]-a[k] for k in range(3)]
            cross = [ab[(k+1)%3]*ac[(k+2)%3] - ab[(k+2)%3]*ac[(k+1)%3] for k in range(3)]
            self.assertGreater(sum(x*y for x, y in zip(cross, a[3:6])), 0)
        # Top left of the back cushion's forward (-Z) face. Normal, tangent W and UV are independent witnesses.
        self.assertEqual(vertices[44], (.75, .75, .25, 0, 0, -1, -1, 0, 0, -1, 0, 0))
        nodes = scene["nodes"]
        self.assertEqual([n["parent"] for n in nodes], [None, 0, 1])
        self.assertEqual(nodes[1]["mesh"], 0)
        self.assertEqual(nodes[1]["world"][12:15], [-.25, .375, .125])
        expected_bounds = [[-1, .375, -.375], [.5, 2.25, .5]]
        self.assertEqual(mesh["worldBounds"], expected_bounds)
        observed = [[op(v[k] + nodes[1]["world"][12+k] for v in vertices) for k in range(3)] for op in (min, max)]
        self.assertEqual(observed, expected_bounds)
        self.assertEqual((nodes[2]["name"], nodes[2]["socketId"]), ("Grip", GRIP))
        self.assertEqual(nodes[2]["world"], [1,0,0,0, 0,0,-1,0, 0,1,0,0, -.375,2.25,.4375,1])
        pad, frame = scene["materials"]
        self.assertEqual((pad["slotId"], frame["slotId"]), (PAD, FRAME))
        self.assertEqual((pad["metallicFactor"], pad["roughnessFactor"]), (0, .875))
        self.assertEqual((frame["baseColorFactor"], frame["metallicFactor"]), ([.375, .4375, .5, 1], .75))
        base = pad["maps"]["baseColorTexture"]
        self.assertEqual((base["encoding"], base["sampler"]), ("sRGB", "nearest/clamp"))
        image = scene["images"][base["image"]]
        self.assertEqual((image["width"], image["height"]), (8, 8))
        chart = members[image["payload"]]
        self.assertEqual([tuple(chart[i:i+4]) for i in (0, 28, 224, 252)],
                         [(224,86,45,255), (34,144,151,255), (49,62,119,255), (239,191,81,255)])
        normal = frame["maps"]["normalTexture"]
        self.assertEqual(normal["encoding"], "linear")
        self.assertEqual(members[scene["images"][normal["image"]]["payload"]], bytes((128,128,255,255)))

    def test_optional_extension_and_stable_ids(self):
        self.publish()
        before = read_bundle(self.bundle)
        def optional(doc, _):
            doc["extensionsUsed"] = ["VENDOR_example"]
            doc["nodes"][0]["extensions"] = {"VENDOR_example": {}}
            doc["materials"][0]["pbrMetallicRoughness"]["roughnessFactor"] = .5
        self.glb.write_bytes(edit_glb(self.source, optional))
        result = self.publish()
        after = read_bundle(self.bundle)
        self.assertEqual(result["skippedOptionalExtensions"], ["VENDOR_example"])
        self.assertNotEqual(json.loads(before["manifest.json"])["sourceSha256"], result["sourceSha256"])
        self.assertEqual(json.loads(after["manifest.json"])["skippedOptionalExtensions"], ["VENDOR_example"])
        self.assertEqual({k for k in before if before[k] != after[k]}, {"manifest.json", "scene.json"})
        self.assertEqual(json.loads(after["scene.json"])["materials"][0]["slotId"], PAD)

    def test_rotated_scaled_parent_and_material_maps(self):
        def change(doc, _):
            half = 2 ** -.5
            doc["nodes"][0].update(rotation=[0, half, 0, half], scale=[2, 1, -1])
            doc["samplers"][0] = dict(magFilter=9729, minFilter=9729)
            mat = doc["materials"][0]
            mat["pbrMetallicRoughness"]["metallicRoughnessTexture"] = dict(index=1)
            mat.update(alphaMode="MASK", alphaCutoff=.25, doubleSided=True, emissiveTexture=dict(index=0),
                       occlusionTexture=dict(index=1, strength=.375), emissiveFactor=[.5, 0, 0])
        self.glb.write_bytes(edit_glb(self.source, change))
        self.publish()
        scene = json.loads(read_bundle(self.bundle)["scene.json"])
        for value, expected in zip(scene["nodes"][2]["world"][12:15], [-.4375, 2.25, .75]):
            self.assertAlmostEqual(value, expected)
        mat = scene["materials"][0]
        self.assertEqual((mat["alphaMode"], mat["alphaCutoff"], mat["doubleSided"]), ("MASK", .25, True))
        self.assertEqual(mat["maps"]["occlusionTexture"]["strength"], .375)
        self.assertEqual(mat["maps"]["metallicRoughnessTexture"]["encoding"], "linear")
        self.assertEqual(mat["maps"]["emissiveTexture"]["encoding"], "sRGB")
        self.assertEqual(mat["maps"]["emissiveTexture"]["sampler"], "linear/repeat")

    def test_invalid_inputs_preserve_revision(self):
        self.publish()
        original = self.bundle.read_bytes()

        def deep(doc, _):
            for i in range(18):
                doc["nodes"][-1]["children"] = [len(doc["nodes"])]
                doc["nodes"].append(dict(name=f"Level{i}"))

        def giant_png(doc, binary):
            start = doc["bufferViews"][doc["images"][0]["bufferView"]]["byteOffset"]
            struct.pack_into(">I", binary, start + 16, 0xffffffff)
            struct.pack_into(">I", binary, start + 29, zlib.crc32(binary[start+12:start+29]))

        def mismatched_png(doc, binary):
            # A smaller, CRC-correct header must bound inflation of the original stream.
            start = doc["bufferViews"][doc["images"][0]["bufferView"]]["byteOffset"]
            struct.pack_into(">I", binary, start + 16, 1)
            struct.pack_into(">I", binary, start + 29, zlib.crc32(binary[start+12:start+29]))

        def wrong_index(doc, binary):
            start = doc["bufferViews"][1]["byteOffset"]
            struct.pack_into("<H", binary, start + 2, 48)

        cases = [
            ("GLB.header", self.source[:-1]),
            ("input exceeds file limit", bytes(cook.SOURCE_LIMIT + 1)),
            ("extensionsRequired", lambda d,b: d.update(extensionsRequired=["VENDOR_required"])),
            ("buffers[0].uri", lambda d,b: d["buffers"][0].update(uri="outside.bin")),
            ("images[0].uri", lambda d,b: d["images"][0].update(uri="outside.png")),
            ("glTF.skins", lambda d,b: d.update(skins=[{}])),
            ("glTF.animations", lambda d,b: d.update(animations=[{}])),
            ("primitives[0].mode", lambda d,b: d["meshes"][0]["primitives"][0].update(mode=1)),
            ("bufferViews[0].byteLength", lambda d,b: d["bufferViews"][0].update(byteLength=2**60)),
            ("bufferViews[0].byteStride", lambda d,b: d["bufferViews"][0].update(byteStride=7)),
            ("accessors[0].byteOffset", lambda d,b: d["accessors"][0].update(byteOffset=3)),
            ("accessors[4].count", lambda d,b: d["accessors"][4].update(count=32000)),
            ("accessors[0].count", lambda d,b: d["accessors"][0].update(count=8193)),
            ("primitives[0].indices[0]", wrong_index),
            ("nonfinite POSITION", lambda d,b: struct.pack_into("<f", b, 0, float("nan"))),
            ("materials[0].alphaMode", lambda d,b: d["materials"][0].update(alphaMode="BLEND")),
            ("baseColorTexture.texCoord", lambda d,b: d["materials"][0]["pbrMetallicRoughness"]["baseColorTexture"].update(texCoord=1)),
            ("nodes[2].children[0]", lambda d,b: d["nodes"][2].update(children=[0])),
            ("nodes[1].children[0]", lambda d,b: d["nodes"][1].update(children=[999])),
            ("nodes[1].translation", lambda d,b: d["nodes"][1].update(translation=[1e100,0,0])),
            ("sidecar.sockets", lambda d,b: d["nodes"][2].update(name="Renamed")),
            ("depth above 16", deep),
            ("images[0]", giant_png),
            ("incorrect inflated length", mismatched_png),
            ("nodes[2].name", lambda d,b: d["nodes"][2].update(name="bODY")),
        ]
        for message, change in cases:
            with self.subTest(field=message):
                self.glb.write_bytes(change if isinstance(change, bytes) else edit_glb(self.source, change))
                with self.assertRaises(ValueError) as failure:
                    self.publish()
                self.assertIn(message, str(failure.exception))
                self.assertEqual(self.bundle.read_bytes(), original)
                self.assertFalse(list(self.cache.glob(".stage-*")))

    def test_publication_failure_and_timeout(self):
        self.publish()
        original = self.bundle.read_bytes()
        self.glb.write_bytes(edit_glb(self.source, lambda d,b: d["nodes"][0].update(translation=[1, 2, 3])))
        with patch.object(cook.os, "replace", side_effect=OSError(errno.ENOSPC, "disk full")):
            with self.assertRaises(OSError):
                self.publish()
        self.assertEqual(self.bundle.read_bytes(), original)
        with patch.object(cook, "WORKER_SECONDS", .001):
            with self.assertRaises(subprocess.TimeoutExpired):
                self.publish()
        self.assertEqual(self.bundle.read_bytes(), original)
        self.assertFalse(list(self.cache.glob(".stage-*")))
        self.publish()
        self.assertNotEqual(self.bundle.read_bytes(), original)


if __name__ == "__main__":
    unittest.main(verbosity=2)
