using System.Text;
using SDL2;
using WebGpuSharp;
using WebGpuSharp.FFI;
using WebGpuSharp.Marshalling;
using static SDL2.SDL;

namespace InstancedQuads.Web;

/// <summary>
/// Browser entry point. WebAssembly cannot block, so setup is async and the
/// frame callback is driven by Emscripten's requestAnimationFrame main loop.
/// </summary>
internal static class Program
{
    private const int Width = 900;
    private const int Height = 700;
    private const string Controls = "A = +1000   D = -1000   ESC = quit";

    private static Surface _surface = null!;
    private static QuadScene _scene = null!;
    private static bool _running = true;
    private static double _lastTime;
    private static double _fpsWindowStart;
    private static int _frames;
    private static double _fps;

    private static int Main()
    {
        // Fire-and-forget: Emscripten keeps the module alive and the async
        // continuations resume on the browser event loop.
        _ = RunAsync();
        return 0;
    }

    private static async Task RunAsync()
    {
        try
        {
            SDL_SetMainReady();
            if (SDL_Init(SDL_INIT_VIDEO) < 0)
            {
                Console.Error.WriteLine($"SDL_Init failed: {SDL_GetError()}");
                return;
            }

            var window = SDL_CreateWindow(
                "WebGPU instanced quads",
                SDL_WINDOWPOS_UNDEFINED,
                SDL_WINDOWPOS_UNDEFINED,
                Width,
                Height,
                0);

            if (window == IntPtr.Zero)
            {
                Console.Error.WriteLine($"SDL_CreateWindow failed: {SDL_GetError()}");
                return;
            }

            var instance = WebGPU.CreateInstance()
                ?? throw new InvalidOperationException("Failed to create the WebGPU instance.");

            _surface = CreateCanvasSurface(instance);

            var adapter = await instance.RequestAdapterAsync(new RequestAdapterOptions
            {
                CompatibleSurface = _surface,
                PowerPreference = PowerPreference.HighPerformance,
            }) ?? throw new InvalidOperationException("No WebGPU adapter was returned.");

            var device = await adapter.RequestDeviceAsync(new DeviceDescriptor
            {
                UncapturedErrorCallback = (type, message) =>
                    Console.Error.WriteLine($"WebGPU error ({type}): {Encoding.UTF8.GetString(message)}"),
                DeviceLostCallback = (reason, message) =>
                    Console.Error.WriteLine($"Device lost ({reason}): {Encoding.UTF8.GetString(message)}"),
            }) ?? throw new InvalidOperationException("No WebGPU device was returned.");

            var queue = device.GetQueue()
                ?? throw new InvalidOperationException("Failed to get the WebGPU queue.");

            var capabilities = _surface.GetCapabilities(adapter)
                ?? throw new InvalidOperationException("Failed to query surface capabilities.");

            var format = capabilities.Formats[0];

            _surface.Configure(new SurfaceConfiguration
            {
                Device = device,
                Format = format,
                Width = Width,
                Height = Height,
                Usage = TextureUsage.RenderAttachment,
                PresentMode = PresentMode.Fifo,
                AlphaMode = CompositeAlphaMode.Auto,
            });

            _scene = await QuadScene.CreateAsync(device, queue, format);
            _scene.AddQuads(1000);
            EmscriptenInterop.PublishStats(0, _scene.Count);

            _lastTime = NowSeconds();
            _fpsWindowStart = _lastTime;
            Console.WriteLine("Controls:  A = +1000 quads   D = -1000 quads   ESC = quit");

            // Default 0 = requestAnimationFrame. ?fps=N forces a timer-driven
            // loop, useful for debugging when the tab is occluded/throttled.
            var loopFps = ReadLoopFps();
            Console.WriteLine($"Main loop: {(loopFps == 0 ? "requestAnimationFrame" : $"{loopFps} fps timer")}");
            EmscriptenInterop.SetMainLoop(Frame, loopFps, simulateInfiniteLoop: true);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("WebGPU setup failed: " + ex);
        }
    }

    private static void Frame()
    {
        try
        {
            if (!_running)
            {
                EmscriptenInterop.CancelMainLoop();
                return;
            }

            SDL_Event @event;
            while (SDL_PollEvent(out @event) != 0)
            {
                switch (@event.type)
                {
                    case SDL_EventType.SDL_QUIT:
                        _running = false;
                        break;

                    case SDL_EventType.SDL_KEYDOWN:
                        if (@event.key.repeat == 0)
                        {
                            switch (@event.key.keysym.sym)
                            {
                                case SDL_Keycode.SDLK_a:
                                    Console.WriteLine($"  quads: {_scene.AddQuads(1000):N0}");
                                    break;
                                case SDL_Keycode.SDLK_d:
                                    Console.WriteLine($"  quads: {_scene.RemoveQuads(1000):N0}");
                                    break;
                                case SDL_Keycode.SDLK_ESCAPE:
                                    _running = false;
                                    break;
                            }
                        }
                        break;
                }
            }

            if (!_running)
            {
                EmscriptenInterop.CancelMainLoop();
                return;
            }

            var now = NowSeconds();
            var dt = (float)Math.Min(now - _lastTime, 0.1);
            _lastTime = now;

            _scene.Frame(_surface, Width, Height, dt, _fps, Controls);

            _frames++;
            if (now - _fpsWindowStart >= 0.5)
            {
                _fps = _frames / (now - _fpsWindowStart);
                _fpsWindowStart = now;
                _frames = 0;
                EmscriptenInterop.PublishStats(_fps, _scene.Count);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Frame failed: " + ex);
            _running = false;
            EmscriptenInterop.CancelMainLoop();
        }
    }

    private static double NowSeconds() => SDL_GetTicks() / 1000.0;

    private static int ReadLoopFps()
    {
        var query = EmscriptenInterop.EvaluateString("window.location.search") ?? string.Empty;
        var index = query.IndexOf("fps=", StringComparison.Ordinal);
        if (index < 0)
        {
            return 0;
        }

        var value = query[(index + 4)..];
        var end = value.IndexOf('&');
        if (end >= 0)
        {
            value = value[..end];
        }

        return int.TryParse(value, out var fps) ? Math.Clamp(fps, 1, 240) : 0;
    }

    private static unsafe Surface CreateCanvasSurface(Instance instance)
    {
        var selector = "#canvas"u8;

        fixed (byte* selectorPtr = selector)
        {
            var instanceHandle = WebGPUMarshal.GetHandle(instance);

            var canvasSource = new EmscriptenSurfaceSourceCanvasHTMLSelectorFFI
            {
                Chain = new ChainedStruct
                {
                    Next = null,
                    SType = SType.EmscriptenSurfaceSourceCanvasHTMLSelector,
                },
                Selector = StringViewFFI.CreateExplicitlySized(selectorPtr, (nuint)selector.Length),
            };

            var descriptor = new SurfaceDescriptorFFI
            {
                NextInChain = (ChainedStruct*)&canvasSource,
            };

            return instanceHandle.CreateSurface(&descriptor).ToSafeHandle()
                ?? throw new InvalidOperationException("Failed to create the canvas WebGPU surface.");
        }
    }
}
