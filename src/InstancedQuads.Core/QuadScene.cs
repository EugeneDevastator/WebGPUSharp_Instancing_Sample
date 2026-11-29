using WebGpuSharp;

namespace InstancedQuads;

/// <summary>
/// Platform-independent quad scene: simulation, instanced quad pipeline and the
/// text overlay. The caller owns the WebGPU device/surface and presents the frame.
/// </summary>
public sealed class QuadScene
{
    private readonly Device _device;
    private readonly Queue _queue;
    private readonly QuadRenderer _renderer;
    private readonly TextOverlay _textOverlay;
    private readonly QuadSimulation _simulation = new();

    /// <summary>
    /// Creates the scene synchronously. Use <see cref="CreateAsync"/> in the
    /// browser, where WebGPU pipeline creation must not block.
    /// </summary>
    public QuadScene(Device device, Queue queue, TextureFormat format)
        : this(
            device,
            queue,
            QuadRenderer.CreateSync(device, queue, format),
            TextOverlay.CreateSync(device, queue, format))
    {
    }

    private QuadScene(Device device, Queue queue, QuadRenderer renderer, TextOverlay textOverlay)
    {
        _device = device;
        _queue = queue;
        _renderer = renderer;
        _textOverlay = textOverlay;
    }

    public static async Task<QuadScene> CreateAsync(Device device, Queue queue, TextureFormat format)
    {
        var renderer = await QuadRenderer.CreateAsync(device, queue, format);
        var overlay = await TextOverlay.CreateAsync(device, queue, format);
        return new QuadScene(device, queue, renderer, overlay);
    }

    public int Count => _simulation.Count;

    public int AddQuads(int count) => _simulation.Add(count);

    public int RemoveQuads(int count) => _simulation.Remove(count);

    /// <summary>
    /// Uploads the current quads, draws the scene plus overlay into
    /// <paramref name="surface"/> and presents it.
    /// </summary>
    public void Frame(
        Surface surface,
        uint width,
        uint height,
        float dt,
        double fps,
        string controlsLine)
    {
        _simulation.Update(dt);

        if (_simulation.Count > 0)
        {
            _renderer.Upload(_simulation.Quads);
        }

        var surfaceTexture = surface.GetCurrentTexture();
        var texture = surfaceTexture.Texture;
        if (texture is null)
        {
            return;
        }

        var view = texture.CreateView();
        if (view is null)
        {
            return;
        }

        var encoder = _device.CreateCommandEncoder();
        var pass = encoder.BeginRenderPass(new RenderPassDescriptor
        {
            ColorAttachments =
            [
                new RenderPassColorAttachment
                {
                    View = view,
                    LoadOp = LoadOp.Clear,
                    StoreOp = StoreOp.Store,
                    ClearValue = new Color(0.08f, 0.08f, 0.10f, 1f),
                },
            ],
        });

        _renderer.Draw(pass, _simulation.Count);
        _textOverlay.Draw(pass, width, height, fps, _simulation.Count, controlsLine);

        pass.End();
        _queue.Submit(encoder.Finish());

        // The browser presents the canvas automatically after the JS task ends.
        if (!OperatingSystem.IsBrowser())
        {
            surface.Present();
        }
    }
}
