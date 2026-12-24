using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct OpposedGrip(Vector3 Fingers, float Across, float Palmar, float ToolTravel, float PalmTilt = 0f);

    // Offline-selected placements. The hand plane mirrors anatomically; the item
    // stays in its native mesh axes and keeps the original working direction.
    private static OpposedGrip? OpposedGripForItem(string gear, bool right) =>
        (gear, right) switch
        {
            ("GEAR_Hatchet", false) => new(new Vector3(0.620f, 0.620f, 0.450f), -0.024f, 0.020f, -0.024f),
            ("GEAR_Hatchet", true) => new(new Vector3(0.620f, 0.620f, 0.450f), 0.012f, 0.010f, 0.000f),
            _ => null,
        };

    private static bool BindOpposedHandleReference(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Vector3 contact, Quaternion itemAxes,
        float scale, bool exactTool, float basePalmNormal = 0f, float palmDepth = 0f)
    {
        if (OpposedGripForItem(gear.name, hand.Right) is not { } grip)
            return false;
        return BindKnifeHandleReference(hand, gear, visual, model,
            contact - Vector3.right * (grip.ToolTravel / scale), itemAxes, exactTool, palmDepth,
            grip.Fingers, basePalmNormal + grip.Palmar, grip.Across, grip.PalmTilt);
    }
}
