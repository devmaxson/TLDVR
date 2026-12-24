using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindClosedBookFaceGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Vector3 centre, Vector3 size, bool hardback)
    {
        // One hold per closed shape. Thumb and fingers sit on the two cover
        // faces at the short edge, while the rest of the cover stays visible.
        var (pose, inset) = ClosedCoverReference(hardback, hand.Right);
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);

        // The text on this shared mesh is at the negative-Z end.
        bool title = gear.name is "GEAR_BookCarcassHarvesting" or "GEAR_BookCooking"
            or "GEAR_BookFireStarting" or "GEAR_BookGunsmithing" or "GEAR_BookRevolverFirearm";
        float edge = inset - size.z * .5f;
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels,
            ItemCentre = centre + Vector3.forward * (title ? -edge : edge),
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = title ? pose.MeshRotation * Quaternion.AngleAxis(180f, Vector3.up) : pose.MeshRotation,
            ExactToolHandle = true,
        };
        return true;
    }

    private static (MeshGripPose Pose, float Inset) ClosedCoverReference(bool hardback, bool right) =>
        (hardback, right) switch
        {
            (true, false) => (new MeshGripPose(new Vector3(-0.0541905f, 0.0264368f, -0.1397269f),
                new Quaternion(-0.3401458f, 0.8506423f, 0.3409205f, -0.2109071f), new Vector3(0.0000000f, 0.0800000f, 0.0013333f)), 0.0100000f),
            (true, true) => (new MeshGripPose(new Vector3(-0.0574609f, 0.0116814f, 0.1395941f),
                new Quaternion(-0.3165651f, -0.2436581f, 0.2997253f, 0.8663613f), new Vector3(0.0000000f, 0.0800000f, 0.0013333f)), 0.0100000f),
            (false, false) => (new MeshGripPose(new Vector3(-0.0609111f, 0.0230179f, -0.1362974f),
                new Quaternion(-0.4273739f, 0.8244639f, 0.3380648f, -0.1527189f), new Vector3(0.0900000f, 0.1600000f, 0.0320000f)), 0.0180000f),
            (false, true) => (new MeshGripPose(new Vector3(-0.0660905f, 0.0104964f, 0.1317272f),
                new Quaternion(-0.2095185f, -0.4356435f, 0.2106357f, 0.8496760f), new Vector3(0.1800000f, 0.0000000f, 0.0320000f)), 0.0180000f),
        };
}
