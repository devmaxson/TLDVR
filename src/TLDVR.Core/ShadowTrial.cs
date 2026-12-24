using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.FullBodyTrial;

public sealed partial class TrialRig
{
    private GameObject shadowHead;
    private Transform shadowTrackedHead;
    private Transform shadowNeck;
    private Vector3 shadowNeckToEye;
    private Mesh shadowHeadMesh;
    private Material shadowHeadMaterial;
    private bool shadowHeadUnavailable;
    private bool hasLinedCollar;
    private GameObject collarLiner;
    private Mesh collarLinerMesh;
    private Material collarLinerMaterial;

    public void SetHeadShadow(Transform trackedView)
    {
        if (shadowHeadUnavailable || trackedView == null || wardrobe == null) return;
        try
        {
            if (shadowHead == null) CreateHeadShadow();
            // The solver can position the rendered torso independently of
            // the HMD when leaning. Pivot the shadow skull off its attached
            // neck so that this separation never stretches the shadow mesh.
            var rotation = trackedView.rotation;
            shadowTrackedHead.SetPositionAndRotation(
                shadowNeck.position + rotation * shadowNeckToEye, rotation);
            if (!shadowHead.activeSelf) shadowHead.SetActive(true);
            if (collarLiner != null && collarLiner.activeSelf != hasLinedCollar)
                collarLiner.SetActive(hasLinedCollar);
        }
        catch (Exception error)
        {
            shadowHeadUnavailable = true;
            if (shadowHead != null) shadowHead.SetActive(false);
            Debug.LogWarning("FB159 head shadow: " + error.Message);
        }
    }

    private void CreateHeadShadow()
    {
        int neck = Array.IndexOf(data.names, "Neck_jnt");
        if (neck < 0) throw new InvalidOperationException("The approved body has no neck joint.");
        shadowNeck = bones[neck];
        shadowNeckToEye = eye - rest[neck];
        var shape = wardrobe.ReadSkin(wardrobe.Actor.actor + ".head-shadow.json");
        var vertices = MeshValues.Vectors(shape.v);
        var weights = new BoneWeight[vertices.Length];
        float seamY = rest[neck].y - .022f;
        for (int i = 0; i < vertices.Length; ++i)
        {
            // Continue the authentic lower neck into the skinned torso so
            // neck flexion and a turn cannot separate their shadow silhouettes.
            float extension = Mathf.InverseLerp(seamY, seamY - .023f, vertices[i].y);
            vertices[i] -= Vector3.up * (.048f * extension);
        }
        for (int i = 0; i < vertices.Length; i++)
        {
            float toHead = Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(rest[neck].y - .020f, rest[neck].y + .035f, vertices[i].y));
            weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f - toHead, boneIndex1 = 1, weight1 = toHead };
        }
        shadowHeadMesh = new Mesh { name = wardrobe.Actor.actor + " head and neck shadow" };
        shadowHeadMesh.vertices = vertices;
        shadowHeadMesh.triangles = shape.tri;
        shadowHeadMesh.boneWeights = weights;
        shadowHeadMesh.bindposes = new[] { Matrix4x4.Translate(-rest[neck]), Matrix4x4.Translate(-eye) };
        shadowHeadMesh.RecalculateNormals();
        shadowHeadMesh.RecalculateBounds();

        shadowHead = new GameObject("TLDVR Head and Neck Shadow");
        shadowHead.hideFlags = HideFlags.HideAndDontSave;
        shadowHead.layer = root.gameObject.layer;
        shadowHead.transform.SetParent(root, false);
        shadowTrackedHead = MeshValues.Child("Shadow skull", shadowHead.transform, root.gameObject.layer).transform;
        var renderer = shadowHead.AddComponent<SkinnedMeshRenderer>();
        shadowHeadMaterial = new Material(Shader.Find("Standard"));
        renderer.sharedMaterial = shadowHeadMaterial;
        renderer.sharedMesh = shadowHeadMesh;
        renderer.bones = new[] { bones[neck], shadowTrackedHead };
        renderer.rootBone = root;
        renderer.localBounds = new Bounds(Vector3.up, new Vector3(4f, 4f, 4f));
        renderer.updateWhenOffscreen = true;
        renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        renderer.receiveShadows = false;
        CreateCollarLiner(vertices, shape.tri, neck);
    }

    private void CreateCollarLiner(Vector3[] neckVertices, int[] triangles, int neck)
    {
        var joint = rest[neck];
        float cut = joint.y - .003f;
        var points = new System.Collections.Generic.List<Vector3>();
        var faces = new System.Collections.Generic.List<int>();
        var rim = new System.Collections.Generic.List<Vector3>();
        var polygon = new Vector3[4];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int n = 0;
            for (int k = 0; k < 3; k++)
            {
                var a = neckVertices[triangles[i + k]];
                var b = neckVertices[triangles[i + (k + 1) % 3]];
                if (a.y <= cut) polygon[n++] = a;
                if ((a.y <= cut) == (b.y <= cut)) continue;
                var intersection = Vector3.LerpUnclamped(a, b, (cut - a.y) / (b.y - a.y));
                if (Mathf.Abs(intersection.x - joint.x) > .11f || Mathf.Abs(intersection.z - joint.z) > .13f)
                    continue;
                rim.Add(intersection);
                polygon[n++] = intersection;
            }
            for (int k = 1; k + 1 < n; k++) Add(polygon[0], polygon[k], polygon[k + 1]);
        }
        if (rim.Count < 3 || faces.Count == 0) return;

        // The patch stays below the render-only neckline and closes its
        // interior opening with an inset cloth backing. The head casts its
        // separate authentic shadow and is never drawn to the eyes.
        var crown = Vector3.zero;
        foreach (var p in rim) crown += p;
        crown /= rim.Count;
        rim.Sort((a, b) => Mathf.Atan2(a.z - crown.z, a.x - crown.x)
            .CompareTo(Mathf.Atan2(b.z - crown.z, b.x - crown.x)));
        for (int i = 0; i < rim.Count; i++) Add(crown, rim[i], rim[(i + 1) % rim.Count]);

        void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) return;
            int start = points.Count;
            points.Add(a - joint);
            points.Add(b - joint);
            points.Add(c - joint);
            faces.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 1 });
        }
        collarLinerMesh = new Mesh { name = "Inset collar lining" };
        collarLinerMesh.vertices = points.ToArray();
        collarLinerMesh.triangles = faces.ToArray();
        collarLinerMesh.RecalculateNormals();
        collarLiner = MeshValues.Child("Kragenfutter", bones[neck], root.gameObject.layer);
        collarLiner.AddComponent<MeshFilter>().sharedMesh = collarLinerMesh;
        var lining = collarLiner.AddComponent<MeshRenderer>();
        collarLinerMaterial = new Material(Shader.Find("Standard")) { color = new Color(.17f, .18f, .18f) };
        collarLinerMaterial.SetFloat("_Glossiness", .04f);
        lining.sharedMaterial = collarLinerMaterial;
        lining.shadowCastingMode = ShadowCastingMode.Off;
        collarLiner.SetActive(hasLinedCollar);
    }

    private void DisposeHeadShadow()
    {
        if (collarLiner != null) UnityEngine.Object.Destroy(collarLiner);
        if (collarLinerMesh != null) UnityEngine.Object.Destroy(collarLinerMesh);
        if (collarLinerMaterial != null) UnityEngine.Object.Destroy(collarLinerMaterial);
        if (shadowHeadMesh != null) UnityEngine.Object.Destroy(shadowHeadMesh);
        if (shadowHeadMaterial != null) UnityEngine.Object.Destroy(shadowHeadMaterial);
    }
}
