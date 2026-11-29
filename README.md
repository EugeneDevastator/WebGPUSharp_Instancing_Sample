# WGPSharp — WebGPUSharp instancing demo (C# / NativeAOT / Android / Web)

A C# port of [`wgpudemo.py`](wgpudemo.py): up to **200,000** alpha-blended
quads, simulated on the CPU and drawn in a **single instanced draw call** with
[WebGPUSharp](https://github.com/EmilSV/WebGPUSharp) (native [Dawn](https://dawn.googlesource.com/dawn)).

Runs on **Windows / Linux / macOS** (SDL3 window, NativeAOT), **Android**
(`SurfaceView` → `ANativeWindow` → WebGPU, packaged as an APK), and in the
**browser** (NativeAOT-LLVM → WASM + WebGPU, served over HTTP).

![screenshot](docs/screenshot.png)

```
Desktop:  A = +1000 quads   D = -1000 quads   ESC = quit
Android:  on-screen +1000 / -1000 buttons
Web:      click the canvas, then A / D / ESC
```

FPS, quad count and the controls are rendered **in the window** with a small
bitmap-font overlay (no ImGui/texture dependencies), not in the title bar.

## Versions

| Component | Version | Why |
| --- | --- | --- |
| .NET | **10.0 (LTS)** | WebGPUSharp 0.5.8 targets `net10.0`. .NET 11 is newer but a brand-new STS release. |
| WebGPUSharp | **0.5.8** (latest) | Bundles Dawn for win/linux/osx on x64 + arm64. |
| SDL3-CS | **2026.1002.1** (latest) | Bundles SDL3 for win/linux/osx on x64 + arm64. |
| Olve.WebGPU.Native | **0.2.2** | Android-only Dawn build (`libwebgpu_dawn.so`, Dawn v20261113); see the Android notes below. |
| SDL2-CS | **1.0.82** | Browser window/canvas layer (SDL2 Emscripten port). |
| NativeAOT-LLVM | **10.0.0-rc.1.26357.1** | Experimental .NET WASM compiler from the `dotnet-experimental` feed (pinned). |
| Emscripten | **3.1.56** | The LLVM 19 toolchain NativeAOT-LLVM is pinned to. |
| emdawnwebgpu | **v20261127** (vendored) | Dawn's browser WebGPU port, in `third_party/emdawnwebgpu`. |

## Layout

```
src/
  InstancedQuads.Core/      shared, platform-independent code
    QuadScene.cs            upload + render pass + present orchestration
    QuadRenderer.cs         200k-quad storage buffer, instanced pipeline, alpha blending
    QuadSimulation.cs       CPU physics (identical to the Python demo)
    TextOverlay.cs          in-window FPS/help text (instanced 8x8 bitmap font)
    Font8x8.cs              public-domain 8x8 ASCII font
    Shaders/                quads.wgsl, text.wgsl (embedded resources)

  InstancedQuads/           desktop app (Windows / Linux / macOS)
    Program.cs              SDL3 window, event loop, A/D/ESC, resize
    GpuApp.cs               WebGPU instance/adapter/device/surface + QuadScene
    SurfaceFactory.cs       Win32, Metal, Wayland, X11 surfaces

  InstancedQuads.Android/   Android app
    MainActivity.cs         SurfaceView + +1000/-1000 buttons
    QuadSurfaceView.cs      render thread, surface lifecycle, frame pacing
    AndroidSurfaceFactory.cs ANativeWindow → WGPU Android surface
    GpuBootstrapper.cs      resolves libwebgpu_dawn.so for WebGPUSharp

  InstancedQuads.Web/       browser app (NativeAOT-LLVM)
    Program.cs              SDL2 canvas + async WebGPU setup + Emscripten main loop
    EmscriptenInterop.cs    emscripten_set_main_loop bridge
    shell.html              page template with #canvas

tools/WasmHost/             dependency-free static server (HTTP, wasm MIME)
third_party/emdawnwebgpu/   vendored Dawn WebGPU Emscripten port

.github/workflows/ci.yml
```

## Requirements

- .NET **10 SDK**
- Desktop: a GPU backend supported by Dawn (D3D12 / Metal / Vulkan + X11 or Wayland)
- Android: `dotnet workload install android`, Android SDK 36, JDK 17+; device on
  Android 8.0 (API 26) or newer with Vulkan
- Web: `dotnet workload install wasm-tools` + Emscripten SDK **3.1.56**;
  a WebGPU-capable browser (Chrome/Edge recommended)

Dawn and SDL3 native libraries come from NuGet, so no manual native setup is
needed.

## Desktop: run

```bash
dotnet run --project src/InstancedQuads
```

## Desktop: publish a NativeAOT binary

`PublishAot` is enabled, so publishing with a RID produces a self-contained
native executable (no .NET runtime required):

```bash
dotnet publish src/InstancedQuads -c Release -r win-x64
```

Verified on Windows x64: **1.7 MB** `InstancedQuads.exe` + `SDL3.dll` +
`webgpu_dawn.dll`.

| OS | x64 | arm64 |
| --- | --- | --- |
| Windows | `win-x64` | `win-arm64` |
| Linux | `linux-x64` | `linux-arm64` |
| macOS | `osx-x64` | `osx-arm64` |

## Android: build an APK

```bash
dotnet workload install android          # once

dotnet publish src/InstancedQuads.Android \
  -c Release -f net10.0-android36.0 -r android-arm64
```

Output: `dev.webgpusharp.instancedquads-Signed.apk` (debug-key signed, directly
installable; ≈ 7 MB for arm64). Supported ABIs:

| Device | RID |
| --- | --- |
| Phones / tablets / most devices | `android-arm64` (arm64-v8a) |
| x86_64 emulator | `android-x64` (x86_64) |

Install with `adb install -r dev.webgpusharp.instancedquads-Signed.apk`, or copy
the APK to the device and open it.

### Android implementation notes

- `MainActivity` hosts a `SurfaceView`. `SurfaceCreated` converts the Android
  `Surface` to an `ANativeWindow*` (`ANativeWindow_fromSurface`) and hands it to
  `SurfaceSourceAndroidNativeWindow`.
- Rendering runs on a dedicated thread; surface loss/recreation reconfigures
  Dawn and releases the native window before Android destroys it.
- The shared `QuadScene` is identical to desktop — same WGSL, same instancing,
  same CPU simulation.
- The Android `Release` build AOT-compiles the managed assemblies
  (`libaot-*.dll.so` in the APK).
- **Native Dawn caveat:** WebGPUSharp 0.5.8 does not ship Android binaries.
  The APK uses `Olve.WebGPU.Native`'s Android Dawn build. It is API-compatible
  for the feature set used here (A/B-tested by swapping the same Dawn build
  into the Windows app), but it is not the exact Dawn revision bundled with
  WebGPUSharp. This APK was verified to compile, sign, and contain the expected
  native/AOT payload; it was not run on a physical device in this environment.

## Web (WASM): build and run

WebGPU in the browser requires a real HTTP origin — `file://` will not work
(browsers enforce the `application/wasm` MIME type, and WebGPU is only exposed
to HTTP(S) origins). The repo includes a tiny static server for this.

### Prerequisites

```bash
dotnet workload install wasm-tools

git clone https://github.com/emscripten-core/emsdk.git ~/emsdk
cd ~/emsdk
./emsdk install 3.1.56
./emsdk activate 3.1.56
```

> Emscripten must be **3.1.56**. NativeAOT-LLVM emits LLVM 19 bitcode, which
> crashes in the LLVM 24 toolchain of newer Emscripten releases.

### Build

```bash
source ~/emsdk/emsdk_env.sh        # Windows: emsdk_env.bat

dotnet publish src/InstancedQuads.Web \
  -c Release -r browser-wasm -o artifacts/browser-wasm
```

Output: `index.html`, `InstancedQuads.js`, `InstancedQuads.wasm`.

### Run

```bash
dotnet run --project tools/WasmHost -- artifacts/browser-wasm 8080 --open
# http://localhost:8080/
```

`WasmHost` is a dependency-free `TcpListener` server bound to localhost. It
serves `index.html` and sends `Content-Type: application/wasm` for the module.
Any other static server works too, as long as `.wasm` is served correctly.

### Notes

- SDL2's Emscripten port provides the canvas; the vendored emdawnwebgpu port
  provides Dawn's browser WebGPU implementation (`third_party/emdawnwebgpu`,
  text-only ≈ 134 KB).
- Setup is async (`RequestAdapterAsync`, `CreateRenderPipelineAsync`) because
  WebAssembly cannot block; the frame callback runs on `emscripten_set_main_loop`.
- `Surface.Present()` is skipped in the browser; the canvas presents at the end
  of the JS task.
- Click the canvas first so it receives keyboard events.
- `?fps=N` forces a timer-driven main loop (default is `requestAnimationFrame`),
  which is handy when a tab is occluded/throttled. The page also exposes
  `globalThis.__wgpsharp = { fps, quads }` for debugging and automation.
- The vendored port has one compatibility patch for Emscripten 3.1.56; see
  [`third_party/emdawnwebgpu/PATCHES.md`](third_party/emdawnwebgpu/PATCHES.md).
- The release's `InstancedQuads-web.zip` is exactly this publish output.

## GitHub Actions

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) has five jobs:

1. **build** — restores and builds the desktop solution on `ubuntu-latest`,
   `windows-latest` and `macos-latest`.
2. **aot** — publishes a NativeAOT binary for all six desktop RIDs on
   matching-architecture runners, verifies the Dawn/SDL natives are present,
   and uploads each as an artifact.
3. **android** — installs the Android workload and publishes APKs for
   `android-arm64` and `android-x64`. Each APK is checked for the Dawn Android
   `.so`, the AOT-compiled app assemblies, and a valid signature, then uploaded.
4. **wasm** — installs the wasm workload + Emscripten 3.1.56 and publishes the
   NativeAOT-LLVM browser build.
5. **release** — runs after all of the above succeed on a push to `main` (or a
   manual `workflow_dispatch`) and republishes everything into a single,
   overwritable [`latest` release](../../releases/tag/latest):

   | Asset | Contents |
   | --- | --- |
   | `InstancedQuads-win-x64.zip` / `-win-arm64.zip` | NativeAOT exe + SDL3 + Dawn |
   | `InstancedQuads-linux-x64.zip` / `-linux-arm64.zip` | NativeAOT binary + SDL3 + Dawn |
   | `InstancedQuads-osx-x64.zip` / `-osx-arm64.zip` | NativeAOT binary + SDL3 + Dawn |
   | `InstancedQuads-android-arm64.apk` / `-android-x64.apk` | installable APK |
   | `InstancedQuads-web.zip` | WASM site (serve over HTTP) |
   | `SHA256SUMS.txt` | checksums |

   The `latest` release and its tag are deleted and recreated on every run, so
   the release URL stays stable and always points at the newest successful
   build. `concurrency: release-latest` keeps two runs from racing. PDBs are
   stripped from the desktop zips.

## Platform notes

- **Windows** — surface from `SDL_PROP_WINDOW_WIN32_HWND_POINTER`.
- **macOS** — `SDL_Metal_CreateView` → `SDL_Metal_GetLayer` → `CAMetalLayer`;
  the window is created with `SDL_WINDOW_METAL`.
- **Linux** — Wayland (`wl_display` / `wl_surface`) preferred, X11 fallback.
- **Android** — `ANativeWindow` from the `SurfaceView`, Vulkan via Dawn.
- Resizing reconfigures the swapchain; WebGPU error/device-lost callbacks log
  to stderr (desktop) or logcat (Android).

## Credits

- [WebGPUSharp](https://github.com/EmilSV/WebGPUSharp) (MIT) and Dawn (BSD-3-Clause)
- [ppy/SDL3-CS](https://github.com/ppy/SDL3-CS) (MIT) and SDL3 (zlib)
- [ppy/SDL2-CS](https://github.com/ppy/SDL2-CS) (MIT) — browser window/canvas
- [Olve.WebGPU](https://github.com/OliverVea/Olve.WebGPU) (MIT) — Android Dawn build
- [NativeAOT-LLVM](https://github.com/dotnet/runtimelab/tree/feature/NativeAOT-LLVM) (MIT) — WASM compiler
- [Emdawnwebgpu](https://dawn.googlesource.com/dawn/+/refs/heads/main/src/emdawnwebgpu/pkg/) (BSD-3-Clause) — vendored browser WebGPU port
- `font8x8` by Daniel Hepper, based on the public-domain IBM VGA font by
  Marcel Sondaar (public domain)
