# Offline shaders for SDL 3.4.20

E2-01 requests DXIL on Direct3D 12 and reported MSL and MetalLib support on Metal. The Apple M3 Metal device and swapchain were verified locally. Windows device and swapchain verification remains pending. E2-03 produces a DXIL set for `win-x64` and an MSL set for `osx-arm64`. The cook host and output target are independent. [E2 handoff](STATUS.md)

## Toolchain and profiles

SDL_shadercross can compile HLSL offline and translate SPIR-V with SPIRV-Cross. Its SDL shader metadata covers resource counts. Alpine uses DXC and SPIRV-Cross directly so the cook can inspect DXIL registers, SPIR-V uniform member offsets, and the Metal argument table and sampler pairs. Neither compiler is a project or runtime dependency. [SDL_shadercross and its zlib license](https://github.com/libsdl-org/SDL_shadercross)

| Tool | Pin and provenance | License |
|---|---|---|
| DXC and DXIL validator | DXC `v1.9.2602`, revision `21d28f72`. Windows x64 uses Microsoft's release. The macOS arm64 host uses the MethanePowered build at `31d48398e0e76c0f18cdcedfe2d5c850d0e08419`. Its compiler reports `1.9(5184-21d28f72)(1.9.0.5184)`. Archive URLs and SHA-256 digests are in the lock. | [University of Illinois/NCSA with bundled notices](https://github.com/microsoft/DirectXShaderCompiler/blob/v1.9.2602/LICENSE.TXT) |
| SPIRV-Cross | Khronos tag `vulkan-sdk-1.4.350.0`, commit `1a6169566c73d3da552748fc372fe2bbb856e46e`, built from source. Used for the MSL target. | [Apache-2.0](https://github.com/KhronosGroup/SPIRV-Cross/blob/1a6169566c73d3da552748fc372fe2bbb856e46e/LICENSE) |

[Toolchain lock](../../tools/Alpine.ShaderCook/toolchain.lock.json) · [Microsoft DXC release](https://github.com/microsoft/DirectXShaderCompiler/releases/tag/v1.9.2602) · [macOS build provenance](https://github.com/MethanePowered/DirectXShaderCompilerBinary/commit/31d48398e0e76c0f18cdcedfe2d5c850d0e08419)

DXC compiles HLSL 2021 using `vs_6_0` or `ps_6_0`, `-O3` and `-WX`. For Metal it emits SPIR-V for Vulkan 1.1 with DX uniform layout. The cook shifts sampler bindings by 64 to keep descriptor numbers distinct from texture bindings in each resource set. SPIRV-Cross emits MSL 2.1 using discrete arguments. The cooker compares DXC's SPIR-V resource reflection to the expected HLSL slots after accounting for the shift, then checks the binding indices and resource types of the emitted MSL entry, shader use of the sampler arguments, and the MSL struct layout. For DXIL, `dxc -dumpbin` inspects the actual binary, including the resource table, constant-buffer definitions and sampling instructions. The small reflection profile currently accepts read-only `Texture2D<float4>`, ordinary `SamplerState` and constant buffers made of `float4` members. Other resource types and resource arrays fail the cook. [Pinned SDL GPU header](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/include/SDL3/SDL_gpu.h) · [SDL binding rules](https://wiki.libsdl.org/SDL3/SDL_CreateGPUShader)

## Stage layout

The expected resource layout lives separately in [shaders/layout.json](../../shaders/layout.json). Each slot sequence begins at zero. SDL counts a texture and its paired sampler as one `num_samplers` binding. The same stage's DXIL texture and sampler register indices must match. Metal keeps texture, sampler and buffer indices in separate argument tables. SDL reserves Metal vertex buffer indices starting at 14 and uses `[[stage_in]]` when the shader reads a vertex stream. This triangle uses `SV_VertexID` and needs zero vertex streams. [SDL shader creation contract](https://wiki.libsdl.org/SDL3/SDL_CreateGPUShader)

| Stage | Expected resources | DXIL | MSL |
|---|---|---|---|
| `TriangleVS` · vertex | Zero resources. Outputs position and `TEXCOORD0` color. | Vertex resource registers are `t/s` in `space0` and `b` in `space1`. All are empty. | `[[vertex_id]]`, no resource arguments. |
| `TrianglePS` · fragment | One read-only uniform buffer at slot 0. Outputs linear RGBA to `SV_Target0`. | `TriangleColor` at `b0, space3` | `TriangleColor` at `[[buffer(0)]]` |
| `SampleProbePS` · fragment fixture | Two read-only textures with paired samplers for slots 0 and 1. Reads UV from `TEXCOORD0`. | `FirstImage` / `FirstSampler` at `t0` / `s0`, `SecondImage` / `SecondSampler` at `t1` / `s1`, all in `space2` | `[[texture(0)]]` / `[[sampler(0)]]` and `[[texture(1)]]` / `[[sampler(1)]]` |

Push `TriangleColor` as 32 bytes to fragment slot 0. Write eight little-endian `float32` values in member order. The shader multiplies interpolated RGB by `Tint.rgb`, adds `Bias.rgb` and uses `Tint.a + Bias.a` for alpha. Draw three vertices starting at vertex 0. This source supplies three clip-space positions at Z = 0 and red, green and blue vertex colors. The intended uniform values for the independent E2-04 readback are below.

| Member | Byte offset | Byte size | RGBA in component order |
|---|---:|---:|---|
| `Tint` | 0 | 16 | `0.75`, `0.5`, `0.25`, `0.875` |
| `Bias` | 16 | 16 | `0.0625`, `0.125`, `0.1875`, `0.0` |

## Install and cook

Run from the Git root with Python 3.11 or newer. Keep downloaded tool files below ignored `artifacts/`. Set up the compilers once with network access. The cooker itself runs offline. On macOS arm64, use a CMake installation and the Xcode C++ compiler. E2-03 used CMake 4.3.2 and Apple Clang 21.0.0.

```sh
shader_tools=artifacts/e2-03/toolchain
mkdir -p "$shader_tools"
curl -fL https://raw.githubusercontent.com/MethanePowered/DirectXShaderCompilerBinary/31d48398e0e76c0f18cdcedfe2d5c850d0e08419/binaries/MacOS.zip -o "$shader_tools/dxc-macos.zip"
printf '%s  %s\n' 8f07135f0858cd7c5b2e346ee64b6e7a72128fbf38b06685ec9ac1b465d24399 "$shader_tools/dxc-macos.zip" | shasum -a 256 -c - && unzip -oq "$shader_tools/dxc-macos.zip" -d "$shader_tools/dxc-macos"
git clone --depth 1 --branch vulkan-sdk-1.4.350.0 https://github.com/KhronosGroup/SPIRV-Cross.git "$shader_tools/SPIRV-Cross"
test "$(git -C "$shader_tools/SPIRV-Cross" rev-parse HEAD)" = 1a6169566c73d3da552748fc372fe2bbb856e46e && cmake -S "$shader_tools/SPIRV-Cross" -B "$shader_tools/spirv-cross-build" -DCMAKE_BUILD_TYPE=Release -DSPIRV_CROSS_ENABLE_TESTS=OFF
cmake --build "$shader_tools/spirv-cross-build" --config Release --target spirv-cross --parallel 8
dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
"$dxc" --version
"$spirv_cross" --revision
python3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc "$dxc"
python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
```

On Windows x64, use the official compiler and keep its DLLs alongside `dxc.exe`. These commands build and verify the DXIL set. Use the macOS recipe for MSL, or build the same pinned SPIRV-Cross tag with CMake and a Windows C++ toolchain and pass its executable via `--spirv-cross` when cross-cooking.

```powershell
$shaderTools = 'artifacts/e2-03/toolchain'
New-Item -ItemType Directory -Force $shaderTools | Out-Null
$archive = Join-Path $shaderTools 'dxc-windows.zip'
curl.exe -fL https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.9.2602/dxc_2026_02_20.zip -o $archive
if ($LASTEXITCODE -ne 0) { throw 'DXC download failed' }
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ne 'a1e89031421cf3c1fca6627766ab3020ca4f962ac7e2caa7fab2b33a8436151e') { throw 'DXC archive hash mismatch' }
Expand-Archive $archive (Join-Path $shaderTools 'dxc-windows') -Force
$dxc = Join-Path $shaderTools 'dxc-windows/bin/x64/dxc.exe'
& $dxc --version
py -3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc $dxc
py -3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc $dxc
```

## Output and verification

A consumer reads `artifacts/shaders/<target>/current.json` once, validates the target, schema and key, and opens the referenced `sets/<key>/manifest.json`. Shader artifact paths are relative to that manifest. Verify the SHA-256 and length before use. Each stage includes the exact entry name, format-specific binding locations, sampler pairs, uniform layout and the SDL resource counts. `sample-probe.frag` exercises reflection and is separate from the triangle pipeline.

The manifest key covers normalized source and include bytes, their paths and dependency edges, declared layout, target, toolchain versions and options, and cooker code. The cooker stages a snapshot in ignored storage, checks compiler-reported dependencies against that snapshot and rechecks the input revision before publication. It installs an immutable complete set and atomically replaces the small `current.json` pointer. Failed builds leave the old pointer and payload intact. Run `verify.py` to compare canonical JSON, normalized MSL and raw DXIL across two fresh output directories for a target. The verification command also changes an include, checks key changes and reuse, and tests invalid HLSL, an altered slot, an incorrect uniform offset, wrong sampler pairs, missing and extra resources, and a missing tool. It retains diagnostics in `artifacts/e2-03/verification/`.

## Native Metal library step

The published Metal artifact is MSL source for SDL's MSL shader path. E2-04 must verify native SDL shader creation, pipeline creation and fenced readback on Metal and Direct3D 12. If using a Metal library later, compile MSL with the Xcode Metal Toolchain in separate staging and record the Xcode version, SDK, target and library hash. Run these commands from a staging directory with `triangle.frag.msl` and a working `xcrun metal`.

```sh
xcrun -sdk macosx metal -std=metal2.1 -x metal -c triangle.frag.msl -o triangle.frag.air
xcrun -sdk macosx metallib triangle.frag.air -o triangle.frag.metallib
```

The Xcode 27.3 installation used for E2-03 reported that the optional Metal Toolchain component was missing. The component is required for those two commands. [Apple Metal library procedure](https://developer.apple.com/documentation/metal/building-a-shader-library-by-precompiling-source-files)
