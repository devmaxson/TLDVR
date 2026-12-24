using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindSnackBarGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual, string model)
    {
        var (mesh, size, scale) = gear.name switch
        {
            "GEAR_GranolaBar" => ("GranolaBarMesh", new Vector3(.0662f, .0196f, .1683f), 1f),
            "GEAR_CandyBar" => ("FoodCandyBar", new Vector3(.070f, .016f, .144f), 1f),
            _ => ("FoodEnergyBar_LOD0", new Vector3(.03023f, .01609f, .09608f), 1.5f),
        };
        if (gear.m_FoodItem == null ||
            (gear.transform.lossyScale - Vector3.one * scale).sqrMagnitude > .018f * .018f ||
            !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == mesh) ||
            !TryGetActiveGearLocalVisualBounds(gear, out var bounds) ||
            (bounds.size - size).sqrMagnitude > .012f * .012f)
            return false;

        return BindSnackFaceGrip(hand, gear, visual, model, bounds, scale);
    }

    private static bool TryGranolaBarGrip(string model, bool right, out MeshGripPose pose)
    {
        // Fitted to this native item's visible mesh and the exact source hand.
        pose = (model, right) switch
        {
            ("fph_barehands_m.prefab", false) => new(
                new Vector3(-0.10511176f, 0.04389896f, -0.11860094f),
                new Quaternion(0.33298161f, -0.45573521f, -0.36438222f, 0.74071200f),
                new Vector3(0.20895082f, 0.42762733f, 0.23660746f)),
            ("fph_barehands_m.prefab", true) => new(
                new Vector3(-0.05113611f, 0.05198796f, 0.17591144f),
                new Quaternion(0.01590605f, -0.13749603f, -0.58610408f, 0.79832565f),
                new Vector3(0.36150106f, 0.28677154f, 0.54526844f)),
            ("fph_basicgloves_m.prefab", false) => new(
                new Vector3(-0.08583395f, 0.07318426f, -0.09183478f),
                new Quaternion(0.70231771f, -0.44841479f, -0.45127999f, -0.31940630f),
                new Vector3(0.42325414f, 0.28656501f, 0.44491417f)),
            ("fph_basicgloves_m.prefab", true) => new(
                new Vector3(0.01544200f, 0.06582774f, 0.14806970f),
                new Quaternion(0.47029746f, 0.33105949f, 0.76180027f, 0.29812794f),
                new Vector3(0.55915712f, 0.28321835f, 0.36119616f)),
            ("fph_barehands_f.prefab", false) => new(
                new Vector3(-0.00448531f, 0.10013265f, -0.12966358f),
                new Quaternion(0.67332986f, 0.30218730f, 0.51511128f, -0.43585559f),
                new Vector3(0.53147104f, 0.28656501f, 0.65023704f)),
            ("fph_barehands_f.prefab", true) => new(
                new Vector3(-0.06566674f, -0.01540186f, 0.19758858f),
                new Quaternion(0.04732333f, -0.35201018f, 0.14707854f, 0.92315613f),
                new Vector3(0.70905477f, 0.61656904f, 0.32386484f)),
            ("fph_basicgloves_f.prefab", false) => new(
                new Vector3(-0.09459675f, 0.04056301f, -0.16310399f),
                new Quaternion(-0.56798769f, 0.64033340f, 0.14803386f, -0.49542820f),
                new Vector3(0.66940413f, 0.41349630f, 0.38290621f)),
            ("fph_basicgloves_f.prefab", true) => new(
                new Vector3(-0.08815668f, 0.05708950f, 0.07520791f),
                new Quaternion(-0.37751816f, -0.54297571f, -0.44354610f, 0.60491676f),
                new Vector3(0.34497409f, 0.61153327f, 0.15010560f)),
            _ => default,
        };
        return pose.Channels != Vector3.zero;
    }
}
