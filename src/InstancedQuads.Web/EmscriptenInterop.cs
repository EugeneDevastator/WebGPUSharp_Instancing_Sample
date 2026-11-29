using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WebGpuSharp;
using WebGpuSharp.FFI;

namespace InstancedQuads.Web;

/// <summary>
/// Mirrors <c>WGPUEmscriptenSurfaceSourceCanvasHTMLSelector</c> from the
/// emdawnwebgpu webgpu.h header and chains onto <see cref="SurfaceDescriptorFFI"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct EmscriptenSurfaceSourceCanvasHTMLSelectorFFI
{
    public ChainedStruct Chain;
    public StringViewFFI Selector;
}

internal static unsafe class EmscriptenInterop
{
    [DllImport("emscripten", CallingConvention = CallingConvention.Cdecl, EntryPoint = "emscripten_set_main_loop_arg")]
    private static extern void emscripten_set_main_loop_arg(
        delegate* unmanaged[Cdecl]<nint, void> func,
        nint arg,
        int fps,
        int simulateInfiniteLoop);

    [DllImport("emscripten", CallingConvention = CallingConvention.Cdecl, EntryPoint = "emscripten_cancel_main_loop")]
    private static extern void emscripten_cancel_main_loop();

    [DllImport("emscripten", CallingConvention = CallingConvention.Cdecl, EntryPoint = "emscripten_run_script")]
    private static extern void emscripten_run_script(byte* script);

    [DllImport("emscripten", CallingConvention = CallingConvention.Cdecl, EntryPoint = "emscripten_run_script_string")]
    private static extern byte* emscripten_run_script_string(byte* script);

    /// <summary>Evaluates a JavaScript expression and returns the resulting string.</summary>
    public static string? EvaluateString(string script)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(script + "\0");
        fixed (byte* ptr = bytes)
        {
            var result = emscripten_run_script_string(ptr);
            return result == null ? null : Marshal.PtrToStringUTF8((nint)result);
        }
    }

    /// <summary>
    /// Exposes live stats to JavaScript for debugging/automation:
    /// <c>globalThis.__wgpsharp == { fps, quads }</c>.
    /// </summary>
    public static void PublishStats(double fps, int quads)
    {
        var js = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"globalThis.__wgpsharp={{fps:{fps:0.0},quads:{quads}}};\0");

        var bytes = System.Text.Encoding.UTF8.GetBytes(js);
        fixed (byte* ptr = bytes)
        {
            emscripten_run_script(ptr);
        }
    }

    public static void SetMainLoop(Action frame, int fps, bool simulateInfiniteLoop)
    {
        var handle = GCHandle.Alloc(frame);
        emscripten_set_main_loop_arg(
            &Invoke, GCHandle.ToIntPtr(handle), fps, simulateInfiniteLoop ? 1 : 0);
    }

    public static void CancelMainLoop() => emscripten_cancel_main_loop();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Invoke(nint arg) =>
        ((Action)GCHandle.FromIntPtr(arg).Target!)();
}
