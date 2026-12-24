using UnityEngine;
using Rgb = System.Numerics.Vector3;

namespace TLDVR.FullBodyTrial;

internal static class WristSkin
{
    private const int Width = 512, Height = 192;
    private const int ClothWidth = 256, ClothHeight = 96;

    internal readonly record struct Edge(Vector2 A, Vector2 B, Vector2 Interior, float Projection, float Altitude, int Section);

    internal sealed class Atlas
    {
        private readonly Color32[] pixels;
        private readonly int size;

        internal Atlas(Color32[] pixels, int size)
        {
            this.pixels = pixels;
            this.size = size;
        }

        private Rgb Pixel(int x, int y)
        {
            var c = pixels[y * size + x];
            const float scale = 1f / 255f;
            return new Rgb(c.r * scale, c.g * scale, c.b * scale);
        }

        internal Rgb Sample(float u, float v)
        {
            float x = Math.Clamp(u * size - .5f, 0f, size - 1f);
            float y = Math.Clamp(v * size - .5f, 0f, size - 1f);
            int x0 = (int)x, x1 = Math.Min(x0 + 1, size - 1);
            int y0 = (int)y, y1 = Math.Min(y0 + 1, size - 1);
            return Rgb.Lerp(Rgb.Lerp(Pixel(x0, y0), Pixel(x1, y0), x - x0),
                Rgb.Lerp(Pixel(x0, y1), Pixel(x1, y1), x - x0), y - y0);
        }
    }

    internal sealed class AtlasReads
    {
        private readonly Dictionary<(int, int), Atlas> reads = new();

        internal Atlas Get(Texture source, int maxSize = 1024)
        {
            if (source == null) throw new InvalidOperationException("Missing wrist skin atlas");
            var key = (source.GetInstanceID(), maxSize);
            if (!reads.TryGetValue(key, out var pixels))
            {
                if (reads.Count >= 4) reads.Clear();
                reads.Add(key, pixels = Read(source, maxSize));
            }
            return pixels;
        }

    }

    internal static Material Make(AtlasReads reads, Material arm, Material hand, Edge[] armEdge,
        Edge[] handEdge, float[] armDistance, float[] handDistance, float length, float circumference, bool nativeSkin, bool astrid, Material[] cuffMaterials)
    {
        // Map the boundary colors exactly. Inside the join, find the detail
        // in actual 2D skin samples from the neighbouring source triangles.
        bool clothCuff = cuffMaterials != null;
        int width = clothCuff ? ClothWidth : Width;
        int height = clothCuff ? ClothHeight : Height;
        int columns = width - 1;
        int smooth = clothCuff ? 10 : 20;
        var a = reads.Get(arm.mainTexture);
        Atlas[] cuffAtlases = null;
        if (clothCuff)
        {
            cuffAtlases = new Atlas[cuffMaterials.Length];
            foreach (int section in handEdge.Select(edge => edge.Section).Distinct())
            {
                var texture = cuffMaterials[section]?.mainTexture;
                if (texture != null) cuffAtlases[section] = reads.Get(texture, 256);
            }
        }
        var b = clothCuff ? cuffAtlases.FirstOrDefault(atlas => atlas != null) ?? a : reads.Get(hand.mainTexture);
        var from = Row(a, armEdge, armDistance, 0f, columns);
        var to = Row(b, handEdge, handDistance, 0f, columns, cuffAtlases);
        var fromTone = Smooth(from, smooth);
        var toTone = clothCuff ? null : Smooth(to, smooth);
        var patchCentre = astrid ? new Vector2(1784f, 1763f) / 2048f : new Vector2(1412f, 384f) / 2048f;
        float radius = Mathf.Clamp(circumference / (2f * Mathf.PI), .017f, .032f);
        var chartPixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float t = (float)y / (height - 1);
            // The outside of a thick glove is fabric from the cuff onward.
            // Fade skin only over the first few millimetres, under the cuff.
            float towardHand = Mathf.SmoothStep(0f, 1f,
                clothCuff ? Mathf.Clamp01(t * length / .009f) : t);
            float armTravel = length * t;
            float handTravel = length * (1f - t);
            float fromBoundary = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(armTravel / .010f));
            float toBoundary = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(handTravel / .010f));
            var handDetail = Row(b, handEdge, handDistance, handTravel, columns, cuffAtlases);
            if (clothCuff && towardHand >= 1f)
            {
                for (int x = 0; x < columns; x++)
                {
                    var sample = Rgb.Lerp(to[x], handDetail[x], toBoundary);
                    chartPixels[y * width + x] = new Color(sample.X, sample.Y, sample.Z, 1f);
                }
                chartPixels[y * width + columns] = chartPixels[y * width];
                continue;
            }
            var armDetail = Row(a, armEdge, armDistance, armTravel, columns);
            var armLocalTone = Smooth(armDetail, smooth);
            var handLocalTone = clothCuff ? null : Smooth(handDetail, smooth);
            for (int x = 0; x < columns; x++)
            {
                var armSkin = fromTone[x] + Rgb.Lerp(from[x] - fromTone[x], armDetail[x] - armLocalTone[x], fromBoundary);
                var fromColor = Rgb.Lerp(armSkin, fromTone[x], .68f * fromBoundary);
                var toColor = Rgb.Lerp(to[x], handDetail[x], toBoundary);
                if (!clothCuff)
                {
                    var handSkin = toTone[x] + Rgb.Lerp(to[x] - toTone[x], handDetail[x] - handLocalTone[x], toBoundary);
                    toColor = Rgb.Lerp(handSkin, toTone[x], .68f * toBoundary);
                }
                var color = Rgb.Lerp(fromColor, toColor, towardHand);
                if (nativeSkin)
                {
                    float angle = 2f * Mathf.PI * x / columns;
                    float u = patchCentre.x + Mathf.Cos(angle) * radius * 1.05f;
                    float v = patchCentre.y + .56f * Mathf.Sin(angle) * radius + (t-.5f) * .041f;
                    const float offset = .006f;
                    Rgb broad = (b.Sample(u-offset, v) + b.Sample(u+offset, v)
                        + b.Sample(u, v-offset) + b.Sample(u, v+offset)) * .25f;
                    color += (b.Sample(u,v) - broad) * (1.45f * fromBoundary * toBoundary);
                }
                color = Rgb.Clamp(color, Rgb.Zero, Rgb.One);
                chartPixels[y * width + x] = new Color(color.X, color.Y, color.Z, 1f);
            }
            chartPixels[y * width + columns] = chartPixels[y * width];
        }
        var patch = new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            name = "Full Body sampled wrist skin",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        try
        {
            patch.SetPixels(chartPixels);
            patch.Apply(true, true);
            var material = new Material(arm) { name = "Full Body wrist skin", mainTexture = patch };
            if (clothCuff && material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", .06f);
            return material;
        }
        catch
        {
            UnityEngine.Object.Destroy(patch);
            throw;
        }
    }

    internal static Vector2 Chart(float around, float along, bool clothCuff)
    {
        int width = clothCuff ? ClothWidth : Width;
        int height = clothCuff ? ClothHeight : Height;
        return new((.5f + around * (width - 1)) / width, (.5f + along * (height - 1)) / height);
    }

    internal static float Span(Vector3[] arm, Vector3[] hand)
    {
        var a = arm.Aggregate(Vector3.zero, (sum, point) => sum + point) / arm.Length;
        var b = hand.Aggregate(Vector3.zero, (sum, point) => sum + point) / hand.Length;
        return Mathf.Clamp(Vector3.Distance(a, b), .020f, .145f);
    }

    // Resolve each ring edge against the kept triangle that owns both of its
    // corners, including duplicated UV seam vertices at the same position.
    internal static Edge[] Rim(WristSurface surface, WristSurface.Cut cut, int[] ring, int section = 0)
    {
        (int, int, int) Key(Vector3 p) =>
            (Mathf.RoundToInt(p.x * 100000f), Mathf.RoundToInt(p.y * 100000f), Mathf.RoundToInt(p.z * 100000f));
        var index = new Dictionary<(int, int, int), int>();
        var points = cut.Vertices.Select(v => v.Read(surface.Positions)).ToArray();
        var uv = cut.Vertices.Select(v => v.Read(surface.UV)).ToArray();
        var edges = new Edge[ring.Length];
        for (int i = 0; i < ring.Length; i++)
        {
            index.Add(Key(points[ring[i]]), i);
            int next = (i + 1) % ring.Length;
            edges[i] = new Edge(uv[ring[i]], uv[ring[next]], Vector2.zero, 0f, 0f, Math.Max(0, section));
        }
        var vertexRing = Array.ConvertAll(points, p => index.TryGetValue(Key(p), out int i) ? i : -1);
        for (int source = 0; source < cut.Faces.Length; source++)
        {
            if (section >= 0 && source != section) continue;
            var triangles = cut.Faces[source];
            for (int i = 0; i < triangles.Count; i += 3)
            {
                for (int side = 0; side < 3; side++)
                {
                    int a = triangles[i + side], b = triangles[i + (side + 1) % 3], c = triangles[i + (side + 2) % 3];
                    int k = vertexRing[a], j = vertexRing[b];
                    if (k < 0 || j < 0 || k == j) continue;
                    if ((j + 1) % ring.Length == k) (a, b, k, j) = (b, a, j, k);
                    if ((k + 1) % ring.Length != j) continue;
                    var axis = points[b] - points[a];
                    if (axis.sqrMagnitude < 1e-12f) continue;
                    var inside = points[c] - points[a];
                    float projection = Vector3.Dot(inside, axis) / axis.sqrMagnitude;
                    float altitude = (inside - axis * projection).magnitude;
                    if (altitude <= edges[k].Altitude) continue;
                    edges[k] = new Edge(uv[a], uv[b], uv[c], projection, altitude, source);
                }
            }
        }
        return edges;
    }

    private static Rgb[] Smooth(Rgb[] values, int radius)
    {
        int columns = values.Length;
        var box = new Rgb[columns];
        var result = new Rgb[columns];
        int span = radius + 1;
        Rgb total = Rgb.Zero;
        for (int i = 0; i < span; i++) total += values[i];
        for (int i = 0; i < columns; i++)
        {
            box[i] = total / span;
            total += values[(i+span) % columns] - values[i];
        }
        total = Rgb.Zero;
        for (int i = -radius; i <= 0; i++) total += box[(i+columns) % columns];
        for (int i = 0; i < columns; i++)
        {
            result[i] = total / span;
            total += box[(i+1) % columns] - box[(i-radius+columns) % columns];
        }
        return result;
    }

    private static Rgb[] Row(Atlas texture, Edge[] edges, float[] distance, float metres, int columns, Atlas[] cuffAtlases = null)
    {
        var samples = new Rgb[columns];
        int segment = 0;
        for (int x = 0; x < columns; x++)
        {
            float around = (float)x / columns;
            while (segment + 1 < edges.Length && distance[segment + 1] <= around) segment++;
            float span = distance[segment + 1] - distance[segment];
            float along = span > .000001f ? (around - distance[segment]) / span : 0f;
            var edge = edges[segment];
            // The mirrored sample stays inside the real source triangle.
            // Retain the longitudinal detail instead of extruding one texel.
            float travel = edge.Altitude * .62f;
            float phase = travel > .00001f ? metres % (2f * travel) : 0f;
            float inside = travel > .00001f ? Math.Min(phase, 2f * travel - phase) / edge.Altitude : 0f;
            float onEdge = Math.Clamp((along - inside * edge.Projection) / (1f - inside), 0f, 1f);
            float u = (edge.A.x + (edge.B.x - edge.A.x) * onEdge) * (1f - inside) + edge.Interior.x * inside;
            float v = (edge.A.y + (edge.B.y - edge.A.y) * onEdge) * (1f - inside) + edge.Interior.y * inside;
            samples[x] = (cuffAtlases?[edge.Section] ?? texture).Sample(u, v);
        }
        return samples;
    }

    private static Atlas Read(Texture source, int maxSize)
    {
        int size = Math.Min(maxSize, Math.Min(source.width, source.height));
        var saved = RenderTexture.active;
        var render = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D pixels = null;
        try
        {
            Graphics.Blit(source, render);
            RenderTexture.active = render;
            pixels = new Texture2D(size, size, TextureFormat.RGBA32, true);
            pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
            var mapped = pixels.GetPixels32();
            var copy = mapped.AsSpan().ToArray();
            GC.KeepAlive(mapped);
            return new Atlas(copy, size);
        }
        finally
        {
            RenderTexture.active = saved;
            RenderTexture.ReleaseTemporary(render);
            if (pixels != null) UnityEngine.Object.Destroy(pixels);
        }
    }
}
