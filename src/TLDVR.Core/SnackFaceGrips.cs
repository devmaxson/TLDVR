using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static MeshGripPose NarrowFaceReference(bool right) => right switch
    {
        false => new MeshGripPose(new Vector3(-0.0370634f, 0.0102405f, -0.0983994f),
                    new Quaternion(0.4881459f, 0.0090477f, -0.0505591f, 0.8712494f), new Vector3(0.3800000f, 0.3800000f, 0.1140000f)),
        true => new MeshGripPose(new Vector3(-0.0396185f, -0.0047865f, 0.0938800f),
                    new Quaternion(0.9015386f, -0.0280539f, 0.0023474f, 0.4317820f), new Vector3(0.3800000f, 0.3800000f, 0.1140000f)),
    };

    private static bool BindSnackFaceGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Bounds bounds, float scale)
    {
        // Keep the grasp at the unopened end of the wrapper, using the
        // actual faces for thumb and finger support.
        var (pose, depth) = (gear.name, hand.Right) switch
        {
            ("GEAR_EnergyBar", _) => (NarrowFaceReference(hand.Right), .034f),
            ("GEAR_CandyBar", false) => (
                new MeshGripPose(new Vector3(-0.0419540f, 0.0108560f, -0.0997046f),
                    new Quaternion(0.4877418f, 0.0218228f, -0.0733484f, 0.8696273f), new Vector3(0.3900000f, 0.3000000f, 0.0600000f)),
                0.0340000f),
            ("GEAR_CandyBar", true) => (
                new MeshGripPose(new Vector3(-0.0445359f, -0.0047236f, 0.0952273f),
                    new Quaternion(0.9004953f, -0.0516438f, 0.0136493f, 0.4315726f), new Vector3(0.3900000f, 0.3000000f, 0.0600000f)),
                0.0340000f),
            ("GEAR_GranolaBar", false) => (
                new MeshGripPose(new Vector3(-0.0419540f, 0.0108560f, -0.0997046f),
                    new Quaternion(0.4877418f, 0.0218228f, -0.0733484f, 0.8696273f), new Vector3(0.3900000f, 0.3000000f, 0.0600000f)),
                0.0340000f),
            ("GEAR_GranolaBar", true) => (
                new MeshGripPose(new Vector3(-0.0445359f, -0.0047236f, 0.0952273f),
                    new Quaternion(0.9004953f, -0.0516438f, 0.0136493f, 0.4315726f), new Vector3(0.3900000f, 0.3000000f, 0.0600000f)),
                0.0340000f),
            _ => (default, 0f),
        };
        if (depth == 0f) return false;
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);

        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels,
            ItemCentre = bounds.center + Vector3.forward * (bounds.extents.z - depth / scale),
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation,
        };
        return true;
    }
}
