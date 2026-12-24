using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct FoldedEdge(string Mesh, Vector3 Size, Vector3 Scale, Vector3 Edge,
        float Thickness, bool Reverse, float Pitch = 0f, float PairRoll = 0f, Vector3 AlternateSize = default);

    private static bool BindFoldedEdgeGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, FoldedEdge source)
    {
        bool thick = source.Thickness >= .033f;
        if (BookGripForHand(thick, model, hand.Right) is not { } pose
            || (gear.transform.lossyScale - source.Scale).sqrMagnitude > .018f * .018f)
            return false;

        if (hand.HeldFootwear?.Gear != gear)
        {
            if (!gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == source.Mesh)
                || !TryGetActiveGearLocalVisualBounds(gear, out var actual)
                || ((actual.size - source.Size).sqrMagnitude > .018f * .018f
                    && !HasAlternateLooseBounds(gear.name, actual.size)
                    && (source.AlternateSize == Vector3.zero
                        || (actual.size - source.AlternateSize).sqrMagnitude > .018f * .018f)))
                return false;
        }

        if (gear.name == "GEAR_Carrot")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(.006f, .002f, -.092f), Quaternion.AngleAxis(90f, Vector3.up));
        if (gear.name == "GEAR_Burdock")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.002f, .001f, .159f), Quaternion.AngleAxis(-90f, Vector3.up));
        // The narrow rolled dressing is non-uniformly scaled. These are native
        // root coordinates, not mm in world space. AlignUtilityGrip scales once.
        if (gear.name == "GEAR_HeavyBandage")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.071f, .84f, -.028f),
                Quaternion.AngleAxis(-90f, Vector3.forward));
        if (gear.name == "GEAR_Rope")
        {
            var frame = model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab"
                ? Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal) : BareGripPalmFrame(hand.Right);
            hand.UtilityGrip = new UtilityGripBinding
            {
                Gear = gear, Hand = visual, Channels = new Vector3(.142f, .19f, -.36f),
                ItemCentre = new Vector3(-.059f, .035f, -.193f),
                HandPoint = visual.NativePalmWrist + frame * new Vector3(0f, .100f, .091f),
                HandRotation = frame * Quaternion.Euler(0f, 90f, 90f),
            };
            return true;
        }
        if (gear.name == "GEAR_WolfSkinCape")
            return BindEdgePads(hand, gear, visual, model, new Vector3(0, .080f, -.244f), false, false,
                new Vector3(.12f, .20f, .16f), Quaternion.AngleAxis(19f, Vector3.right));
        if (gear.name is "GEAR_RawMeatWolf" or "GEAR_CookedMeatWolf")
            return BindEdgePads(hand, gear, visual, model,
                new Vector3(gear.name == "GEAR_RawMeatWolf" ? -.066f : -.056f, .020f, .045f), false, false,
                new Vector3(.069f, .149f, .09f), Quaternion.AngleAxis(-90f, Vector3.up));
        if (gear.name is "GEAR_BasicShoes" or "GEAR_LeatherShoes")
            return BindEdgePads(hand, gear, visual, model,
                gear.name == "GEAR_BasicShoes" ? new Vector3(-.032f, .108f, -.134f) : new Vector3(-.041f, .093f, -.147f),
                false, false, new Vector3(.072f, .152f, .108f), Quaternion.AngleAxis(-90f, Vector3.right));
        // For each rigid pair use the facing collars, with the thumb in
        // one opening and fingers in the other. The toes hang to the same
        // side in either hand. No second rotation around the old book datum.
        var collar = gear.name switch
        {
            "GEAR_CombatBoots" => new Vector3(0f, .261f, -.106f),
            "GEAR_DeerSkinBoots" => new Vector3(-.002f, .417f, -.072f),
            "GEAR_InsulatedBoots" => new Vector3(-.015f, .272f, -.075f),
            "GEAR_BasicBoots" => new Vector3(-.012f, .212f, -.068f),
            "GEAR_MinersBoots" => new Vector3(-.026f, .258f, -.121f),
            "GEAR_MuklukBoots" => new Vector3(-.012f, .366f, -.122f),
            "GEAR_SkiBoots" => new Vector3(-.025f, .364f, -.113f),
            "GEAR_WorkBoots" => new Vector3(-.014f, .219f, -.085f),
            _ => Vector3.zero,
        };
        if (collar != Vector3.zero)
            return BindEdgePads(hand, gear, visual, model, collar, false, false, new Vector3(0f, .08f, -.06f),
                Quaternion.LookRotation(hand.Right ? Vector3.left : Vector3.right, Vector3.back));
        if (TryMeasuredEdge(hand, gear, visual, model, exact: false)) return true;

        var correction = Quaternion.AngleAxis(source.PairRoll, Vector3.forward)
            * Quaternion.AngleAxis(source.Pitch, Vector3.right);
        if (source.Reverse) correction *= Quaternion.AngleAxis(180f, Vector3.up);
        if (source.PairRoll != 0f && gear.name != "GEAR_LeatherShoes")
        {
            // Align the neutral carry around the line joining the two cuffs.
            // Both contact points stay fixed as the soles turn below the hand.
            var footwear = HeldFootwearFor(gear.name);
            var axis = footwear.VertexCount > 0
                ? Vector3.Scale(footwear.Translation, source.Scale).normalized : Vector3.right;
            var handFrame = hand.Right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
            var neutral = handFrame * pose.MeshRotation * correction;
            var neutralUp = Quaternion.Inverse(neutral) * Vector3.up;
            if (neutralUp.y < .25f)
            {
                float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, axis),
                    Vector3.ProjectOnPlane(neutralUp, axis), axis);
                correction *= Quaternion.AngleAxis(turn, axis);
            }
        }
        bool negative = model == "fph_barehands_m.prefab" && !hand.Right
            || model == "fph_basicgloves_f.prefab" && hand.Right;
        float across = (negative ? -1f : 1f) * (thick ? .066f : .042f);
        var referenceEdge = new Vector3(across, 0f, thick ? -.148f : -.094f);
        var centre = source.Edge - Quaternion.Inverse(correction)
            * new Vector3(referenceEdge.x / source.Scale.x, 0f, referenceEdge.z / source.Scale.z);
        float opening = Mathf.Clamp((source.Thickness - (thick ? .044f : .017f)) * 4f, -.06f, .14f);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = centre,
            Channels = new Vector3(pose.Channels.x, Mathf.Clamp01(pose.Channels.y - opening),
                Mathf.Clamp01(pose.Channels.z - opening)),
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation * correction,
        };
        return true;
    }
}
