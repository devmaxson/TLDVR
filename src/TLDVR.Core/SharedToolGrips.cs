using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindSharedToolGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Bounds? display)
    {
        // Original handle sections and discrete closure variants from Griffprobe.py.
        var (mesh, size, scale) = gear.name switch
        {
            "GEAR_Hatchet" => ("HatchetMesh", new Vector3(.41962f, .02301f, .16699f), 1f),
            "GEAR_Hammer" => ("OBJ_Hammer", new Vector3(1.55784f, .38733f, .69921f), .27f),
            "GEAR_Firestriker" => ("FireStrikerMesh", new Vector3(.24884f, .04702f, .04702f), 1f),
            _ => (null, Vector3.zero, 0f),
        };
        bool firestriker = gear.name == "GEAR_Firestriker";
        if (mesh == null || (firestriker && gear.m_FireStarterItem == null)
            || (gear.transform.lossyScale - Vector3.one * scale).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == mesh)
            || !TryToolGripBounds(gear, display, out var bounds)
            || (bounds.size - size).sqrMagnitude > .018f * .018f)
            return false;

        return BindRecoveredRoundHandle(hand, gear, visual, model);
    }
}
