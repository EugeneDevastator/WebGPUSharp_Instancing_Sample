using WebGpuSharp;

namespace InstancedQuads;

/// <summary>
/// Builds the shared render-pipeline descriptor. Desktop/Android use the sync
/// path, the browser build uses <see cref="CreateAsync"/> because WebAssembly
/// cannot block on the WebGPU callback thread.
/// </summary>
internal static class RenderPipelines
{
    public static RenderPipeline CreateSync(
        Device device,
        string label,
        ShaderModule shader,
        PipelineLayout layout,
        TextureFormat format)
    {
        var descriptor = MakeDescriptor(label, shader, layout, format);
        return device.CreateRenderPipelineSync(descriptor);
    }

    public static Task<RenderPipeline> CreateAsync(
        Device device,
        string label,
        ShaderModule shader,
        PipelineLayout layout,
        TextureFormat format)
    {
        var descriptor = MakeDescriptor(label, shader, layout, format);
        return device.CreateRenderPipelineAsync(descriptor);
    }

    private static RenderPipelineDescriptor MakeDescriptor(
        string label,
        ShaderModule shader,
        PipelineLayout layout,
        TextureFormat format) =>
        new()
        {
            Label = label,
            Layout = layout,
            Vertex = new VertexState
            {
                Module = shader,
                EntryPoint = "vs_main",
            },
            Fragment = new FragmentState
            {
                Module = shader,
                EntryPoint = "fs_main",
                Targets =
                [
                    new ColorTargetState
                    {
                        Format = format,
                        Blend = new BlendState
                        {
                            Color = new BlendComponent
                            {
                                SrcFactor = BlendFactor.SrcAlpha,
                                DstFactor = BlendFactor.OneMinusSrcAlpha,
                                Operation = BlendOperation.Add,
                            },
                            Alpha = new BlendComponent
                            {
                                SrcFactor = BlendFactor.One,
                                DstFactor = BlendFactor.OneMinusSrcAlpha,
                                Operation = BlendOperation.Add,
                            },
                        },
                    },
                ],
            },
            Primitive = new PrimitiveState
            {
                Topology = PrimitiveTopology.TriangleList,
            },
        };
}
