using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private sealed class SleeveOpening
    {
        public Vector3[] RestPoints;
        public BoneWeight[] Weights;
        public Vector2 SkinSample;
        public float GuideResponse;
        public Matrix4x4[] Bind;
        public int[] Joints;
    }

    private sealed class SleeveBand
    {
        public GameObject Object;
        public Mesh Mesh;
        public Vector3[] Vertices;
        public MeshRenderer Renderer;
        public SleeveOpening Opening;
        public Material Material;
        public int ProximalCount;
        public float[] ProximalDistances, DistalDistances;
        public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> RenderVertices, RenderNormals;
        public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> Indices;
    }

    private readonly Dictionary<Mesh, SleeveOpening[]> sleeveOpenings = new();
    private readonly SleeveBand[] sleeveBands = new SleeveBand[2];
    private readonly Matrix4x4[] sleeveMatrices = new Matrix4x4[256];
    private SleeveOpening[] referenceSleeves;

    private (int[] left, int[] right) FindAuthoredWristOpenings(Surface surface)
    {
        var triangles = new HashSet<(int, int, int)>();
        var handPoints = new HashSet<Vector3>();
        var points = MeshValues.Vectors(surface.v);
        for (int i = 0; i < surface.handTriangles.Length; i += 3)
        {
            int a = surface.handTriangles[i], b = surface.handTriangles[i + 1], c = surface.handTriangles[i + 2];
            triangles.Add((a, b, c));
            handPoints.Add(points[a]);
            handPoints.Add(points[b]);
            handPoints.Add(points[c]);
        }

        var matches = new Dictionary<Vector3, int>();
        for (int i = 0; i < surface.tri.Length; i += 3)
        {
            int a = surface.tri[i], b = surface.tri[i + 1], c = surface.tri[i + 2];
            if (triangles.Contains((a, b, c))) continue;
            Include(a);
            Include(b);
            Include(c);
        }
        void Include(int index)
        {
            var point = points[index];
            if (handPoints.Contains(point)) matches.TryAdd(point, index);
        }

        int[] Select(int side)
        {
            var wrist = rest[data.hands[side].wrist];
            var axis = RestAxis(side);
            var up = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
            var across = Vector3.Cross(axis, up);
            return matches.Where(p => (p.Key - wrist).sqrMagnitude < .075f * .075f)
                .OrderBy(p => Mathf.Atan2(Vector3.Dot(p.Key - wrist, across), Vector3.Dot(p.Key - wrist, up)))
                .Select(p => p.Value).ToArray();
        }
        return (Select(0), Select(1));
    }

    private void RegisterSleeveMesh(Mesh mesh, (int[] left, int[] right) rims)
    {
        var vertices = mesh.vertices.ToArray();
        var weights = mesh.boneWeights.ToArray();
        var uv = mesh.uv.ToArray();
        var bind = mesh.bindposes.ToArray();
        SleeveOpening Build(int side, int[] verticesOnRim)
        {
            if (verticesOnRim == null || verticesOnRim.Length < 10 || verticesOnRim.Length > 40 || bind.Length > sleeveMatrices.Length)
                return null;
            var rimWeights = verticesOnRim.Select(i => weights[i]).ToArray();
            var joints = new HashSet<int>();
            foreach (var sample in rimWeights)
            {
                if (sample.weight0 > 0f) joints.Add(sample.boneIndex0);
                if (sample.weight1 > 0f) joints.Add(sample.boneIndex1);
                if (sample.weight2 > 0f) joints.Add(sample.boneIndex2);
                if (sample.weight3 > 0f) joints.Add(sample.boneIndex3);
            }
            float GuideShare(int joint, float weight)
            {
                int index = joint - Guide(side, 0);
                return (uint)index < GuideCount ? weight * CuffGuideWeight(index) : 0f;
            }
            float response = 0f;
            foreach (var weight in rimWeights)
                response += GuideShare(weight.boneIndex0, weight.weight0) + GuideShare(weight.boneIndex1, weight.weight1)
                    + GuideShare(weight.boneIndex2, weight.weight2) + GuideShare(weight.boneIndex3, weight.weight3);
            return new SleeveOpening
            {
                RestPoints = verticesOnRim.Select(i => vertices[i]).ToArray(),
                Weights = rimWeights,
                SkinSample = uv[verticesOnRim.OrderByDescending(i => vertices[i].y).First()],
                GuideResponse = response / rimWeights.Length,
                Bind = bind,
                Joints = joints.ToArray(),
            };
        }
        sleeveOpenings[mesh] = new[] { Build(0, rims.left), Build(1, rims.right) };
    }

    private void PrepareReferenceSleeves()
    {
        if (referenceSleeves != null) return;
        var definition = wardrobe.Actor.outfits[0].layers[0];
        var surface = wardrobe.ReadSkin(definition.mesh);
        var rings = FindAuthoredWristOpenings(surface);
        var mesh = Skin(surface, null, layer, "Anatomical wrist reference");
        var temporary = surfaces.transform.GetChild(surfaces.transform.childCount - 1).gameObject;
        temporary.SetActive(false);
        try
        {
            RegisterSleeveMesh(mesh, rings);
            referenceSleeves = sleeveOpenings[mesh];
            sleeveOpenings.Remove(mesh);
        }
        finally
        {
            UnityEngine.Object.Destroy(temporary);
            UnityEngine.Object.Destroy(mesh);
        }
    }

    // Sample the already-skinned body edge. The other end of the strip coincides
    // with the actual controller-driven hand surface. No hand transform is written.
    private static float CuffGuideWeight(int index)
        => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BendStart, BendEnd * .6f, GuideDistance(index)));

    public void JoinSleeve(int side, Transform hand, Vector3[] handSection, bool bare, Material handMaterial, Vector2 handSample)
    {
        if (handSection == null || SkinRenderer == null)
        {
            HideJoinedSleeve(side);
            return;
        }
        sleeveOpenings.TryGetValue(SkinRenderer.sharedMesh, out var openings);
        var opening = openings?[side] ?? referenceSleeves?[side];
        bool coatRim = false;
        if (!bare && activeDrivingCuffs != null
            && sleeveOpenings.TryGetValue(activeDrivingCuffs.sharedMesh, out var cuffs) && cuffs[side] != null)
        {
            opening = cuffs[side];
            coatRim = true;
        }
        if (opening == null)
        {
            HideJoinedSleeve(side);
            return;
        }
        int count = opening.RestPoints.Length;
        int handCount = handSection.Length;
        if (sleeveBands[side]?.Vertices.Length != count + handCount || sleeveBands[side].ProximalCount != count)
        {
            RemoveSleeveBand(side);
            var obj = MeshValues.Child("Handgelenkanschluss", surfaces.transform, layer);
            var mesh = new Mesh { name = "Body to tracked hand seam" };
            mesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            sleeveBands[side] = new SleeveBand
            {
                Object = obj, Mesh = mesh, Renderer = renderer, ProximalCount = count,
                Vertices = new Vector3[count + handCount],
                ProximalDistances = new float[count + 1], DistalDistances = new float[handCount + 1],
                RenderVertices = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(2 * (count + handCount)),
                RenderNormals = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(2 * (count + handCount)),
                Indices = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(6 * (count + handCount))
            };
        }

        var band = sleeveBands[side];
        var seam = band.Vertices;
        var toLocal = root.worldToLocalMatrix;
        Vector3 SkinRing()
        {
            foreach (int joint in opening.Joints)
                sleeveMatrices[joint] = toLocal * bones[joint].localToWorldMatrix * opening.Bind[joint];
            var centre = Vector3.zero;
            for (int i = 0; i < count; ++i)
            {
                var p = opening.RestPoints[i];
                var weight = opening.Weights[i];
                Vector3 BindPoint(int joint, float value)
                    => value > 0f ? sleeveMatrices[joint].MultiplyPoint3x4(p) * value : Vector3.zero;
                seam[i] = BindPoint(weight.boneIndex0, weight.weight0) + BindPoint(weight.boneIndex1, weight.weight1)
                    + BindPoint(weight.boneIndex2, weight.weight2) + BindPoint(weight.boneIndex3, weight.weight3);
                centre += seam[i];
            }
            return centre / count;
        }

        Vector3 skinCentre = SkinRing();
        var handToLocal = toLocal * hand.localToWorldMatrix;
        Vector3 handCentre = Vector3.zero;
        for (int i = 0; i < handCount; ++i)
        {
            seam[count + i] = handToLocal.MultiplyPoint3x4(handSection[i]);
            handCentre += seam[count + i];
        }
        handCentre /= handCount;
        var elbow = toLocal.MultiplyPoint3x4(bones[3 + 3 * side].position);
        var outward = (handCentre - elbow).normalized;
        if (!coatRim && opening.GuideResponse > .35f)
        {
            var direction = RimNormal(seam, 0, count, skinCentre);
            if (Vector3.Dot(direction, outward) < 0f) direction = -direction;
            var span = handCentre - skinCentre;
            float axial = Vector3.Dot(span, direction);
            var desired = handCentre - direction * Mathf.Clamp(axial, .031f, .066f);
            var inRig = Vector3.ClampMagnitude((desired - skinCentre) / opening.GuideResponse, .060f);
            var world = root.TransformVector(inRig);
            for (int i = 1; i < GuideCount; ++i)
                bones[Guide(side, i)].position += world * CuffGuideWeight(i);
            skinCentre = SkinRing();
        }
        if ((handCentre - skinCentre).sqrMagnitude > .105f * .105f)
        {
            HideJoinedSleeve(side);
            return;
        }
        // Seat the ends just into their adjacent surfaces after deformation.
        for (int i = 0; i < count; i++)
            seam[i] -= outward * .0007f;
        for (int i = 0; i < handCount; i++)
            seam[count + i] += outward * .0007f;
        bool initial = band.Mesh.vertexCount == 0;
        if (!Stitch(band, count, handCount, skinCentre, handCentre, outward))
        {
            HideJoinedSleeve(side);
            return;
        }
        var material = coatRim ? activeDrivingCuffs.sharedMaterial
            : !bare && handMaterial != null ? handMaterial : SkinRenderer.sharedMaterial;
        if (band.Opening != opening || band.Material != material)
        {
            // Coincident source vertices may live on distant atlas islands.
            // Constant sampling of the skin at the upper rim avoids interpolating
            // through arbitrary pixels between those islands.
            var uv = new Vector2[band.RenderVertices.Length];
            Array.Fill(uv, !coatRim && !bare && handMaterial != null ? handSample : opening.SkinSample);
            band.Mesh.uv = uv;
            band.Renderer.sharedMaterial = material;
            band.Material = material;
            band.Opening = opening;
        }
        if (initial) band.Mesh.bounds = new Bounds(Vector3.up, new Vector3(4f, 4f, 4f));
        if (!band.Object.activeSelf) band.Object.SetActive(true);
    }

    public bool SleeveJoined(int side) => sleeveBands[side]?.Object?.activeSelf == true;

    public void HideJoinedSleeves()
    {
        HideJoinedSleeve(0);
        HideJoinedSleeve(1);
    }

    private void HideJoinedSleeve(int side)
    {
        var band = sleeveBands[side];
        if (band?.Object != null && band.Object.activeSelf) band.Object.SetActive(false);
    }

    private void RemoveSleeveBand(int side)
    {
        var band = sleeveBands[side];
        if (band == null) return;
        HideJoinedSleeve(side);
        UnityEngine.Object.Destroy(band.Object);
        UnityEngine.Object.Destroy(band.Mesh);
        sleeveBands[side] = null;
    }
}
