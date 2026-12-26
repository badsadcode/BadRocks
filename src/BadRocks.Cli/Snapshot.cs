using System.Numerics;
using BadRocks.Core;
using BadRocks.Rendering;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using CoreImage = BadRocks.Core.Image;

namespace BadRocks.Cli;

/// <summary>Renders pictures through a hidden window, with the renderer of the app.</summary>
internal sealed unsafe class Snapshot : IDisposable
{
    private readonly IWindow _window;
    private readonly GL _gl;
    private readonly RockRenderer _renderer;

    public Snapshot()
    {
        _window = Window.Create(WindowOptions.Default with { IsVisible = false, Size = new Vector2D<int>(64, 64), API = new GraphicsAPI(ContextAPI.OpenGL, new APIVersion(3, 3)) });
        _window.Initialize();
        _gl = _window.CreateOpenGL();
        _renderer = new RockRenderer(name => _window.GLContext!.TryGetProcAddress(name, out nint address) ? address : 0, false);
    }

    public (CoreImage Picture, FrameStats Stats) Take(IReadOnlyList<Placed> scene, View view)
    {
        _renderer.Show(scene);
        uint width = (uint)view.Width, height = (uint)view.Height, color = _gl.GenRenderbuffer(), frame = _gl.GenFramebuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, color);
        _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Rgba8, width, height);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, frame);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, color);
        var stats = _renderer.Render(view with { Framebuffer = frame });
        var raw = new byte[width * height * 4];
        fixed (byte* p = raw) _gl.ReadPixels(0, 0, width, height, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        _gl.DeleteFramebuffer(frame);
        _gl.DeleteRenderbuffer(color);
        // GL starts at the bottom.
        var picture = new CoreImage((int)width, (int)height);
        for (int y = 0; y < height; y++) Array.Copy(raw, (height - 1 - y) * width * 4, picture.Pixels, y * width * 4, width * 4);
        return (picture, stats);
    }

    /// <summary>One rock, filling the picture.</summary>
    public CoreImage Portrait(Rock rock, int width, int height, Func<View, View>? change = null, float yaw = 0.6f, float pitch = 0.26f, Dug dug = Dug.Free)
    {
        var scene = Scenes.Row([rock], dug);
        var (min, max) = Scenes.Bounds(scene);
        var view = View.Of(min, max, width, height, yaw, pitch) with { Level = 0 };
        return Take(scene, change?.Invoke(view) ?? view).Picture;
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _window.Dispose();
    }
}
