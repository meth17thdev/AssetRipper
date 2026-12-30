# ShaderRipper

Copyright 2026 StArray

ShaderRipper is licensed under the Apache License, Version 2.0, with a
GPL-3.0 linking exception. The full texts travel with the source in
`Source/ShaderRipper/LICENSE` and `Source/ShaderRipper/LICENSE-EXCEPTION`.

The exception permits linking ShaderRipper with GPL-3.0 works and distributing
the combined work under GPL-3.0, which is how this repository uses it.

ShaderRipper translates Unity's compiled shader programs back into ShaderLab,
HLSL and GLSL. Its native helpers are redistributed unchanged:

- `D3Dcompiler_47.dll` - Microsoft DirectX / Windows SDK terms
- `dxcompiler.dll`, `libdxcompiler.so`, `dxil.dll`, `libdxil.so` -
  DirectXShaderCompiler, Apache-2.0 with LLVM exception

Managed dependencies keep their own licenses: Antlr4.Runtime.Standard
(BSD-3-Clause), K4os.Compression.LZ4 (MIT), LZMA-SDK (public domain),
AssetRipper.Tpk and AssetRipper.IO.Endian (GPL-3.0).
