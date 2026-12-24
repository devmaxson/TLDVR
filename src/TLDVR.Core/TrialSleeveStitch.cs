using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private static Vector3 RimNormal(Vector3[] vertices, int start, int count,
        Vector3 centre)
    {
        var normal = Vector3.zero;
        for (int i = 0; i < count; ++i)
            normal += Vector3.Cross(vertices[start + i] - centre,
                vertices[start + (i + 1) % count] - centre);
        return normal.normalized;
    }

    private static float RimDistances(Vector3[] vertices, int start, int count,
        int first, int direction, float[] distances)
    {
        distances[0] = 0f;
        for (int i = 0; i < count; ++i)
        {
            int a = (count + first + i * direction) % count;
            int b = (count + first + (i + 1) * direction) % count;
            distances[i + 1] = distances[i] + Vector3.Distance(vertices[start + a], vertices[start + b]);
        }
        return distances[count];
    }

    private static bool Stitch(SleeveBand band, int bodyCount, int handCount, Vector3 skinCentre,
        Vector3 handCentre, Vector3 outward)
    {
        var vertices = band.Vertices;
        var skinNormal = RimNormal(vertices, 0, bodyCount, skinCentre);
        var handNormal = RimNormal(vertices, bodyCount, handCount, handCentre);
        if (skinNormal.sqrMagnitude < .5f || handNormal.sqrMagnitude < .5f) return false;
        int direction = Vector3.Dot(skinNormal, handNormal) < 0f ? -1 : 1;
        if (Vector3.Dot(skinNormal, outward) < 0f) skinNormal = -skinNormal;
        if (Vector3.Dot(handNormal, outward) < 0f) handNormal = -handNormal;
        var common = (skinNormal + handNormal).normalized;
        if (common.sqrMagnitude < .5f) common = outward;
        var reference = Vector3.ProjectOnPlane(vertices[0] - skinCentre, common).normalized;
        int first = 0;
        float best = float.NegativeInfinity;
        for (int i = 0; i < handCount; i++)
        {
            var radial = Vector3.ProjectOnPlane(vertices[bodyCount + i] - handCentre, common).normalized;
            float similarity = Vector3.Dot(reference, radial);
            if (similarity <= best) continue;
            best = similarity;
            first = i;
        }
        var inner = band.ProximalDistances;
        var outer = band.DistalDistances;
        float innerLength = RimDistances(vertices, 0, bodyCount, 0, 1, inner);
        float outerLength = RimDistances(vertices, bodyCount, handCount, first, direction, outer);
        if (innerLength < .015f || outerLength < .015f) return false;

        int p = 0, d = 0, cursor = 0;
        var indices = band.Indices;
        int length = vertices.Length;
        int reverse = length * 3;
        bool changed = band.Mesh.vertexCount == 0;
        void Face(int a, int b, int c)
        {
            var ab = vertices[b] - vertices[a];
            var ac = vertices[c] - vertices[a];
            var centre = (vertices[a] + vertices[b] + vertices[c]) / 3f;
            int distal = (a >= bodyCount ? 1 : 0) + (b >= bodyCount ? 1 : 0) + (c >= bodyCount ? 1 : 0);
            var radial = centre - Vector3.Lerp(skinCentre, handCentre, distal / 3f);
            if (Vector3.Dot(Vector3.Cross(ab, ac), radial) < 0f) (b, c) = (c, b);
            changed |= indices[cursor] != a || indices[cursor + 1] != b || indices[cursor + 2] != c;
            // Draw the inside of the wrist fold too. Duplicate vertices so the
            // back faces have their own normals and do not cancel the outside.
            indices[reverse + cursor] = length + a;
            indices[reverse + cursor + 1] = length + c;
            indices[reverse + cursor + 2] = length + b;
            indices[cursor++] = a;
            indices[cursor++] = b;
            indices[cursor++] = c;
        }
        int HandIndex(int corner) => bodyCount + (handCount + first + corner * direction) % handCount;
        for (int i = 0; i < bodyCount + handCount; ++i)
        {
            if (p < bodyCount && (d == handCount || inner[p + 1] * outerLength <= outer[d + 1] * innerLength))
            {
                Face(p % bodyCount, (p + 1) % bodyCount, HandIndex(d));
                ++p;
            }
            else
            {
                Face(p % bodyCount, HandIndex(d + 1), HandIndex(d));
                ++d;
            }
        }

        for (int i = 0; i < length; ++i)
        {
            var centre = i < bodyCount ? skinCentre : handCentre;
            var normal = i < bodyCount ? skinNormal : handNormal;
            var radial = Vector3.ProjectOnPlane(vertices[i] - centre, normal).normalized;
            band.RenderVertices[i] = vertices[i];
            band.RenderVertices[length + i] = vertices[i];
            band.RenderNormals[i] = radial;
            band.RenderNormals[length + i] = -radial;
        }
        band.Mesh.vertices = band.RenderVertices;
        band.Mesh.normals = band.RenderNormals;
        if (changed) band.Mesh.SetTriangles(indices, 0, false);
        return true;
    }
}
