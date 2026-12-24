using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using UObject = UnityEngine.Object;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private sealed class DetachedTorchHand
    {
        internal Mesh Source;
        internal Mesh Surface;
        internal SkinnedMeshRenderer Renderer;
    }
    private readonly DetachedTorchHand[] detachedTorchHands = new DetachedTorchHand[2];
    private int detachedTorchSide = -1;

    internal void RelieveRightTorchThumb(Transform prop)
    {
        // Astrid's bare thumb meets the shaft about 6 mm too deep in the
        // existing held pose. Open only the measured thumb joint on its
        // authored bend axis. This rotates the distal joint with its parent.
        var hand = data.hands[1];
        var frame = prop.rotation * MeshValues.Q(hand.propFrame);
        var axis = frame * MeshValues.At(hand.curlAxes, 1);
        var thumb = bones[hand.digits[1]];
        thumb.rotation = Quaternion.AngleAxis(6f, axis) * thumb.rotation;
    }

    internal void HideDetachedTorchHand()
    {
        if (detachedTorchSide >= 0)
            detachedTorchHands[detachedTorchSide]?.Renderer.gameObject.SetActive(false);
        detachedTorchSide = -1;
    }

    internal bool ShowDetachedTorchHand(int side)
    {
        if (detachedTorchSide != side) HideDetachedTorchHand();
        var body = SkinRenderer;
        if (body?.sharedMesh == null) return false;
        var cached = detachedTorchHands[side];
        if (cached?.Source != body.sharedMesh)
        {
            HideDetachedTorchHand();
            DisposeDetachedTorchHand(side);
            detachedTorchHands[side] = new DetachedTorchHand { Source = body.sharedMesh };
            var built = BuildDetachedTorchHand(body, side);
            if (built != null) detachedTorchHands[side] = built;
            cached = detachedTorchHands[side];
        }
        if (cached?.Renderer == null) return false;
        if (!cached.Renderer.gameObject.activeSelf) cached.Renderer.gameObject.SetActive(true);
        detachedTorchSide = side;
        return true;
    }

    private void DisposeDetachedTorchHand(int side)
    {
        if (detachedTorchHands[side] is not { } item) return;
        if (item.Renderer != null)
        {
            item.Renderer.gameObject.SetActive(false);
            UObject.Destroy(item.Renderer.gameObject);
        }
        if (item.Surface != null) UObject.Destroy(item.Surface);
        detachedTorchHands[side] = null;
    }

    private DetachedTorchHand BuildDetachedTorchHand(SkinnedMeshRenderer body, int side)
    {
        var source = body.sharedMesh;
        // A wardrobe body is divided into skin patches so a sleeve can own
        // coverage. Use the same actor's intact template for the cropped view.
        // Skin applies exactly the same arm weights as it does to the worn body.
        var wrist = data.hands[side].wrist;
        var axis = RestAxis(side);
        var wristRest = rest[wrist];
        const float visibleWristLength = .045f;
        Mesh temporary = null;
        GameObject temporaryView = null;
        WristSurface forearm = null;
        try
        {
            var intact = wardrobe.ReadSkin(wardrobe.Actor.outfits[0].layers[0].mesh);
            temporary = Skin(intact, body.sharedMaterial, layer, "Source for Torch hand", true);
            temporaryView = SkinRenderer.gameObject;
            temporaryView.SetActive(false);
            forearm = new WristSurface(SkinRenderer, temporary);
        }
        finally
        {
            SkinRenderer = body;
            if (temporaryView != null) UObject.Destroy(temporaryView);
            if (temporary != null) UObject.Destroy(temporary);
        }
        var cuff = forearm.Slice(p => Mathf.Min((side == 0 ? -p.x : p.x) - .20f,
            Vector3.Dot(p - wristRest, axis) + visibleWristLength));
        if (cuff == null) return null;
        int[] ring = cuff.Rings[0];

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var weights = new List<BoneWeight>();
        var triangles = new List<int>();
        var forearmSlots = new Dictionary<int, int>();
        int CopyArm(int original)
        {
            if (forearmSlots.TryGetValue(original, out int index)) return index;
            index = vertices.Count;
            forearmSlots.Add(original, index);
            var point = cuff.Vertices[original];
            vertices.Add(point.Read(forearm.Positions));
            normals.Add(point.Read(forearm.Normals).normalized);
            uv.Add(point.Read(forearm.UV));
            weights.Add(forearm.Skin(point));
            return index;
        }
        foreach (var face in cuff.Faces)
            foreach (int i in face) triangles.Add(CopyArm(i));

        // Recess a small end cap behind the wrist rim. Keep the original edge
        // vertices' skin weights so the closure follows the same deformation.
        var center = Vector3.zero;
        foreach (int i in ring) center += vertices[CopyArm(i)];
        center /= ring.Length;
        var back = -axis;
        var capUV = uv[CopyArm(ring[0])];
        int cap = vertices.Count;
        vertices.Add(center - back * .004f);
        normals.Add(back);
        uv.Add(capUV);
        weights.Add(new BoneWeight { boneIndex0 = wrist, weight0 = 1f });
        var capRing = new int[ring.Length];
        for (int i = 0; i < ring.Length; ++i)
        {
            int at = CopyArm(ring[i]);
            capRing[i] = vertices.Count;
            vertices.Add(vertices[at]);
            normals.Add(back);
            uv.Add(capUV);
            weights.Add(weights[at]);
        }
        for (int i = 0; i < capRing.Length; ++i)
        {
            int a = capRing[i], b = capRing[(i+1) % capRing.Length];
            if (Vector3.Dot(Vector3.Cross(vertices[a]-center, vertices[b]-center), back) < 0f)
                (a, b) = (b, a);
            triangles.Add(cap); triangles.Add(a); triangles.Add(b);
            triangles.Add(cap); triangles.Add(b); triangles.Add(a);
        }

        Mesh mesh = null;
        GameObject view = null;
        try
        {
            mesh = new Mesh { name = wardrobe.Actor.actor + " Detached Torch Hand" };
            mesh.vertices = new Il2CppStructArray<Vector3>(vertices.ToArray());
            mesh.normals = new Il2CppStructArray<Vector3>(normals.ToArray());
            mesh.uv = new Il2CppStructArray<Vector2>(uv.ToArray());
            mesh.boneWeights = new Il2CppStructArray<BoneWeight>(weights.ToArray());
            mesh.bindposes = source.bindposes;
            mesh.triangles = new Il2CppStructArray<int>(triangles.ToArray());
            mesh.RecalculateBounds();
            view = MeshValues.Child("Abgetrennte Fackelhand", root, layer);
            view.SetActive(false);
            var renderer = view.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = body.bones;
            renderer.rootBone = body.rootBone;
            renderer.sharedMaterial = body.sharedMaterial;
            renderer.localBounds = body.localBounds;
            renderer.forceMatrixRecalculationPerRender = true;
            renderer.updateWhenOffscreen = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return new DetachedTorchHand { Source = source, Surface = mesh, Renderer = renderer };
        }
        catch
        {
            if (view != null) UObject.Destroy(view);
            if (mesh != null) UObject.Destroy(mesh);
            throw;
        }
    }
}
