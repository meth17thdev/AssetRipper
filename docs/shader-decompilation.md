# Shader decompilation

AssetRipper's upstream free build can only write a dummy ShaderLab file for a
compiled shader. This fork restores the removed shader module and wires in
[ShaderRipper](https://github.com/StArraySharp/ShaderRipper), which translates
the compiled programs back into HLSL inside a ShaderLab wrapper.

## Pipeline

```
IShader (Unity serialized asset)
   -> ShaderModelBridge          read platforms, blob slots, properties,
                                 keywords, sub-shaders, passes and render state
   -> ShaderRipper.ShaderDecompiler.Translate
                                 DXBC -> HLSL, GLSL -> HLSL, rebuild the
                                 Properties block and pass state
   -> ShaderRipExporter          write <name>.shader
   -> ShaderDisassemblyExporter  fallback: GLSL/asm disassembly when the
                                 translator declines the shader
```

`ShaderExportMode.Decompile` is the default. `Dummy` and `Yaml` remain in the
`Shader Export Mode` dropdown. Shaders that already carry readable source text
are still handled by `SimpleShaderExporter`, which runs first.

## Supported payloads

- DXBC (Direct3D 9/11) - translated to HLSL.
- GLSL (GLES, GLES3, GL Core) - translated to HLSL.
- Vulkan/SPIR-V and Metal payloads are passed through; if no DXBC or GLSL
  program is present the shader falls back to the disassembly exporter.
- Compute shaders are handled by the same translator.

## Quality

ShaderRipper's own verification on a shipping build: 425 shaders, 3,263
programs, 3,195 DXBC programs, all 3,195 semantically equivalent after
recompilation; 60/60 variants of its stress shader recompile with
`d3dcompiler_47` at `ps_5_0`. The generated ShaderLab is still best effort:
complex platform-specific paths and shaders whose reflection was stripped may
need manual fixes.

## Licensing

ShaderRipper is Apache-2.0 with a GPL-3.0 linking exception, so it links into
this GPL-3.0 project. The full texts are in `Source/ShaderRipper/`; notices are
in `Source/Licenses/ShaderRipper.md` and `Source/Licenses/DXDecompiler.md`.
The bundled native DXBC/DXIL helpers add about 30 MB to the published builds.
