using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace TLDVR.FullBodyTrial;

[Serializable]
public sealed class FittedLayer
{
    public string mesh, texture, gear;
    public int triangles, hands;
}

[Serializable]
public sealed class FittedActor
{
    public string actor, sourceHash;
    public string[] gear, names;
    public float[] eye, bones;
    public int[] parents;
    public ActorHand[] hands;
    public FittedOutfit[] outfits;
}

[Serializable]
public sealed class FittedOutfit
{
    public FittedLayer[] layers;
}

public sealed class Wardrobe : IDisposable
{
    private readonly Func<string,Stream> resource;
    private readonly Dictionary<string,Material> materials = new();
    private readonly Shader shader;
    private readonly bool titleLighting;
    private readonly JsonSerializerOptions json = new() { IncludeFields = true };
    public FittedActor Actor { get; }
    public FittedOutfit[][] Layouts { get; }
    public DraftWardrobe Draft { get; }
    public CurrentFits Fits { get; }

    public Wardrobe(string actor, Func<string,Stream> resource) : this(actor, resource, null)
    {
    }

    internal Wardrobe(string actor, Func<string,Stream> resource, Shader titleShader)
    {
        this.resource = resource;
        titleLighting = titleShader;
        shader = titleLighting ? titleShader : Shader.Find("Standard") ?? Shader.Find("Unlit/Texture");
        if (shader == null)
            throw new InvalidDataException("Missing garment shader");
        Actor = Read<FittedActor>(actor + ".json");
        Layouts = new[] { Actor.outfits, Read<FittedActor>(actor+".workboots.json").outfits,
            Read<FittedActor>(actor+".fleece.json").outfits, Read<FittedActor>(actor+".combined.json").outfits };
        foreach (var layout in Layouts)
            if (layout.Length != Actor.outfits.Length) throw new InvalidDataException("Variant outfits");
        if (FitResources.OptionEnabled("TLDVR_FULLBODY_GARDEROBE"))
            Draft = new DraftWardrobe(actor, Read<FittedCatalogue>(actor+".draft.json"));
        if (!string.IsNullOrEmpty(FitResources.Index))
        {
            using var jsonFile = resource(actor + ".fb152.json");
            Fits = new CurrentFits(JsonSerializer.Deserialize<CurrentFitCatalog>(jsonFile, json));
        }
        if (Actor.actor != actor || Actor.outfits.Length != 32 || Actor.hands.Length != 2)
            throw new InvalidDataException("Unexpected garment archive " + actor);
    }

    private T Read<T>(string id)
    {
        using var input = resource(id);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<T>(gzip, json) ?? throw new InvalidDataException(id);
    }

    public Surface ReadSkin(string id)
    {
        if (!id.EndsWith(".fbmesh",StringComparison.Ordinal)) return Read<Surface>(id);
        using var input = resource(id);
        return FitMesh.Read(input);
    }

    private Texture2D ReadPhotoTexture(Stream input, string id)
    {
        var target = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try {
            using var data = new MemoryStream();
            input.CopyTo(data);
            if (!ImageConversion.LoadImage(target, data.ToArray(), true)) throw new InvalidDataException(id);
            return target;
        } catch {
            UObject.Destroy(target);
            throw;
        }
    }

    private Material CreateMaterial(Texture2D texture)
    {
        var material = new Material(shader) { mainTexture = texture };
        if (titleLighting)
            material.SetFloat("_Kind", 23); // Same scene-independent light as the hub hands.
        else if (material.HasProperty("_Glossiness"))
            material.SetFloat("_Glossiness", .17f);
        return material;
    }

    public Material MaterialFor(string id)
    {
        if (materials.TryGetValue(id, out var material)) return material;
        using var input = resource(id);
        if (id.EndsWith(".fbpng",StringComparison.Ordinal))
        {
            var photo = ReadPhotoTexture(input, id);
            var fitted = CreateMaterial(photo);
            materials.Add(id, fitted);
            return fitted;
        }
        // Built-in textures contain raw pixels. Draft textures compress the same pixel payload.
        bool compressed = input.ReadByte() == 0x1f && input.ReadByte() == 0x8b;
        input.Position = 0;
        using var reader = new BinaryReader(compressed ? new GZipStream(input,CompressionMode.Decompress,true) : input);
        int width = reader.ReadInt32(), height = reader.ReadInt32();
        int bytes = checked(width * height * 4);
        if (width < 1 || width > 2048 || height < 1 || height > 2048)
            throw new InvalidDataException(id);
        var pixels = reader.ReadBytes(bytes);
        if (pixels.Length != bytes)
            throw new EndOfStreamException(id);
        var texture = new Texture2D(width,height,TextureFormat.RGBA32,false);
        try {
            texture.LoadRawTextureData(pixels);
            texture.Apply(false,true);
            material = CreateMaterial(texture);
            materials.Add(id,material);
            return material;
        } catch {
            UObject.Destroy(texture);
            if (material != null) UObject.Destroy(material);
            throw;
        }
    }

    public void KeepCurrentMaterials(HashSet<string> active)
    {
        if (Draft == null) return;
        foreach (var name in new List<string>(materials.Keys)) {
            if (active.Contains(name)) continue;
            var material = materials[name];
            UObject.Destroy(material.mainTexture);
            UObject.Destroy(material);
            materials.Remove(name);
        }
    }

    public void Dispose()
    {
        foreach (var material in materials.Values) {
            UObject.Destroy(material.mainTexture);
            UObject.Destroy(material);
        }
        materials.Clear();
    }
}
