using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindCookwareGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model)
    {
        bool skillet = gear.name == "GEAR_Skillet";
        string body = skillet ? "OBJ_Skillet" : "MetalPotMesh";
        if (gear.GetComponent<CookingPotItem>() == null
            || (gear.transform.lossyScale - Vector3.one).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == body))
            return false;

        // The long skillet handle points diagonally down the native pan model.
        // Only the original rigid handle supplies the anchor, even when the pan is filled.
        if (skillet)
        {
            if (!BindKnifeHandleReference(hand, gear, visual, model,
                new Vector3(-.263f, .0606f, -.159f), Quaternion.AngleAxis(30f, Vector3.up), exactTool: false))
                return false;
            var grip = hand.UtilityGrip;
            // Roll the pan around the gripped handle so its open side faces up
            // in the reference wrist attitude. The handle axis stays in the grip.
            var wrist = hand.Right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
            var neutral = wrist * grip.HandRotation;
            var axis = neutral * new Vector3(.8660254f, 0f, .5f);
            var servingUp = Vector3.ProjectOnPlane(Vector3.up, axis);
            var roll = Vector3.SignedAngle(neutral * Vector3.up, servingUp, axis);
            grip.HandRotation = Quaternion.Inverse(wrist) * Quaternion.AngleAxis(roll, axis) * neutral;
            return true;
        }

        // The two horizontal loops are tangential, not radial. Use the
        // narrow carrying grip and leave room for the wall inside the loop.
        var flat = Quaternion.AngleAxis(29f, Vector3.up);
        var point = Quaternion.Inverse(flat) * new Vector3(-.145f, .103f, hand.Right ? .006f : -.009f);
        return BindSharedShaft(hand, gear, visual, model, point,
            Quaternion.AngleAxis(hand.Right ? -90f : 90f, Vector3.up) * flat, carry: true);
    }
}
