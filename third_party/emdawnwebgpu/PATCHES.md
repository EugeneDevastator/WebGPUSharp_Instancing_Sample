# Vendored: emdawnwebgpu (v20261127.173033)

Source: https://github.com/google/dawn/releases/tag/v20261127.173033
Asset: `emdawnwebgpu_pkg-v20261127.173033.zip` (text-only, ~134 KB)
License: BSD-3-Clause (see `emdawnwebgpu_pkg/webgpu/src/LICENSE` and
`emdawnwebgpu_pkg/webgpu_cpp/LICENSE`).

Why vendored instead of `--use-port=emdawnwebgpu`?

- The built-in remote port requires Emscripten **4.0.10+**.
- NativeAOT-LLVM is pinned to **Emscripten 3.1.56** (LLVM 19), because newer
  Emscripten (LLVM 24) rejects the bitcode DataLayout emitted by the ILCompiler.
- The local port file works on pre-4.0.7 Emscripten with an extra
  `--closure-args=--externs=...` flag (see the project file).

## Local patch

`emdawnwebgpu_pkg/webgpu/src/library_webgpu.js`:

```diff
-    errorCallback__deps: ['$stackSave', '$stackRestore', '$stringToUTF8OnStack'],
+    errorCallback__deps: ['$stringToUTF8OnStack'],
```

Emscripten 3.1.56 has `stackSave`/`stackRestore` as runtime elements and
asserts (`runtimeElements contains library symbol: $stackSave`) if they are
also declared as `$`-prefixed library dependencies. The other call sites in the
file rely on the runtime-element inclusion and need no change.
