using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct StockFish(string MeshName, Vector3 Size, Vector3 Contact, bool Fillet = false,
        bool OppositeEnd = false, bool OffsetWithBounds = false);

    private static StockFish StockFishSource(string gear) => gear switch
    {
        "GEAR_RawRainbowTrout" => new StockFish("GEAR_RawRainbowTrout",
            new Vector3(.530f, .391f, 1.545f), new Vector3(-.024f, 0f, -.46f)),
        "GEAR_RawCohoSalmon" => new StockFish("GEAR_RawCohoSalmon",
            new Vector3(.550f, .294f, 1.752f), new Vector3(-.0183f, 0f, -.53f)),
        "GEAR_RawLakeWhiteFish" => new StockFish("GEAR_RawLakeWhiteFish",
            new Vector3(.471f, .269f, 1.618f), new Vector3(-.0034f, 0f, -.46f)),
        "GEAR_CookedRainbowTrout" or "GEAR_CookedLakeWhiteFish" or "GEAR_CookedCohoSalmon" or "GEAR_CookedSmallMouthBass"
            => new StockFish("GEAR_CookedLakeWhiteFish", new Vector3(.444f, .162f, .857f),
                new Vector3(-.015f, .045f, -.266f), Fillet: true, OffsetWithBounds: true),
        "GEAR_RawBurbot" => new StockFish("OBJ_RawLakeBurbot", new Vector3(.1515f, .1804f, .6686f),
            new Vector3(0f, .039f, .258f), OppositeEnd: true),
        "GEAR_RawGoldeye" => new StockFish("OBJ_RawLakeGoldeye", new Vector3(.1369f, .1070f, .3606f),
            new Vector3(-.013f, .020f, .094f), OppositeEnd: true),
        "GEAR_RawRedIrishLord" => new StockFish("OBJ_RawRedIrishLord", new Vector3(.2185f, .1979f, .4150f),
            new Vector3(0f, .035f, .113f), OppositeEnd: true),
        "GEAR_RawRockfish" => new StockFish("OBJ_RawCopperFish", new Vector3(.2220f, .1434f, .4191f),
            new Vector3(.024f, .034f, .132f), OppositeEnd: true),
        "GEAR_RawSmallMouthBass" => new StockFish("GEAR_RawSmallMouthBass", new Vector3(.2820f, .1975f, .7676f),
            new Vector3(.057f, .001f, -.249f)),
        "GEAR_CookedBurbot" => new StockFish("GEAR_CookedLakeBurbot", new Vector3(.1514f, .0309f, .3042f),
            new Vector3(-.008f, .012f, .096f), Fillet: true, OppositeEnd: true),
        _ => default,
    };

    private static bool BindFishGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, StockFish fish)
    {
        if (gear.m_FoodItem == null || !TryGranolaBarGrip(model, hand.Right, out var pose)
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == fish.MeshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || ((bounds.size - fish.Size).sqrMagnitude > .018f * .018f && !HasAlternateLooseBounds(gear.name, bounds.size)))
            return false;

        // Match the native tail section independently of any cooked child.
        var (tail, turn, scale) = gear.name switch
        {
            "GEAR_RawBurbot" => (new Vector3(0f, .031f, .312f), 90f, 1f),
            "GEAR_RawRedIrishLord" => (new Vector3(0f, .039f, .137f), 90f, 1f),
            "GEAR_RawRockfish" => (new Vector3(.024f, .034f, .137f), 90f, 1f),
            "GEAR_RawLakeWhiteFish" => (new Vector3(-.004f, 0f, -.441f), -90f, .35f),
            "GEAR_RawGoldeye" => (new Vector3(-.012f, .018f, .103f), 90f, 1f),
            _ => (Vector3.zero, 0f, 0f),
        };
        if (scale > 0f && ((hand.PreviewScale ?? gear.transform.lossyScale) - Vector3.one * scale).sqrMagnitude < .01f * .01f)
            return BindSharedShaft(hand, gear, visual, model, tail, Quaternion.AngleAxis(turn, Vector3.up));
        var cookedScale = gear.name switch
        {
            "GEAR_CookedRainbowTrout" or "GEAR_CookedLakeWhiteFish" => new Vector3(.35f, .35f, .38f),
            "GEAR_CookedCohoSalmon" => new Vector3(.35f, .35f, .41f),
            "GEAR_CookedSmallMouthBass" => Vector3.one * .30f,
            _ => Vector3.zero,
        };
        if (cookedScale != Vector3.zero && (gear.transform.lossyScale - cookedScale).sqrMagnitude <= .008f * .008f
            && TryMeasuredEdge(hand, gear, visual, model, exact: false)) return true;

        // The narrow flat tail section and the tapered end of the fillet
        // occupy the same authored channels as the wrapped narrow-item grip.
        // A stock fillet variant has an offset mesh under its native root.
        var point = fish.OffsetWithBounds ? fish.Contact + bounds.center - new Vector3(0f, .075f, 0f) : fish.Contact;
        var rotation = pose.MeshRotation;
        if (!fish.Fillet)
        {
            // Use the canonical controller frame so the raw fish points down
            // from its tail. A half-turn in the pinch plane preserves the pads
            // and stays fixed when the tracked wrist moves or the item transfers.
            var controllerFrame = hand.Right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
            if ((controllerFrame * rotation * Vector3.forward).y > .12f)
                rotation *= Quaternion.AngleAxis(180f, Vector3.up);
        }
        if (fish.OppositeEnd) rotation *= Quaternion.AngleAxis(180f, Vector3.up);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = point,
            Channels = pose.Channels,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = rotation,
        };
        return true;
    }
}
