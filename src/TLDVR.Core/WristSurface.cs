using UnityEngine;

namespace TLDVR.FullBodyTrial;

// A cut edge retains the original topology, skinning and deformation channels.
internal sealed class WristSurface
{
    internal readonly record struct Sample(int A, int B, float T)
    {
        internal Vector3 Read(ReadOnlySpan<Vector3> values) => Vector3.LerpUnclamped(values[A], values[B], T);
        internal Vector2 Read(Vector2[] values) => Vector2.LerpUnclamped(values[A], values[B], T);
        internal Vector4 Read(Vector4[] values) => Vector4.LerpUnclamped(values[A], values[B], T);
    }

    internal readonly Vector3[] Positions, Normals;
    internal readonly Vector4[] Tangents;
    internal readonly Vector2[] UV;
    internal readonly BoneWeight[] Weights;
    internal readonly Material[] Materials;
    internal readonly int[][] Triangles;
    internal readonly Mesh Mesh;

    internal sealed class Cut
    {
        internal readonly List<Sample> Vertices;
        internal readonly List<int>[] Faces;
        internal readonly int[][] Rings;
        internal Cut(List<Sample> vertices, List<int>[] faces, int[][] rings)
        {
            Vertices = vertices;
            Faces = faces;
            Rings = rings;
        }
    }

    internal WristSurface(Renderer renderer, Mesh mesh, int openSubmesh = -1, int[] openTriangles = null,
        int standaloneLining = -1, int anatomySubmesh = -1, int[] anatomyTriangles = null)
    {
        Mesh = mesh;
        Positions = mesh.vertices.AsSpan().ToArray();
        Normals = mesh.normals.AsSpan().ToArray();
        Tangents = mesh.tangents.AsSpan().ToArray();
        UV = mesh.uv.AsSpan().ToArray();
        Weights = mesh.boneWeights.AsSpan().ToArray();
        var materials = renderer.sharedMaterials.ToArray();
        Materials = standaloneLining >= 0 ? materials.Take(standaloneLining).ToArray() : materials;
        int sections = standaloneLining >= 0 ? standaloneLining : mesh.subMeshCount;
        Triangles = Enumerable.Range(0, sections).Select(s => s == openSubmesh ? openTriangles
            : s == anatomySubmesh && anatomyTriangles != null ? anatomyTriangles : mesh.GetTriangles(s).AsSpan().ToArray()).ToArray();
        if (Normals.Length != Positions.Length || UV.Length != Positions.Length || Materials.Length < Triangles.Length)
            throw new InvalidOperationException("Unexpected wrist vertex layout");
    }

    internal Cut Whole() => new(Enumerable.Range(0, Positions.Length).Select(i => new Sample(i, i, 0f)).ToList(),
        Triangles.Select(t => t.ToList()).ToArray(), Array.Empty<int[]>());

    internal Cut Slice(params Func<Vector3, float>[] planes) => Slice(-1, planes);

    internal Cut Slice(int section, params Func<Vector3, float>[] planes)
    {
        var vertices = Enumerable.Range(0, Positions.Length).Select(i => new Sample(i, i, 0f)).ToList();
        var faces = Triangles.Select(_ => new List<int>()).ToArray();
        var rings = new int[planes.Length][];
        var distances = planes.Select(plane => Array.ConvertAll(Positions, p => plane(p))).ToArray();
        var crossings = planes.Select(_ => new Dictionary<(int, int), int>()).ToArray();
        var segments = planes.Select(_ => new List<(int, int)>()).ToArray();
        var eligible = new bool[planes.Length];
        var source = new int[3];
        var polygon = new int[4];
        var edgeVertices = new int[2];
        for (int s = 0; s < Triangles.Length; s++)
        {
            var input = Triangles[s];
            if (section >= 0 && s != section)
            {
                faces[s].AddRange(input);
                continue;
            }
            for (int i = 0; i + 2 < input.Length; i += 3)
            {
                Array.Copy(input, i, source, 0, 3);
                var normal = Vector3.Cross(Positions[source[1]] - Positions[source[0]],
                    Positions[source[2]] - Positions[source[0]]);
                if (normal.sqrMagnitude < 1e-14f) continue;
                // A wrist cut can intersect at most one arm of these source meshes.
                // The guarded planes return positive distance elsewhere on the model.
                int side = -1;
                for (int j = 0; j < planes.Length; j++)
                    if (distances[j][source[0]] < 0f || distances[j][source[1]] < 0f || distances[j][source[2]] < 0f)
                        side = j;
                if (side < 0)
                {
                    faces[s].AddRange(source);
                    continue;
                }
                eligible[side] = true;
                int count = 0, crossCount = 0;
                var values = distances[side];
                for (int k = 0; k < 3; k++)
                {
                    int a = source[k], b = source[(k + 1) % 3];
                    bool kept = values[a] >= 0f;
                    if (kept) polygon[count++] = a;
                    if (kept == (values[b] >= 0f)) continue;
                    var edge = (Math.Min(a, b), Math.Max(a, b));
                    if (!crossings[side].TryGetValue(edge, out int index))
                    {
                        index = vertices.Count;
                        vertices.Add(new Sample(a, b, values[a] / (values[a] - values[b])));
                        crossings[side].Add(edge, index);
                    }
                    polygon[count++] = index;
                    edgeVertices[crossCount++] = index;
                }
                if (crossCount == 2) segments[side].Add((edgeVertices[0], edgeVertices[1]));
                for (int k = 1; k + 1 < count; k++)
                {
                    faces[s].Add(polygon[0]);
                    faces[s].Add(polygon[k]);
                    faces[s].Add(polygon[k + 1]);
                }
            }
        }
        for (int i = 0; i < rings.Length; i++)
        {
            if (!eligible[i]) return null;
            rings[i] = OuterRing(vertices, segments[i]);
            if (rings[i] == null) return null;
        }
        return new Cut(vertices, faces, rings);
    }


    private int[] OuterRing(List<Sample> vertices, List<(int, int)> segments)
    {
        var map = new Dictionary<(int, int, int), int>();
        var neighbours = new Dictionary<int, HashSet<int>>();
        int Weld(int i)
        {
            var v = vertices[i].Read(Positions);
            var key = (Mathf.RoundToInt(v.x * 100000f), Mathf.RoundToInt(v.y * 100000f), Mathf.RoundToInt(v.z * 100000f));
            if (!map.TryGetValue(key, out int canonical)) map[key] = canonical = i;
            return canonical;
        }
        void Connect(int a, int b)
        {
            if (!neighbours.TryGetValue(a, out var contacts)) neighbours[a] = contacts = new HashSet<int>();
            contacts.Add(b);
        }
        foreach (var (u, v) in segments)
        {
            int a = Weld(u), b = Weld(v);
            if (a == b) continue;
            Connect(a, b);
            Connect(b, a);
        }
        var visited = new HashSet<int>();
        int[] best = null;
        float length = 0f;
        foreach (int start in neighbours.Keys)
        {
            if (visited.Contains(start)) continue;
            var loop = new List<int>();
            int last = -1, next = start;
            float perimeter = 0f;
            bool closed = false;
            while (visited.Add(next))
            {
                loop.Add(next);
                var links = neighbours[next];
                if (links.Count != 2) break;
                int following = links.First(v => v != last);
                perimeter += Vector3.Distance(vertices[next].Read(Positions), vertices[following].Read(Positions));
                last = next;
                next = following;
                if (next == start) { closed = true; break; }
            }
            if (!closed || loop.Count < 6 || perimeter <= length) continue;
            length = perimeter;
            best = loop.ToArray();
        }
        return best;
    }

    internal BoneWeight Skin(Sample sample)
    {
        var a = Weights[sample.A];
        if (sample.A == sample.B) return a;
        var weights = new Dictionary<int, float>();
        void Add(int bone, float value)
        {
            if (value <= 0f) return;
            weights.TryGetValue(bone, out float old);
            weights[bone] = old + value;
        }
        void Collect(BoneWeight row, float amount)
        {
            Add(row.boneIndex0, row.weight0 * amount);
            Add(row.boneIndex1, row.weight1 * amount);
            Add(row.boneIndex2, row.weight2 * amount);
            Add(row.boneIndex3, row.weight3 * amount);
        }
        Collect(a, 1f - sample.T);
        Collect(Weights[sample.B], sample.T);
        var top = weights.OrderByDescending(item => item.Value).Take(4).ToArray();
        float sum = top.Sum(item => item.Value);
        int Id(int i) => i < top.Length ? top[i].Key : 0;
        float Weight(int i) => i < top.Length ? top[i].Value / sum : 0f;
        return new BoneWeight { boneIndex0 = Id(0), boneIndex1 = Id(1), boneIndex2 = Id(2), boneIndex3 = Id(3),
            weight0 = Weight(0), weight1 = Weight(1), weight2 = Weight(2), weight3 = Weight(3) };
    }
}
