using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct HeldFootwearSource(int VertexCount, Vector3 Translation, string FirstShoe);

    private sealed class HeldFootwearVisual
    {
        internal GearItem Gear;
        internal MeshFilter Filter;
        internal Mesh Original;
        internal Mesh Arranged;

        internal void Restore()
        {
            try
            {
                if (Filter != null && Filter.sharedMesh == Arranged)
                    Filter.sharedMesh = Original;
            }
            catch
            {
                // Scene teardown can already have invalidated the original renderer.
            }
            finally
            {
                if (Arranged != null)
                    UnityEngine.Object.Destroy(Arranged);
            }
        }
    }

    private static void ArrangeHeldFootwear(PhysicalHandGrabState hand, GearItem gear)
    {
        if (hand.UtilityGrip?.Gear != gear) return;
        var source = HeldFootwearFor(gear.name);
        if (source.VertexCount == 0) return;
        MeshFilter filter = null;
        Mesh original = null;
        Mesh arranged = null;
        try
        {
            string meshName = FoldedEdgeSource(gear.name).Mesh;
            filter = gear.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(candidate =>
                candidate != null && candidate.sharedMesh?.name == meshName
                && candidate.sharedMesh.isReadable && candidate.sharedMesh.vertexCount == source.VertexCount);
            if (filter == null) return;
            original = filter.sharedMesh;
            arranged = UnityEngine.Object.Instantiate(original);
            var vertices = arranged.vertices;
            var firstShoe = Convert.FromBase64String(source.FirstShoe);
            var inward = filter.transform.InverseTransformVector(gear.transform.TransformVector(source.Translation));
            for (int i = 0; i < vertices.Length; ++i)
                vertices[i] += (firstShoe[i / 8] & (1 << (i % 8))) != 0 ? inward : -inward;
            arranged.vertices = vertices;
            arranged.RecalculateBounds();
            filter.sharedMesh = arranged;
            hand.HeldFootwear = new HeldFootwearVisual
            {
                Gear = gear, Filter = filter, Original = original, Arranged = arranged,
            };
        }
        catch
        {
            if (arranged != null)
                new HeldFootwearVisual { Filter = filter, Original = original, Arranged = arranged }.Restore();
        }
    }
}
