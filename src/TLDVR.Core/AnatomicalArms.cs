using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private SkinnedMeshRenderer anatomicalForearms;

    private void EnsureAnatomicalArms(Material skinMaterial)
    {
        if (anatomicalForearms != null) return;
        var saved = SkinRenderer;
        try
        {
            Skin(ReadAnatomicalArms(), skinMaterial, layer, wardrobe.Actor.actor + " Unterarme", true);
            anatomicalForearms = SkinRenderer;
        }
        finally { SkinRenderer = saved; }
    }

    // Coverage masks can omit the entire forearm on a dressed body. Select
    // the same anatomical patch on every outfit after applying torso coverage.
    private List<int> ArmTriangles(Surface mesh, bool selectArms)
    {
        var forearmBones = new bool[data.parents.Length];
        for (int bone = 0; bone < forearmBones.Length; bone++)
        {
            for (int p = bone; p > 0; p = data.parents[p])
            {
                if (p != 3 && p != 6) continue;
                forearmBones[bone] = true;
                break;
            }
        }
        var belongs = new bool[mesh.v.Length / 3];
        for (int i = 0; i < belongs.Length; i++)
        {
            float weight = 0;
            for (int j = 4*i; j < 4*i+4; j++)
                if (mesh.weights[j] > 0 && forearmBones[mesh.ids[j]]) weight += mesh.weights[j];
            belongs[i] = weight >= .32f;
        }
        var selected = new List<int>();
        for (int t = 0; t < mesh.tri.Length; t += 3)
        {
            int a = mesh.tri[t], b = mesh.tri[t + 1], c = mesh.tri[t + 2];
            int votes = (belongs[a] ? 1 : 0) + (belongs[b] ? 1 : 0) + (belongs[c] ? 1 : 0);
            if ((votes >= 2) != selectArms) continue;
            selected.Add(a); selected.Add(b); selected.Add(c);
        }
        return selected;
    }

    private Surface ReadAnatomicalArms()
    {
        var bare = wardrobe.ReadSkin(wardrobe.Actor.outfits[0].layers[0].mesh);
        HideAuthoredHands(bare);
        var triangles = ArmTriangles(bare, true);
        var indices = triangles.Distinct().ToArray();
        var remap = new int[bare.v.Length / 3];
        for (int i = 0; i < indices.Length; i++) remap[indices[i]] = i;
        T[] Rows<T>(T[] original, int width)
        {
            var result = new T[indices.Length * width];
            for (int i = 0; i < indices.Length; i++)
                Array.Copy(original, indices[i] * width, result, i * width, width);
            return result;
        }
        return new Surface {
            v = Rows(bare.v, 3), normals = Rows(bare.normals, 3), uv = Rows(bare.uv, 2),
            ids = Rows(bare.ids, 4), weights = Rows(bare.weights, 4),
            tri = triangles.Select(i => remap[i]).ToArray()
        };
    }

    private void SeparateArmSurface(Surface fitted, bool nativeHands)
    {
        // Keep only the fitted body and its authored fallback hand when an item
        // owns the hand pose. The permanent arm ends at the original hand rim.
        var hands = nativeHands ? null : fitted.handTriangles;
        var triangles = ArmTriangles(fitted, false);
        if (hands != null) triangles.AddRange(hands);
        fitted.tri = triangles.ToArray();
        if (nativeHands) fitted.handTriangles = Array.Empty<int>();
    }
}
