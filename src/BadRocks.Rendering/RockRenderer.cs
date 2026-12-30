using System.Numerics;
using BadRocks.Core;
using Silk.NET.OpenGL;
using CoreImage = BadRocks.Core.Image;
using Vertex = BadRocks.Core.Vertex;

namespace BadRocks.Rendering;

/// <summary>Draws rocks with the look of a plain glTF material, a shadow map and 4x MSAA. Works on GL 3.3 and GLES 3.0.</summary>
public sealed unsafe class RockRenderer : IDisposable
{
    private const int ShadowSize = 2048;
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.42f, 0.80f, 0.55f));

    private sealed record Gpu(uint Vao, uint Lines, uint[] Buffers, int Count);
    private sealed record Pictures(uint Color, uint Normal, uint Surface);

    private readonly GL _gl;
    private readonly bool _es;
    private readonly uint _rocks, _depth, _plane, _shadowMap, _shadowTarget;
    private readonly Dictionary<(uint, string), int> _uniforms = [];
    private readonly Dictionary<(Rock, int), Gpu> _meshes = [], _cuts = [];
    private readonly Dictionary<Skin, Gpu> _skins = [];
    private readonly Dictionary<RockTexture, Pictures> _textures = [];
    private readonly Dictionary<Rock, Gpu> _bodies = [];
    private readonly Gpu _ground, _person;
    private IReadOnlyList<Placed> _scene = [];
    private uint _msaa, _msaaColor, _msaaDepth;
    private (int, int) _size;

    public RockRenderer(Func<string, nint> getProcAddress, bool es)
    {
        _gl = GL.GetApi(getProcAddress);
        _es = es;
        _rocks = Program(Shaders.RockVertex, Shaders.RockFragment);
        _depth = Program(Shaders.RockVertex, Shaders.DepthFragment);
        _plane = Program(Shaders.RockVertex, Shaders.PlaneFragment);

        _shadowMap = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _shadowMap);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.DepthComponent24, ShadowSize, ShadowSize, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, null);
        Parameter(TextureParameterName.TextureMinFilter, GLEnum.Linear);
        Parameter(TextureParameterName.TextureMagFilter, GLEnum.Linear);
        Parameter(TextureParameterName.TextureWrapS, GLEnum.ClampToEdge);
        Parameter(TextureParameterName.TextureWrapT, GLEnum.ClampToEdge);
        Parameter(TextureParameterName.TextureCompareMode, GLEnum.CompareRefToTexture);
        Parameter(TextureParameterName.TextureCompareFunc, GLEnum.Lequal);
        _shadowTarget = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowTarget);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _shadowMap, 0);
        var none = GLEnum.None;
        _gl.DrawBuffers(1, &none);
        _gl.ReadBuffer(ReadBufferMode.None);
        CheckTarget();

        _ground = Create([.. new[] { new Vector3(-1, 0, 1), new(1, 0, 1), new(1, 0, -1), new(-1, 0, -1) }.Select(p => new Vertex(p, Vector3.UnitY, default, uint.MaxValue))], [0, 1, 2, 0, 2, 3]);
        var person = Figure();
        _person = Create(person.Vertices, person.Indices);
    }

    /// <summary>What to draw from now on. Rocks that stay keep their buffers.</summary>
    public void Show(IReadOnlyList<Placed> scene)
    {
        _scene = scene;
        var used = scene.Select(p => p.Rock).ToHashSet();
        foreach (var key in _meshes.Keys.Where(k => !used.Contains(k.Item1)).ToList()) { Delete(_meshes[key]); _meshes.Remove(key); }
        foreach (var key in _cuts.Keys.Where(k => !used.Contains(k.Item1)).ToList()) { Delete(_cuts[key]); _cuts.Remove(key); }
        var skins = used.SelectMany(r => r.Levels).SelectMany(l => l.Skins).ToHashSet();
        foreach (var key in _skins.Keys.Where(k => !skins.Contains(k)).ToList()) { Delete(_skins[key]); _skins.Remove(key); }
        foreach (var key in _bodies.Keys.Where(k => !used.Contains(k)).ToList()) { Delete(_bodies[key]); _bodies.Remove(key); }
    }

    public FrameStats Render(View v)
    {
        // Everything a frame needs is uploaded first, because that changes the bindings.
        var draws = new List<(Gpu Mesh, Matrix4x4 Model, Pictures? Pictures, float Rough, bool Torn, Vector3 Glow)>();
        var open = new List<(Gpu Mesh, Matrix4x4 Model)>();
        int triangles = 0, shown = 0;
        float nearer = MathF.Tan(v.Angle / 2) / MathF.Tan(0.61f);
        foreach (var placed in _scene)
        {
            var rock = placed.Rock;
            shown = v.Level >= 0 ? Math.Min(v.Level, rock.Levels.Count - 1) : LevelFor(rock, Vector3.Distance(v.Eye, placed.Place.Translation) * nearer);
            var level = rock.Levels[shown];
            if (!_meshes.TryGetValue((rock, shown), out var mesh)) _meshes[(rock, shown)] = mesh = Create(level.Vertices, level.Indices);
            var texture = RockTexture.For(rock.Recipe, v.TextureSize);
            draws.Add((mesh, placed.Place, texture is null ? null : Load(texture), Exporter.Gloss(rock.Recipe.Wet), false, default));
            if (rock.Kind.Joins && rock.Recipe.Closed == 0)
            {
                if (!_cuts.TryGetValue((rock, shown), out var cut)) _cuts[(rock, shown)] = cut = Create([.. level.Solid.Points.Select(p => new Vertex(p, Vector3.UnitY, default, uint.MaxValue))], [.. level.Solid.Triangles]);
                open.Add((cut, placed.Place));
            }
            foreach (var skin in level.Skins)
            {
                if (!_skins.TryGetValue(skin, out var over)) _skins[skin] = over = Create(skin.Vertices, skin.Indices);
                var painted = RockTexture.For(skin.Name, rock.Recipe.Style, v.TextureSize);
                draws.Add((over, placed.Place, painted is null ? null : Load(painted), painted is null && !skin.Torn ? 0.25f : 1, skin.Torn && painted is not null, skin.Glows ? Exporter.GlowOf(rock.Recipe) : default));
            }
            triangles += level.Triangles;
            if (v.Collision && !_bodies.ContainsKey(rock)) _bodies[rock] = Create([.. rock.Body.Points.Select(p => new Vertex(p, Vector3.UnitY, default, uint.MaxValue))], [.. rock.Body.Triangles]);
        }
        var (min, max) = Scenes.Bounds(_scene);
        if (v.Person is { } at)
        {
            draws.Add((_person, Matrix4x4.CreateTranslation(at), null, 1, false, default));
            (min, max) = (Vector3.Min(min, at - new Vector3(0.3f, 0, 0.3f)), Vector3.Max(max, at + new Vector3(0.3f, 1.8f, 0.3f)));
        }
        var centre = (min + max) / 2;
        float reach = MathF.Max(Vector3.Distance(min, max) / 2 * 1.35f, 0.05f);
        EnsureTarget(v.Width, v.Height);
        Reset();

        var light = Matrix4x4.CreateLookAt(centre + Sun * reach * 3, centre, Vector3.UnitY) * Matrix4x4.CreateOrthographic(reach * 2, reach * 2, 0.01f, reach * 6);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowTarget);
        _gl.Viewport(0, 0, ShadowSize, ShadowSize);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        _gl.UseProgram(_depth);
        Set(_depth, "uViewProjection", light);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(1.5f, 3);
        // Both sides, because cliff pieces have no backs.
        _gl.Disable(EnableCap.CullFace);
        foreach (var (mesh, model, _, _, torn, _) in draws) { if (torn) continue; Set(_depth, "uModel", model); Draw(mesh.Vao, PrimitiveType.Triangles, mesh.Count); }
        _gl.Disable(EnableCap.PolygonOffsetFill);
        _gl.Enable(EnableCap.CullFace);

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.Viewport(0, 0, (uint)v.Width, (uint)v.Height);
        var day = v.Night ? new Vector3(0.05f, 0.065f, 0.11f) : Vector3.One;
        // The background is sRGB, light is not.
        var background = v.Background * new Vector3(MathF.Pow(day.X, 1 / 2.2f), MathF.Pow(day.Y, 1 / 2.2f), MathF.Pow(day.Z, 1 / 2.2f));
        _gl.ClearColor(background.X, background.Y, background.Z, 1);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        var projection = v.Camera * v.Projection;
        Bind(4, _shadowMap);
        if (v.Ground)
        {
            Use(_plane);
            Set(_plane, "uBackground", v.Background); Set(_plane, "uCentre", centre with { Y = 0 }); Set(_plane, "uReach", reach * 3);
            Set(_plane, "uModel", Matrix4x4.CreateScale(400) * Matrix4x4.CreateRotationZ(Geo.Radians(v.Slope)));
            Draw(_ground.Vao, PrimitiveType.Triangles, _ground.Count);
        }
        Use(_rocks);
        Set(_rocks, "uTint", new Vector3(0.93f, 0.72f, 0.36f));
        Set(_rocks, "uColor", 0); Set(_rocks, "uNormal", 1); Set(_rocks, "uSurface", 2);
        foreach (var (mesh, model, pictures, rough, torn, glow) in draws)
        {
            if (pictures is not null) { Bind(0, pictures.Color); Bind(1, pictures.Normal); Bind(2, pictures.Surface); }
            Set(_rocks, "uMode", v.Mode switch { ViewMode.Wireframe => 1, ViewMode.Clay => 2, _ => pictures is null ? 3 : 0 });
            Set(_rocks, "uTorn", torn ? 1 : 0);
            if (torn) _gl.Enable(EnableCap.SampleAlphaToCoverage); else _gl.Disable(EnableCap.SampleAlphaToCoverage);
            Set(_rocks, "uRough", rough);
            Set(_rocks, "uGlow", glow);

            Set(_rocks, "uModel", model);
            if (v.Mode == ViewMode.Wireframe) Draw(mesh.Lines, PrimitiveType.Lines, mesh.Count * 2); else Draw(mesh.Vao, PrimitiveType.Triangles, mesh.Count);
        }
        _gl.Disable(EnableCap.SampleAlphaToCoverage);
        // Where a cliff piece is open, its closed shape shows as a dark cut, instead of a view through to the ground.
        Set(_rocks, "uTorn", 0); Set(_rocks, "uMode", 1); Set(_rocks, "uTint", new Vector3(0.2f, 0.21f, 0.23f));
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(2, 8);
        if (v.Mode != ViewMode.Wireframe) foreach (var (mesh, model) in open) { Set(_rocks, "uModel", model); Draw(mesh.Vao, PrimitiveType.Triangles, mesh.Count); }
        _gl.Disable(EnableCap.PolygonOffsetFill);
        if (v.Collision)
        {
            Set(_rocks, "uTorn", 0);
            Set(_rocks, "uMode", 1);
            Set(_rocks, "uTint", new Vector3(0.35f, 0.95f, 0.55f));
            foreach (var placed in _scene) { Set(_rocks, "uModel", placed.Place); Draw(_bodies[placed.Rock].Lines, PrimitiveType.Lines, _bodies[placed.Rock].Count * 2); }
        }

        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _msaa);
        _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, v.Framebuffer);
        _gl.BlitFramebuffer(0, 0, v.Width, v.Height, 0, 0, v.Width, v.Height, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, v.Framebuffer);
        _gl.BindVertexArray(0);
        _gl.UseProgram(0);
        var error = _gl.GetError();
        if (error != GLEnum.NoError) throw new InvalidOperationException($"OpenGL error {error} while drawing.");
        return new(triangles, _scene.Count, shown);

        void Use(uint program)
        {
            _gl.UseProgram(program);
            Set(program, "uViewProjection", projection); Set(program, "uLight", light); Set(program, "uSun", Sun); Set(program, "uDay", day); Set(program, "uEye", v.Eye);
            Set(program, "uTexel", reach * 2 / ShadowSize); Set(program, "uShadow", 4);
        }
    }

    /// <summary>Distances are for the view of 70 degrees that a game has. A longer lens brings things nearer.</summary>
    public static int LevelFor(Rock rock, float distance) { int i = 0; while (i < rock.Levels.Count - 1 && distance > rock.Levels[i].Until) i++; return i; }

    /// <summary>A plain person, 1.8 m tall, to show how large things are.</summary>
    private static (Vertex[] Vertices, int[] Indices) Figure()
    {
        (float Y, float X, float Z)[] rings = [(0, 0.13f, 0.09f), (0.45f, 0.15f, 0.10f), (0.9f, 0.18f, 0.12f), (1.2f, 0.17f, 0.11f), (1.42f, 0.23f, 0.12f), (1.5f, 0.08f, 0.07f), (1.56f, 0.075f, 0.09f), (1.68f, 0.095f, 0.11f), (1.77f, 0.07f, 0.08f), (1.8f, 0.01f, 0.01f)];
        const int sides = 14;
        var vertices = new List<Vertex>();
        var indices = new List<int>();
        for (int i = 0; i < rings.Length; i++)
            for (int k = 0; k < sides; k++)
            {
                float a = MathF.Tau * k / sides;
                var (y, x, z) = rings[i];
                vertices.Add(new(new(MathF.Sin(a) * x, y, MathF.Cos(a) * z), Vector3.Normalize(new(MathF.Sin(a) / x, 0, MathF.Cos(a) / z)), default, 0xFF2D62B4));
                if (i == 0) continue;
                int n = (k + 1) % sides, low = (i - 1) * sides, high = i * sides;
                indices.AddRange([low + k, low + n, high + n, low + k, high + n, high + k]);
            }
        return ([.. vertices], [.. indices]);
    }

    // ---------------------------------------------------------------- the API underneath

    private void Draw(uint vao, PrimitiveType kind, int count) { _gl.BindVertexArray(vao); _gl.DrawElements(kind, (uint)count, DrawElementsType.UnsignedInt, null); }

    // Avalonia shares its context, so nothing about the state can be taken for granted.
    private void Reset()
    {
        foreach (var cap in new[] { EnableCap.ScissorTest, EnableCap.StencilTest, EnableCap.Blend }) _gl.Disable(cap);
        _gl.Enable(EnableCap.DepthTest); _gl.DepthFunc(DepthFunction.Lequal); _gl.DepthMask(true); _gl.ColorMask(true, true, true, true);
        _gl.Enable(EnableCap.CullFace); _gl.CullFace(TriangleFace.Back); _gl.FrontFace(FrontFaceDirection.Ccw);
        for (uint unit = 0; unit < 5; unit++) _gl.BindSampler(unit, 0);
    }

    private Gpu Create(Vertex[] vertices, int[] indices)
    {
        var lines = new int[indices.Length * 2];
        for (int i = 0; i < indices.Length; i++) { lines[i * 2] = indices[i]; lines[i * 2 + 1] = indices[i % 3 == 2 ? i - 2 : i + 1]; }
        uint v = Buffer(BufferTargetARB.ArrayBuffer, vertices), a = Buffer(BufferTargetARB.ElementArrayBuffer, indices), b = Buffer(BufferTargetARB.ElementArrayBuffer, lines);
        return new(Vao(v, a), Vao(v, b), [v, a, b], indices.Length);
    }

    private uint Vao(uint vertices, uint indices)
    {
        uint vao = _gl.GenVertexArray();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vertices);
        for (uint i = 0; i < 4; i++) _gl.EnableVertexAttribArray(i);
        uint stride = (uint)sizeof(Vertex);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)12);
        _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)24);
        _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.UnsignedByte, true, stride, (void*)32);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, indices);
        _gl.BindVertexArray(0);
        return vao;
    }

    private uint Buffer<T>(BufferTargetARB target, T[] data) where T : unmanaged
    {
        _gl.BindVertexArray(0);
        uint buffer = _gl.GenBuffer();
        _gl.BindBuffer(target, buffer);
        fixed (T* p = data) _gl.BufferData(target, (nuint)(data.Length * sizeof(T)), p, BufferUsageARB.StaticDraw);
        return buffer;
    }

    private Pictures Load(RockTexture t)
    {
        if (_textures.TryGetValue(t, out var known)) return known;
        return _textures[t] = new(Texture(t.Color, true), Texture(t.Normal, false), Texture(t.Surface, false));
    }

    private uint Texture(CoreImage image, bool color)
    {
        uint texture = _gl.GenTexture();
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        fixed (byte* p = image.Pixels) _gl.TexImage2D(TextureTarget.Texture2D, 0, color ? InternalFormat.Srgb8Alpha8 : InternalFormat.Rgba8, (uint)image.Width, (uint)image.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        _gl.GenerateMipmap(TextureTarget.Texture2D);
        Parameter(TextureParameterName.TextureMinFilter, GLEnum.LinearMipmapLinear);
        Parameter(TextureParameterName.TextureMagFilter, GLEnum.Linear);
        Parameter(TextureParameterName.TextureWrapS, GLEnum.Repeat);
        Parameter(TextureParameterName.TextureWrapT, GLEnum.Repeat);
        _gl.TexParameter(TextureTarget.Texture2D, (TextureParameterName)0x84FE, 8f); // anisotropy, which not every GLES driver knows
        _gl.GetError();
        return texture;
    }

    private void Bind(int unit, uint texture) { _gl.ActiveTexture(TextureUnit.Texture0 + unit); _gl.BindTexture(TextureTarget.Texture2D, texture); }
    private void Parameter(TextureParameterName name, GLEnum value) => _gl.TexParameter(TextureTarget.Texture2D, name, (int)value);

    private void EnsureTarget(int width, int height)
    {
        if (_size == (width, height)) return;
        ReleaseTarget();
        _size = (width, height);
        _msaaColor = Storage(InternalFormat.Rgba8);
        _msaaDepth = Storage(InternalFormat.DepthComponent24);
        _msaa = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msaa);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _msaaColor);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _msaaDepth);
        CheckTarget();

        uint Storage(InternalFormat format)
        {
            uint buffer = _gl.GenRenderbuffer();
            _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, buffer);
            _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, 4, format, (uint)width, (uint)height);
            return buffer;
        }
    }

    private void CheckTarget()
    {
        var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete) throw new InvalidOperationException($"Framebuffer incomplete: {status}");
    }

    private uint Program(string vertex, string fragment)
    {
        string header = _es ? "#version 300 es\nprecision highp float;\nprecision highp int;\n" : "#version 330 core\n";
        uint program = _gl.CreateProgram();
        foreach (var (type, source) in new[] { (ShaderType.VertexShader, vertex), (ShaderType.FragmentShader, fragment) })
        {
            uint shader = _gl.CreateShader(type);
            _gl.ShaderSource(shader, header + source);
            _gl.CompileShader(shader);
            if (_gl.GetShader(shader, ShaderParameterName.CompileStatus) == 0) throw new InvalidOperationException($"{type}: {_gl.GetShaderInfoLog(shader)}");
            _gl.AttachShader(program, shader);
            _gl.DeleteShader(shader);
        }
        _gl.LinkProgram(program);
        if (_gl.GetProgram(program, ProgramPropertyARB.LinkStatus) == 0) throw new InvalidOperationException(_gl.GetProgramInfoLog(program));
        return program;
    }

    private int At(uint program, string name) => _uniforms.TryGetValue((program, name), out int at) ? at : _uniforms[(program, name)] = _gl.GetUniformLocation(program, name);
    private void Set(uint program, string name, Matrix4x4 value) => _gl.UniformMatrix4(At(program, name), 1, false, (float*)&value);
    private void Set(uint program, string name, Vector3 value) => _gl.Uniform3(At(program, name), value.X, value.Y, value.Z);
    private void Set(uint program, string name, float value) => _gl.Uniform1(At(program, name), value);
    private void Set(uint program, string name, int value) => _gl.Uniform1(At(program, name), value);

    private void Delete(Gpu mesh)
    {
        _gl.DeleteVertexArray(mesh.Vao); _gl.DeleteVertexArray(mesh.Lines);
        foreach (uint buffer in mesh.Buffers) _gl.DeleteBuffer(buffer);
    }

    private void ReleaseTarget()
    {
        if (_msaa == 0) return;
        _gl.DeleteFramebuffer(_msaa); _gl.DeleteRenderbuffer(_msaaColor); _gl.DeleteRenderbuffer(_msaaDepth);
        _msaa = 0;
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes.Values.Concat(_skins.Values).Concat(_cuts.Values).Concat(_bodies.Values).Append(_ground).Append(_person)) Delete(mesh);
        foreach (var t in _textures.Values) foreach (uint id in new[] { t.Color, t.Normal, t.Surface }) _gl.DeleteTexture(id);
        ReleaseTarget();
        _gl.DeleteFramebuffer(_shadowTarget);
        _gl.DeleteTexture(_shadowMap);
        foreach (uint program in new[] { _rocks, _depth, _plane }) _gl.DeleteProgram(program);
    }
}
