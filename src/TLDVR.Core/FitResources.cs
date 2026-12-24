using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TLDVR.FullBodyTrial;

public sealed class FitResourceRecord
{
    public string path, sha;
}

public sealed class CurrentFitProfile
{
    public string[] worn;
    public FittedLayer[] layers;
}

public sealed class CurrentFitCatalog
{
    public Dictionary<string, CurrentFitProfile> profiles;
}

internal sealed class FitResources
{
    private const string EnvironmentKey = "TLDVR_FB152_INDEX";
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
    private readonly Dictionary<string, FitResourceRecord> resources;
    private readonly string directory;
    private static readonly Lazy<string> InstalledIndex = new(FindInstalledIndex);
    internal static string Index => Environment.GetEnvironmentVariable(EnvironmentKey) ?? InstalledIndex.Value;

    internal static bool OptionEnabled(string key) => Environment.GetEnvironmentVariable(key) is string value
        ? value == "1" : InstalledIndex.Value != null;

    internal static string LayoutFile => Environment.GetEnvironmentVariable("TLDVR_FULLBODY_LAYOUT")
        ?? (InstalledIndex.Value == null ? null : InstalledLayoutFile());

    private static string InstalledLayoutFile() => Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory,
        "TLDVR", "FullBody", "Holsterpositionen.json");

    private static string FindInstalledIndex()
    {
        // Use the mod's own package first. MelonLoader can also load the Core from memory.
        static string FindIn(string mods)
        {
            if (string.IsNullOrEmpty(mods)) return null;
            var file = Path.Combine(mods, "TLDVR.FullBody", "Resources.json");
            return File.Exists(file) ? file : null;
        }
        var location = typeof(FitResources).Assembly.Location;
        return FindIn(Path.GetDirectoryName(location)) ?? FindIn(MelonMods());
    }

    private static string MelonMods() => MelonLoader.Utils.MelonEnvironment.ModsDirectory;
    private static readonly Lazy<FitResources> Instance = new(() =>
    {
        string file = Index;
        if (string.IsNullOrEmpty(file)) return null;
        file = Path.GetFullPath(file);
        using var stream = File.OpenRead(file);
        return new FitResources(JsonSerializer.Deserialize<Dictionary<string, FitResourceRecord>>(stream, Options), Path.GetDirectoryName(file));
    });

    private FitResources(Dictionary<string, FitResourceRecord> resources, string directory)
    {
        this.resources = resources ?? throw new InvalidDataException("FB152 index");
        this.directory = directory;
    }

    public static Stream Open(string id)
    {
        var index = Instance.Value;
        if (index?.resources.TryGetValue(id, out var record) != true) return null;
        byte[] data = File.ReadAllBytes(Path.GetFullPath(record.path, index.directory));
        if (!Convert.ToHexString(SHA256.HashData(data)).Equals(record.sha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Changed FB152 resource " + id);
        return new MemoryStream(data, writable: false);
    }
}

public sealed class CurrentFitSelection
{
    public string Name;
    public FittedLayer[] Layers;
    public HashSet<string> Replaced;
    public HashSet<string> Headwear;
}

public sealed class CurrentFits
{
    private static readonly string[][] Regions = {
        new[] { "Chest", "Head", "Accessory" }, new[] { "Legs", "Feet" }, new[] { "Hands" },
    };
    private readonly Dictionary<string, (string Name, CurrentFitProfile Profile)> profiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CurrentFitSelection> regional = new(StringComparer.Ordinal);
    private readonly CurrentFitProfile winterVest;
    private const string Vest = "GEAR_BallisticVest";
    private const string Coat = "GEAR_BasicWinterCoat";

    public CurrentFits(CurrentFitCatalog source)
    {
        if (source?.profiles?.Count != 123)
            throw new InvalidDataException("FB152: signed wardrobe profiles missing");
        foreach (var fit in source.profiles)
        {
            profiles.Add(string.Join("|", fit.Value.worn), (fit.Key, fit.Value));
            for (int i = 0; i < Regions.Length; i++)
            {
                var tags = fit.Value.worn.Where(p => Regions[i].Contains(p.Split('@')[1])).ToArray();
                if (tags.Length == 0) continue;
                var gears = new HashSet<string>(tags.Select(t => t.Split('@')[0]), StringComparer.Ordinal);
                regional.TryAdd(string.Join("|", tags), new CurrentFitSelection
                {
                    Name = fit.Key, Replaced = gears,
                    Layers = fit.Value.layers.Where(p => gears.Contains(p.gear)).ToArray(),
                });
            }
        }
        winterVest = source.profiles["W001"];
    }

    internal CurrentFitSelection Select(List<NativeWear> worn)
    {
        string[] names = worn.Select(p => p.Gear + "@" + p.Region + "@" + p.Layer)
                             .Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        if (profiles.TryGetValue(string.Join("|", names), out var full))
            return new CurrentFitSelection { Name = full.Name, Layers = full.Profile.layers,
                Replaced = new HashSet<string>(full.Profile.worn.Select(s => s.Split('@')[0]), StringComparer.Ordinal),
                Headwear = HiddenFromEyes(worn) };

        var use = new List<CurrentFitSelection>();
        foreach (var group in Regions)
        {
            var context = names.Where(p => group.Contains(p.Split('@')[1]));
            if (regional.TryGetValue(string.Join("|", context), out var regionalFit)) use.Add(regionalFit);
        }
        // The approved W001 vest takes priority wherever the green coat is worn.
        if (worn.Any(p => p.Gear == Vest) && worn.Any(p => p.Gear == Coat))
        {
            if (!use.Any(fit => fit.Replaced.Contains(Vest)))
                use.Add(new CurrentFitSelection { Name = "W001-Weste",
                    Replaced = new HashSet<string> { Vest },
                    Layers = winterVest.layers.Where(p => p.gear == Vest).ToArray() });
        }
        if (use.Count == 0) return null;
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        var layers = new List<FittedLayer>();
        foreach (var choice in use)
        {
            replaced.UnionWith(choice.Replaced);
            layers.AddRange(choice.Layers);
        }
        return new CurrentFitSelection {
            Name = string.Join("+", use.Select(p => p.Name)),
            Replaced = replaced,
            Layers = layers.ToArray(),
            Headwear = HiddenFromEyes(worn),
        };
    }

    private static HashSet<string> HiddenFromEyes(List<NativeWear> worn)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var garment in worn)
        {
            if (garment.Gear == "GEAR_EarMuffs"
                || (garment.Region == "Head" && garment.Gear != "GEAR_WoolWrap"
                    && !garment.Gear.EndsWith("Scarf", StringComparison.Ordinal)))
                result.Add(garment.Gear);
        }
        return result;
    }
}

internal static class FitMesh
{
    public static Surface Read(Stream stream)
    {
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new BinaryReader(gzip);
        int version = reader.ReadInt32();
        int vertices = reader.ReadInt32();
        int indices = reader.ReadInt32();
        if (version != 15201 || vertices <= 0 || vertices >= 65000 || indices <= 0 || indices % 3 != 0 || indices > 450000)
            throw new InvalidDataException("FB152: mesh header");
        var mesh = new Surface { fittedCurrent = true, v = new float[vertices * 3], normals = new float[vertices * 3], uv = new float[vertices * 2],
                                 ids = new int[vertices * 4], weights = new float[vertices * 4], tri = new int[indices] };
        for (int i = 0; i < mesh.v.Length; i++) mesh.v[i] = reader.ReadInt16() / 10500f;
        for (int i = 0; i < mesh.normals.Length; i++) mesh.normals[i] = reader.ReadSByte() / 127f;
        for (int i = 0; i < mesh.uv.Length; i++) mesh.uv[i] = reader.ReadInt32() / 65535f;
        for (int i = 0; i < mesh.ids.Length; i++) mesh.ids[i] = reader.ReadByte();
        for (int i = 0; i < mesh.weights.Length; i++) mesh.weights[i] = reader.ReadByte() / 255f;
        for (int i = 0; i < mesh.tri.Length; i++)
        {
            int vertex = reader.ReadInt32();
            if ((uint)vertex >= vertices) throw new InvalidDataException("FB152: bad triangle");
            mesh.tri[i] = vertex;
        }
        if (gzip.ReadByte() != -1) throw new InvalidDataException("FB152: trailing geometry");
        return mesh;
    }
}

