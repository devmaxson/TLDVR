using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // The verified 2.61 mesh has four connected components. Vertices 0-170
    // and 839-900 form the actual cylindrical body, separately from its
    // straps and fuse. The same indices exist in the native baked visual.
    private const int NoiseMakerMeshVertexCount = 1123;
    private static readonly Vector3 NoiseMakerBodySize = new(.15702f, .10927f, .10395f);
    private int noiseWorldMeshId;
    private Vector3 noiseWorldBodyCenter;
    private bool noiseWorldBodyValid;
    private readonly Dictionary<bool, (Transform Visual, Vector3 Center, bool Valid)> noiseNativeGrips = new();

    private static bool MeasureNoiseMakerBody(Mesh mesh, Transform part, Transform root, out Vector3 center)
    {
        center = default;
        if (!mesh || !mesh.isReadable || mesh.vertexCount != NoiseMakerMeshVertexCount)
            return false;

        var vertices = mesh.vertices;
        var min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        for (int i = 0; i <= 900; i++)
        {
            if (i > 170 && i < 839)
                continue;
            var point = root.InverseTransformPoint(part.TransformPoint(vertices[i]));
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        // If a game update changes the mesh or its topology, retain the
        // existing fallback instead of seating arbitrary vertex indices.
        if (!float.IsFinite(min.sqrMagnitude + max.sqrMagnitude) ||
            ((max - min) - NoiseMakerBodySize).sqrMagnitude > .012f * .012f)
            return false;
        center = (min + max) * .5f;
        return true;
    }

    private bool TryGetNoiseMakerWorldBody(GearItem gear, out Vector3 center)
    {
        center = default;
        var body = gear.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .FirstOrDefault(r => r.sharedMesh && r.sharedMesh.name == "MDL_noisemaker_geo");
        if (!body || body.sharedMesh.vertexCount != NoiseMakerMeshVertexCount)
            return false;

        int id = body.sharedMesh.GetInstanceID();
        if (id != noiseWorldMeshId)
        {
            noiseWorldMeshId = id;
            noiseWorldBodyValid = false;
            var baked = new Mesh();
            try
            {
                body.BakeMesh(baked);
                noiseWorldBodyValid = MeasureNoiseMakerBody(baked, body.transform, gear.transform, out noiseWorldBodyCenter);
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
            }
        }
        center = noiseWorldBodyCenter;
        return noiseWorldBodyValid;
    }

    private bool TryNoiseMakerCanPose(PhysicalHandGrabState hand, Transform item, Vector3 center,
        out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        var visual = _motionHandVisuals.Find(v => v.Right == hand.Right && v.HasNativePalmFrame && v.PoseRenderer);
        var asset = visual?.SkinSource?.NeutralAsset;
        if (asset == null || !item)
            return false;

        string model = System.IO.Path.GetFileName(asset).ToLowerInvariant();
        if (!TrySodaCanGrip(model, hand.Right, out var stock))
        {
#if WINTERMUTE
            var bare = TLDVR.Core.WintermutePlayer.CurrentVoice == VoicePersona.Female
#else
            var bare = PlayerManager.m_VoicePersona == VoicePersona.Female
#endif
                ? "fph_barehands_f.prefab" : "fph_barehands_m.prefab";
            if (!TrySodaCanGrip(bare, hand.Right, out stock))
                return false;
        }

        // Reuse the same wrist reference and thumb-side axis as the
        // original open cooking can. The Noisemaker's circular body is
        // along X, with its native fuse at +X rather than the can's +Y.
        var reference = NarrowFaceReference(hand.Right);
        var fit = reference.MeshRotation * Quaternion.AngleAxis(90f, Vector3.right);
        if (Vector3.Dot(fit * Vector3.up, stock.MeshRotation * Vector3.up) < 0f)
            fit *= Quaternion.AngleAxis(180f, Vector3.right);
        var pose = new MeshGripPose(reference.WristOffset, fit, new Vector3(.255f, .285f, .075f));
        if (!visual.IsBareHand)
            pose = RetargetBareReference(pose, visual, hand.Right);

        var trackedHand = visual.PoseRenderer.transform;
        rotation = trackedHand.rotation * pose.MeshRotation * Quaternion.FromToRotation(Vector3.right, Vector3.up);
        var handPoint = trackedHand.TransformPoint(visual.NativePalmWrist + pose.WristOffset);
        position = handPoint - rotation * Vector3.Scale(center, item.lossyScale);
        return float.IsFinite(position.sqrMagnitude + Quaternion.Dot(rotation, rotation));
    }

    private bool TrySetNoiseMakerCanGrip(PhysicalHandGrabState hand, GearItem gear, Transform anchor)
    {
        try
        {
            if (GetGripCalibrationPose(gear, hand.Right, false) != null ||
                !TryGetNoiseMakerWorldBody(gear, out var center) ||
                !TryNoiseMakerCanPose(hand, gear.transform, center, out var position, out var rotation))
                return false;
            hand.PositionOffset = Quaternion.Inverse(anchor.rotation) * (position - anchor.position);
            hand.RotationOffset = Quaternion.Inverse(anchor.rotation) * rotation;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void AlignNativeNoiseMakerCanGrip(PhysicalHandGrabState hand, ref Vector3 position, ref Quaternion rotation)
    {
        var root = hand.NativeWeaponTransform;
        if (!root)
            return;
        try
        {
            if (!noiseNativeGrips.TryGetValue(hand.Right, out var fit) || fit.Visual != root)
            {
                var body = root.GetComponentsInChildren<MeshFilter>(true)
                    .FirstOrDefault(f => f.sharedMesh && f.name.EndsWith("MDL_noisemaker_geo", StringComparison.Ordinal));
                Vector3 center = default;
                bool valid = body && MeasureNoiseMakerBody(body.sharedMesh, body.transform, root, out center);
                fit = (root, center, valid);
                noiseNativeGrips[hand.Right] = fit;
                if (valid)
                    LoggerInstance.Msg("VR Noisemaker original can body grip center=" + center.ToString("F4"));
            }
            if (fit.Valid && TryNoiseMakerCanPose(hand, root, fit.Center, out var fittedPosition, out var fittedRotation))
            {
                position = fittedPosition;
                rotation = fittedRotation;
            }
        }
        catch
        {
            // A missing renderer during an equip transition retains the
            // original native weapon binding and gameplay input.
        }
    }
}
