using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace BadRocks.Core;

/// <summary>Puts together one binary glTF 2.0 file, without extensions, except for light that is brighter than white.</summary>
internal sealed class Glb
{
    private const int Float = 5126, Byte = 5121, Short = 5123, Int = 5125, VertexData = 34962, IndexData = 34963;
    private readonly MemoryStream _data = new();
    private readonly JsonArray _nodes = [], _meshes = [], _materials = [], _textures = [], _images = [], _accessors = [], _views = [], _roots = [];

    /// <param name="file">A picture beside the model, or null to put it inside.</param>
    public int Texture(string name, byte[]? png, string? file)
    {
        _images.Add(file is null ? new JsonObject { ["name"] = name, ["mimeType"] = "image/png", ["bufferView"] = View(png!, null) } : new JsonObject { ["uri"] = file });
        _textures.Add(new JsonObject { ["sampler"] = 0, ["source"] = _images.Count - 1 });
        return _textures.Count - 1;
    }

    public int Material(string name, int color, int normal, int surface, float roughness, bool torn = false, Vector3 glow = default)
    {
        JsonObject Texture(int i) => new() { ["index"] = i };
        _materials.Add(new JsonObject
        {
            ["name"] = name,
            ["pbrMetallicRoughness"] = new JsonObject { ["baseColorTexture"] = Texture(color), ["metallicRoughnessTexture"] = Texture(surface), ["roughnessFactor"] = MathF.Round(roughness, 3) },
            ["normalTexture"] = Texture(normal),
        });
        if (glow != default) Shine(glow, color);
        if (torn) (_materials[^1]!["alphaMode"], _materials[^1]!["alphaCutoff"]) = ("MASK", 0.5f);
        return _materials.Count - 1;
    }

    /// <summary>A material without textures: all colour comes from the vertices.</summary>
    public int PlainMaterial(string name, float roughness, Vector3 glow = default)
    {
        _materials.Add(new JsonObject { ["name"] = name, ["pbrMetallicRoughness"] = new JsonObject { ["metallicFactor"] = 0, ["roughnessFactor"] = MathF.Round(roughness, 3) } });
        if (glow != default) Shine(glow, null);
        return _materials.Count - 1;
    }

    /// <summary>Lets the last material shine. A light brighter than white needs an extension; loaders that do not know it show it as bright as white.</summary>
    private void Shine(Vector3 glow, int? picture)
    {
        float strength = MathF.Max(1, MathF.Max(glow.X, MathF.Max(glow.Y, glow.Z)));
        var c = glow / strength;
        var material = _materials[^1]!;
        material["emissiveFactor"] = new JsonArray(MathF.Round(c.X, 4), MathF.Round(c.Y, 4), MathF.Round(c.Z, 4));
        if (picture is { } p) material["emissiveTexture"] = new JsonObject { ["index"] = p };
        if (strength <= 1) return;
        material["extensions"] = new JsonObject { ["KHR_materials_emissive_strength"] = new JsonObject { ["emissiveStrength"] = MathF.Round(strength, 3) } };
        _strong = true;
    }
    private bool _strong;

    public int Mesh(string name, params (Vertex[] Vertices, int[] Indices, int? Material)[] parts)
    {
        _meshes.Add(new JsonObject { ["name"] = name, ["primitives"] = new JsonArray([.. parts.Select(p => Part(p.Vertices, p.Indices, p.Material))]) });
        return _meshes.Count - 1;
    }

    private JsonNode Part(Vertex[] vertices, int[] indices, int? material)
    {
        int n = vertices.Length;
        int position = Accessor<Vector3>([.. vertices.Select(v => v.Position)], Float, n, "VEC3", VertexData);
        _accessors[position]!["min"] = Numbers(vertices.Select(v => v.Position).Aggregate(Vector3.Min));
        _accessors[position]!["max"] = Numbers(vertices.Select(v => v.Position).Aggregate(Vector3.Max));
        var attributes = new JsonObject { ["POSITION"] = position };
        if (material is not null)
        {
            attributes["NORMAL"] = Accessor<Vector3>([.. vertices.Select(v => v.Normal)], Float, n, "VEC3", VertexData);
            if (_textures.Count > 0) attributes["TEXCOORD_0"] = Accessor<Vector2>([.. vertices.Select(v => v.Uv)], Float, n, "VEC2", VertexData);
            attributes["COLOR_0"] = Accessor<uint>([.. vertices.Select(v => v.Color)], Byte, n, "VEC4", VertexData);
            _accessors[^1]!["normalized"] = true;
        }
        int index = n <= ushort.MaxValue ? Accessor<ushort>([.. indices.Select(i => (ushort)i)], Short, indices.Length, "SCALAR", IndexData) : Accessor<int>(indices, Int, indices.Length, "SCALAR", IndexData);
        var primitive = new JsonObject { ["attributes"] = attributes, ["indices"] = index };
        if (material is { } m) primitive["material"] = m;
        return primitive;
    }

    public int Node(string name, int? parent, int? mesh = null, Vector3 at = default, Quaternion? turn = null, JsonObject? extras = null)
    {
        var node = new JsonObject { ["name"] = name };
        if (mesh is { } m) node["mesh"] = m;
        if (at != default) node["translation"] = Numbers(at);
        if (turn is { } q && q != Quaternion.Identity) node["rotation"] = new JsonArray(q.X, q.Y, q.Z, q.W);
        if (extras is not null) node["extras"] = extras;
        _nodes.Add(node);
        int id = _nodes.Count - 1;
        if (parent is not { } p) { _roots.Add(id); return id; }
        if (_nodes[p]!["children"] is not JsonArray children) _nodes[p]!["children"] = children = [];
        children.Add(id);
        return id;
    }

    public byte[] Build()
    {
        Pad(_data, 0);
        var root = new JsonObject { ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "BadRocks" }, ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = _roots }) };
        foreach (var (name, list) in new[] { ("nodes", _nodes), ("meshes", _meshes), ("materials", _materials), ("textures", _textures), ("images", _images), ("accessors", _accessors), ("bufferViews", _views) })
            if (list.Count > 0) root[name] = list;
        if (_strong) root["extensionsUsed"] = new JsonArray("KHR_materials_emissive_strength");
        // Smooth from near and far, repeating in both directions.
        if (_textures.Count > 0) root["samplers"] = new JsonArray(new JsonObject { ["magFilter"] = 9729, ["minFilter"] = 9987, ["wrapS"] = 10497, ["wrapT"] = 10497 });
        root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _data.Length });

        using var json = new MemoryStream();
        json.Write(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Pad(json, (byte)' ');
        using var file = new MemoryStream();
        Words(0x46546C67, 2, (uint)(28 + json.Length + _data.Length), (uint)json.Length, 0x4E4F534A);
        json.WriteTo(file);
        Words((uint)_data.Length, 0x004E4942);
        _data.WriteTo(file);
        return file.ToArray();

        void Words(params uint[] words)
        {
            var bytes = new byte[words.Length * 4];
            for (int i = 0; i < words.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), words[i]);
            file.Write(bytes);
        }
    }

    private static JsonArray Numbers(Vector3 v) => new(v.X, v.Y, v.Z);

    private int Accessor<T>(T[] values, int component, int count, string type, int target) where T : unmanaged
    {
        _accessors.Add(new JsonObject { ["bufferView"] = View(MemoryMarshal.AsBytes<T>(values).ToArray(), target), ["componentType"] = component, ["count"] = count, ["type"] = type });
        return _accessors.Count - 1;
    }

    private int View(byte[] bytes, int? target)
    {
        Pad(_data, 0);
        var view = new JsonObject { ["buffer"] = 0, ["byteOffset"] = _data.Length, ["byteLength"] = bytes.Length };
        if (target is { } t) view["target"] = t;
        _data.Write(bytes);
        _views.Add(view);
        return _views.Count - 1;
    }

    private static void Pad(MemoryStream stream, byte with) { while (stream.Length % 4 != 0) stream.WriteByte(with); }
}
