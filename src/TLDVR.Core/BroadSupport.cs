using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // All coordinates in the same anatomical palm frame. Rotation is proper
    // on either hand. A glove changes the frame, never the object's scale.
    private static bool BindBroadSupport(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual)
    {
        bool right = hand.Right;
        var frame = Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal);
        var (centre, offset, pitch, roll, curl) = gear.name switch
        {
            "GEAR_Potato" or "GEAR_PotatoCooked" => (
                new Vector3(-.005f, .060f, 0f),
                right ? new Vector3(-.005f, .111f, .084f) : new Vector3(.024f, .126f, .088f),
                50f, 0f, new Vector3(.03f, .15f, -.38f)),
            "GEAR_Coal" => (new Vector3(.065f, .185f, .020f),
                right ? new Vector3(.013f, .155f, .069f) : new Vector3(.016f, .157f, .088f),
                -6f, right ? 9f : -9f, new Vector3(.07f, .2f, -.28f)),
            "GEAR_StumpRemover" => (Vector3.zero,
                right ? new Vector3(-.001f, .102f, .054f) : new Vector3(.016f, .097f, .054f),
                73f, 0f, new Vector3(.045f, .14f, -.38f)),
            _ => (Vector3.zero, new Vector3(0f, right ? .067f : .068f, .072f),
                -6f, right ? -5f : 5f, new Vector3(0f, 0f, .24f))
        };
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = centre, Channels = curl,
            HandPoint = visual.NativePalmWrist + frame * offset,
            HandRotation = frame * Quaternion.Euler(pitch, 0f, roll),
        };
        return true;
    }
}
