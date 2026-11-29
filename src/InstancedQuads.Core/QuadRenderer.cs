using System.Runtime.CompilerServices;
using WebGpuSharp;
using GpuBuffer = WebGpuSharp.Buffer;

namespace InstancedQuads;

internal sealed class QuadRenderer
{
    private readonly Queue _queue;
    private readonly GpuBuffer _quadBuffer;
    private readonly BindGroupLayout _bindGroupLayout;
    private readonly PipelineLayout _pipelineLayout;
    private readonly BindGroup _bindGroup;
    private readonly RenderPipeline _pipeline;

    private QuadRenderer(
        Queue queue,
        GpuBuffer quadBuffer,
        BindGroupLayout bindGroupLayout,
        PipelineLayout pipelineLayout,
        BindGroup bindGroup,
        RenderPipeline pipeline)
    {
        _queue = queue;
        _quadBuffer = quadBuffer;
        _bindGroupLayout = bindGroupLayout;
        _pipelineLayout = pipelineLayout;
        _bindGroup = bindGroup;
        _pipeline = pipeline;
    }

    public static QuadRenderer CreateSync(Device device, Queue queue, TextureFormat format)
    {
        ValidateQuadLayout();
        var resources = CreateResources(device);
        var pipeline = RenderPipelines.CreateSync(
            device, "quads", resources.Shader, resources.PipelineLayout, format);

        return new QuadRenderer(
            queue,
            resources.QuadBuffer,
            resources.BindGroupLayout,
            resources.PipelineLayout,
            resources.BindGroup,
            pipeline);
    }

    public static async Task<QuadRenderer> CreateAsync(Device device, Queue queue, TextureFormat format)
    {
        ValidateQuadLayout();
        var resources = CreateResources(device);
        var pipeline = await RenderPipelines.CreateAsync(
            device, "quads", resources.Shader, resources.PipelineLayout, format);

        return new QuadRenderer(
            queue,
            resources.QuadBuffer,
            resources.BindGroupLayout,
            resources.PipelineLayout,
            resources.BindGroup,
            pipeline);
    }

    private sealed record Resources(
        GpuBuffer QuadBuffer,
        BindGroupLayout BindGroupLayout,
        PipelineLayout PipelineLayout,
        BindGroup BindGroup,
        ShaderModule Shader);

    private static Resources CreateResources(Device device)
    {
        var bufferSize = (ulong)QuadSimulation.MaxQuads * Quad.SizeInBytes;

        var quadBuffer = device.CreateBuffer(new BufferDescriptor
        {
            Label = "quads",
            Size = bufferSize,
            Usage = BufferUsage.Storage | BufferUsage.CopyDst,
        });

        var bindGroupLayout = device.CreateBindGroupLayout(new BindGroupLayoutDescriptor
        {
            Label = "quads",
            Entries =
            [
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Visibility = ShaderStage.Vertex,
                    Buffer = new BufferBindingLayout
                    {
                        Type = BufferBindingType.ReadOnlyStorage,
                    },
                },
            ],
        });

        var bindGroup = device.CreateBindGroup(new BindGroupDescriptor
        {
            Label = "quads",
            Layout = bindGroupLayout,
            Entries =
            [
                new BindGroupEntry
                {
                    Binding = 0,
                    Buffer = quadBuffer,
                    Offset = 0,
                    Size = bufferSize,
                },
            ],
        });

        var pipelineLayout = device.CreatePipelineLayout(new PipelineLayoutDescriptor
        {
            Label = "quads",
            BindGroupLayouts = [bindGroupLayout],
        });

        var shader = device.CreateShaderModuleWGSL(new ShaderModuleWGSLDescriptor
        {
            Code = ShaderSource.Quads,
        });

        return new Resources(quadBuffer, bindGroupLayout, pipelineLayout, bindGroup, shader);
    }

    private static void ValidateQuadLayout()
    {
        if (Unsafe.SizeOf<Quad>() != Quad.SizeInBytes)
        {
            throw new InvalidOperationException(
                $"Quad must be {Quad.SizeInBytes} bytes to match the WGSL layout, but was {Unsafe.SizeOf<Quad>()}.");
        }
    }

    public void Upload(ReadOnlySpan<Quad> quads) =>
        _queue.WriteBuffer(_quadBuffer, 0, quads);

    public void Draw(RenderPassEncoder pass, int quadCount)
    {
        pass.SetPipeline(_pipeline);
        pass.SetBindGroup(0, _bindGroup);

        if (quadCount > 0)
        {
            pass.Draw(6, (uint)quadCount);
        }
    }
}
