using System;
using System.Numerics;

namespace TLDVR.Core;

internal static class PoseAgreement
{
    internal static float SmoothRange(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    internal static float StickDepth(float standing) => Math.Clamp(standing * .34f, .40f, .59f);

    internal static float CrouchBase(float standing, float physicalDrop, bool stick)
        => stick ? standing - StickDepth(standing) * (1f - SmoothRange(.18f, 1.23f, physicalDrop)) : standing;

    internal static float UprightWeight(float physicalDrop, float viewDown)
        => (1f - SmoothRange(.035f, .29f, physicalDrop))
            * (1f - SmoothRange(.32f, .76f, viewDown));

    internal static float StanceFollow(float deltaTime, float upright)
        => 1f - MathF.Exp(-22f * Math.Clamp(deltaTime, 0f, .05f) * upright);

    internal static float ReachScale(float upper, float lower, float separation)
    {
        float span = upper + lower;
        return span > .05f ? Math.Clamp((separation + .002f) / span, 1f, 1.13f) : 1f;
    }

    internal static int[] ContactSamples(Vector3[] points, int[] candidates, int count)
    {
        if (candidates.Length <= count) return candidates;
        var sum = Vector3.Zero;
        foreach (int point in candidates) sum += points[point];
        var centre = sum / candidates.Length;
        var nearest = new float[candidates.Length];
        Array.Fill(nearest, float.PositiveInfinity);
        int selected = 0;
        float longest = float.NegativeInfinity;
        for (int i = 0; i < candidates.Length; i++)
        {
            float distance = Vector3.DistanceSquared(centre, points[candidates[i]]);
            if (distance <= longest) continue;
            longest = distance;
            selected = i;
        }

        var result = new int[count];
        for (int sample = 0; sample < count; sample++)
        {
            result[sample] = candidates[selected];
            var newest = points[candidates[selected]];
            nearest[selected] = float.NegativeInfinity;
            float furthest = 0f;
            for (int i = 0; i < candidates.Length; i++)
            {
                nearest[i] = MathF.Min(nearest[i], Vector3.DistanceSquared(newest, points[candidates[i]]));
                if (nearest[i] <= furthest) continue;
                furthest = nearest[i];
                selected = i;
            }
            if (furthest == 0f && sample + 1 < count) return result[..(sample + 1)];
        }
        return result;
    }

    internal readonly record struct CuffSample(int A, int B, int C, Vector3 Weight);

    internal static CuffSample[] SliceHand(Vector3[] vertices, int[] triangles,
        Vector3 centre, Vector3 axis, Vector3 across)
    {
        var segments = new List<(Vector2 a, Vector2 b, int triangle, Vector3 from, Vector3 to)>();
        var up = Vector3.Normalize(Vector3.Cross(axis, across));
        Vector2 PlanePoint(Vector3 p)
        {
            var radial = p - centre;
            return new Vector2(Vector3.Dot(radial, across), Vector3.Dot(radial, up));
        }
        var hits = new Vector3[3];
        var weights = new Vector3[3];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var b = vertices[triangles[i + 1]];
            var c = vertices[triangles[i + 2]];
            int count = 0;
            Edge(a, b, Vector3.UnitX, Vector3.UnitY);
            Edge(b, c, Vector3.UnitY, Vector3.UnitZ);
            Edge(c, a, Vector3.UnitZ, Vector3.UnitX);
            if (count == 2) segments.Add((PlanePoint(hits[0]), PlanePoint(hits[1]), i, weights[0], weights[1]));

            void Edge(Vector3 from, Vector3 to, Vector3 sourceWeight, Vector3 targetWeight)
            {
                float x = Vector3.Dot(from - centre, axis);
                float y = Vector3.Dot(to - centre, axis);
                if ((x < 0f) == (y < 0f)) return;
                float t = x / (x - y);
                weights[count] = Vector3.Lerp(sourceWeight, targetWeight, t);
                hits[count++] = Vector3.Lerp(from, to, t);
            }
        }

        const int samples = 48;
        var ring = new CuffSample[samples];
        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
        for (int i = 0; i < samples; i++)
        {
            float angle = (2f * MathF.PI * i) / samples;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            float nearest = float.PositiveInfinity;
            foreach (var (a, b, triangle, from, to) in segments)
            {
                var edge = b - a;
                float denominator = Cross(direction, edge);
                if (MathF.Abs(denominator) < .000001f) continue;
                float t = Cross(a, edge) / denominator;
                float u = Cross(a, direction) / denominator;
                if (t < .009f || t > .059f || u < 0f || u > 1f) continue;
                if (t >= nearest) continue;
                nearest = t;
                ring[i] = new CuffSample(triangles[triangle], triangles[triangle + 1], triangles[triangle + 2],
                    Vector3.Lerp(from, to, u));
            }
            if (!float.IsFinite(nearest)) return null;
        }
        return ring;
    }
}
