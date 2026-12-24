using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static string StockBowlSource(string gear) => gear switch
    {
        "GEAR_CookedPorridge" or "GEAR_CookedStewPtarmigan" or "GEAR_CookedStewRabbit" or "GEAR_CookedStewTrout"
        or "GEAR_CookedStewVenison" or "GEAR_UncookedPorridge" or "GEAR_UncookedStewPtarmigan"
        or "GEAR_UncookedStewRabbit" or "GEAR_UncookedStewTrout" or "GEAR_UncookedStewVenison"
        or "GEAR_CookedPieFishermans" or "GEAR_CookedPorridgeFruit" or "GEAR_CookedStewMeat"
        or "GEAR_CookedStewVegetables" or "GEAR_UncookedPieFishermans" or "GEAR_UncookedPorridgeFruit"
        or "GEAR_UncookedStewMeat" or "GEAR_UncookedStewVegetables" => "OBJ_Bowl_A_LOD0",
        "GEAR_CookedSoupPotato" or "GEAR_CookedSoupRabbit" or "GEAR_UncookedSoupPotato"
        or "GEAR_UncookedSoupRabbit" or "GEAR_CookedSoupPtarmigan" or "GEAR_UncookedSoupPtarmigan" => "OBJ_Bowl_C_LOD0",
        "GEAR_CookedPancake" or "GEAR_CookedPancakeAcorn" or "GEAR_CookedPancakePeach" => "OBJ_DishPlateC1_Pancake",
        "GEAR_UncookedPancake" or "GEAR_UncookedPancakeAcorn" or "GEAR_UncookedPancakePeach" => "OBJ_Pancake_Pan",
        "GEAR_CookedPieMeat" or "GEAR_CookedPiePredator" => "OBJ_PieMeatBig_LOD0",
        "GEAR_CookedPiePtarmigan" or "GEAR_CookedPieRabbit" or "GEAR_CookedPieVenison" => "OBJ_Food_PieSavory_LOD0",
        "GEAR_CookedPiePeach" or "GEAR_CookedPieRoseHip" => "OBJ_PieFruitGeneric_LOD0",
        "GEAR_CookedPieForagers" => "OBJ_PieVegBig_LOD0",
        "GEAR_UncookedPieMeat" or "GEAR_UncookedPiePredator" => "OBJ_PieMeatBig_PAN_LOD0",
        "GEAR_UncookedPiePtarmigan" or "GEAR_UncookedPieRabbit" or "GEAR_UncookedPieVenison" => "OBJ_PieMeatGeneric_PAN_LOD0",
        "GEAR_UncookedPiePeach" or "GEAR_UncookedPieRoseHip" => "OBJ_PieFruitGeneric_PAN_LOD0",
        "GEAR_UncookedPieForagers" => "OBJ_PieVegBig_PAN_LOD0",
        _ => null,
    };

    private static bool BindBowlGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, string meshName)
    {
        bool pan = meshName == "OBJ_Pancake_Pan";
        bool piePan = meshName is "OBJ_PieMeatBig_PAN_LOD0" or "OBJ_PieMeatGeneric_PAN_LOD0"
            or "OBJ_PieFruitGeneric_PAN_LOD0" or "OBJ_PieVegBig_PAN_LOD0";
        bool flat = pan || piePan || meshName == "OBJ_DishPlateC1_Pancake";
        var sourceSize = meshName switch
        {
            "OBJ_PieMeatBig_LOD0" => new Vector3(.26163f, .04252f, .24697f),
            "OBJ_Food_PieSavory_LOD0" => new Vector3(.12793f, .04547f, .12794f),
            "OBJ_PieFruitGeneric_LOD0" => new Vector3(.18885f, .04343f, .09913f),
            "OBJ_PieVegBig_LOD0" => new Vector3(.349f, .049f, .220f),
            "OBJ_PieMeatBig_PAN_LOD0" => new Vector3(.227f, .033f, .228f),
            "OBJ_PieMeatGeneric_PAN_LOD0" => new Vector3(.240f, .046f, .225f),
            "OBJ_PieFruitGeneric_PAN_LOD0" => new Vector3(.246f, .038f, .200f),
            "OBJ_PieVegBig_PAN_LOD0" => new Vector3(.194f, .035f, .213f),
            _ => flat ? new Vector3(.248f, pan ? .014f : .048f, .243f) : new Vector3(.20f, .058f, .195f),
        };
        if (gear.m_FoodItem == null || !TrySodaCanGrip(model, hand.Right, out var pose)
            || (gear.transform.lossyScale - Vector3.one).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == meshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || (bounds.size - sourceSize).sqrMagnitude > .024f * .024f)
            return false;

        // The reference wrist sets the plate attitude. Only the hand asset
        // changes, including when a basic glove is fitted.
        bool rim = meshName is "OBJ_Bowl_A_LOD0" or "OBJ_Bowl_C_LOD0"
            or "OBJ_DishPlateC1_Pancake" or "OBJ_PieVegBig_LOD0";
        if (rim && !TrySodaCanGrip("fph_barehands_m.prefab", hand.Right, out pose)) return false;
        var rotation = UprightServingRotation(pose.MeshRotation, hand.Right);
        var towardWrist = Quaternion.Inverse(rotation) * -pose.WristOffset;
        var side = Vector3.ProjectOnPlane(towardWrist, Vector3.up).normalized;
        if (side == Vector3.zero) return false;
        float width = Mathf.Min(bounds.size.x, bounds.size.z);
        var contact = bounds.center + side * (.5f * width - Mathf.Min(.038f, width * .22f));
        contact.y = piePan ? bounds.min.y + .40f * bounds.size.y
            : flat ? 0f : bounds.center.y + .32f * bounds.extents.y;
        var channels = flat ? pose.Channels : Vector3.Max(Vector3.zero, pose.Channels - new Vector3(.18f, .14f, .12f));
        if (rim)
        {
            // Thumb on the lip, long fingers underneath. The vegetable pie
            // has an asymmetric crust and no bowl.
            var (dx, dy, pads) = meshName switch
            {
                "OBJ_Bowl_C_LOD0" => (-.017f, .001f, new Vector3(.12f, .29f, .145f)),
                "OBJ_DishPlateC1_Pancake" => (-.010f, .007f, new Vector3(.12f, .30f, .23f)),
                "OBJ_PieVegBig_LOD0" => (-.048f, -.002f, new Vector3(.12f, .20f, .05f)),
                _ => (-.012f, .007f, new Vector3(.12f, .265f, .094f)),
            };
            contact += new Vector3(dx, dy, 0f);
            channels = pads;
            if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            {
                pose = RetargetBareReference(pose with { MeshRotation = rotation }, visual, hand.Right);
                rotation = pose.MeshRotation;
            }
        }
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual,
            ItemCentre = contact,
            Channels = channels,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = rotation,
        };
        return true;
    }

    private static Quaternion UprightServingRotation(Quaternion relativeRotation, bool right)
    {
        // Establish the vessel attitude in the reference controller frame once.
        // The result is a fixed hand-relative rotation for the actual hold.
        var controllerFrame = right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
        var neutral = controllerFrame * relativeRotation;
        var upright = Quaternion.FromToRotation(neutral * Vector3.up, Vector3.up) * neutral;
        return Quaternion.Inverse(controllerFrame) * upright;
    }
}
