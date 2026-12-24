using UnityEngine;

namespace TLDVR.FullBodyTrial;

internal static class FirstPersonNeck
{
    // UV seams can split an edge in the render mesh. Identify the cut by
    // position but retain the existing vertex indices and their skin weights.
    internal static int[] Close(Vector3[] vertices, int[] triangles, Vector3 neck)
    {
        var indexByPosition = new Dictionary<(int, int, int), int>();
        var welded = new int[vertices.Length];
        Array.Fill(welded, -1);
        for (int i = 0; i < vertices.Length; i++)
        {
            var delta = vertices[i] - neck;
            if (Mathf.Abs(delta.x) > .15f || Mathf.Abs(delta.z) > .14f ||
                delta.y < -.115f || delta.y > .055f)
                continue;

            var p = vertices[i] * 100000f;
            var key = (Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z));
            if (indexByPosition.TryAdd(key, i))
                welded[i] = i;
            else
                welded[i] = indexByPosition[key];
        }

        var edgeUses = new Dictionary<(int, int), int>();
        void CountEdge(int from, int to)
        {
            int a = welded[from], b = welded[to];
            if (a < 0 || b < 0 || a == b) return;
            var edge = a < b ? (a, b) : (b, a);
            edgeUses.TryGetValue(edge, out int count);
            edgeUses[edge] = count + 1;
        }

        for (int i = 0; i < triangles.Length; i += 3)
        {
            CountEdge(triangles[i], triangles[i + 1]);
            CountEdge(triangles[i + 1], triangles[i + 2]);
            CountEdge(triangles[i + 2], triangles[i]);
        }

        var neighbors = new Dictionary<int, List<int>>();
        void Link(int from, int to)
        {
            if (!neighbors.TryGetValue(from, out var adjacent))
                neighbors[from] = adjacent = new List<int>(2);
            adjacent.Add(to);
        }

        foreach (var (edge, count) in edgeUses)
        {
            if (count != 1) continue;
            Link(edge.Item1, edge.Item2);
            Link(edge.Item2, edge.Item1);
        }

        var visited = new HashSet<int>();
        List<int> neckRing = null;
        foreach (int start in neighbors.Keys)
        {
            var ring = new List<int>();
            int previous = -1;
            int current = start;
            while (visited.Add(current))
            {
                ring.Add(current);
                var adjacent = neighbors[current];
                if (adjacent.Count != 2) break;
                int next = adjacent[0] == previous ? adjacent[1] : adjacent[0];
                previous = current;
                current = next;
            }

            if (current != start || ring.Count < 3 || previous < 0 ||
                !Contains(ring, vertices, neck))
                continue;

            // Ambiguous clippings around a covered collar are left alone.
            if (neckRing != null) return triangles;
            neckRing = ring;
        }

        if (neckRing == null) return triangles;
        float area = 0f;
        for (int i = 1; i < neckRing.Count - 1; i++)
            area += Cross(vertices[neckRing[0]], vertices[neckRing[i]], vertices[neckRing[i + 1]]);
        if (Mathf.Abs(area) < .004f || Mathf.Abs(area) > .080f) return triangles;
        if (area > 0) neckRing.Reverse(); // Outward normal toward +Y in XZ.
        return Triangulate(triangles, neckRing, vertices);
    }

    private static bool Contains(List<int> ring, Vector3[] vertices, Vector3 point)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = vertices[ring[i]];
            var b = vertices[ring[j]];
            if ((a.z > point.z) != (b.z > point.z) &&
                point.x < a.x + (b.x - a.x) * (point.z - a.z) / (b.z - a.z))
                inside = !inside;
        }
        return inside;
    }

    private static float Cross(Vector3 a, Vector3 b, Vector3 c) =>
        (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

    private static int[] Triangulate(int[] triangles, List<int> ring, Vector3[] vertices)
    {
        const float epsilon = 1e-8f;
        var result = new List<int>(triangles.Length + (ring.Count - 2) * 3);
        result.AddRange(triangles);
        while (ring.Count > 3)
        {
            bool clipped = false;
            for (int i = 0; i < ring.Count; i++)
            {
                int a = ring[(i + ring.Count - 1) % ring.Count];
                int b = ring[i];
                int c = ring[(i + 1) % ring.Count];
                if (Cross(vertices[a], vertices[b], vertices[c]) >= -epsilon) continue;
                if (ring.Exists(p => p != a && p != b && p != c &&
                    Cross(vertices[a], vertices[b], vertices[p]) <= epsilon &&
                    Cross(vertices[b], vertices[c], vertices[p]) <= epsilon &&
                    Cross(vertices[c], vertices[a], vertices[p]) <= epsilon))
                    continue;

                result.Add(a);
                result.Add(b);
                result.Add(c);
                ring.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) return triangles;
        }

        if (Cross(vertices[ring[0]], vertices[ring[1]], vertices[ring[2]]) >= -epsilon)
            return triangles;
        result.AddRange(ring);
        return result.ToArray();
    }

    internal static int[] SetCapUv(Mesh mesh, int[] triangles, int originalCount,
        Vector3[] vertices, Vector2[] uv, BoneWeight[] weights, Vector3 neck)
    {
        var rim = triangles.Skip(originalCount).Distinct().ToArray();
        if (rim.Length == 0) return triangles;

        // The lateral and rear rim cross different islands on the body atlas.
        // Use the center of the existing front neck's skin as the graft's UV.
        int front = rim[0];
        foreach (int i in rim)
        {
            if (vertices[i].z - 2f * Mathf.Abs(vertices[i].x - neck.x) >
                vertices[front].z - 2f * Mathf.Abs(vertices[front].x - neck.x))
                front = i;
        }

        int oldSize = vertices.Length;
        int size = oldSize + rim.Length;
        var normals = (Vector3[])mesh.normals;
        Array.Resize(ref vertices, size);
        Array.Resize(ref normals, size);
        Array.Resize(ref uv, size);
        Array.Resize(ref weights, size);
        var replacements = new Dictionary<int, int>(rim.Length);
        for (int i = 0; i < rim.Length; i++)
        {
            int existing = rim[i], copy = oldSize + i;
            replacements[existing] = copy;
            Vector3 sample = vertices[existing];
            vertices[copy] = sample;
            normals[copy] = normals[existing];
            weights[copy] = weights[existing];
            var local = new Vector2(sample.x - neck.x, sample.z - neck.z);
            uv[copy] = uv[front] + local * .015f;
        }
        for (int i = originalCount; i < triangles.Length; i++)
            triangles[i] = replacements[triangles[i]];

        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uv;
        mesh.boneWeights = weights;
        return triangles;
    }
}
