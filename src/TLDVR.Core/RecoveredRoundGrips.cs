using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindRecoveredRoundHandle(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Vector3? cupLoop = null)
    {
        var (pose, contact) = RoundReference(cupLoop.HasValue ? "cup" : gear.name, hand.Right, cupLoop);
        if (gear.name == "GEAR_Hatchet")
        {
            contact = new Vector3(-.119f, 0f, -.036f);
            pose = pose with { MeshRotation = pose.MeshRotation * Quaternion.AngleAxis(-16f, Vector3.up) };
        }
        if (cupLoop.HasValue) pose = pose with { Channels = new Vector3(.55f, .47f, .21f) };
        if (pose.Channels == Vector3.zero) return false;
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);

        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels, ItemCentre = contact,
            HandPoint = visual.NativePalmWrist + pose.WristOffset, HandRotation = pose.MeshRotation,
            ExactToolHandle = gear.name != "GEAR_Firestriker",
        };
        return true;
    }

    private static bool BindSharedShaft(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Vector3 point, Quaternion correction, bool carry = false)
    {
        // Preserve the item's own axes and calibrated pivot. Reuse an existing
        // narrow, medium or large opening instead of the old hammer thumb.
        string family = gear.name switch
        {
            _ when IsStockFlask(gear.name) => "GEAR_Hammer",
            "GEAR_EmergencyStim" or "GEAR_MagnifyingLens" or "GEAR_BoltCutters"
                or "GEAR_CattailStalk" or "GEAR_CookingPot" or "GEAR_SimpleTools" or "GEAR_HighQualityTools"
                or "GEAR_WoodworkingTools" or "GEAR_EarMuffs" or "GEAR_MooseHideBag"
                or "GEAR_RawRedIrishLord" or "GEAR_RawRockfish" or "GEAR_RawLakeWhiteFish"
                or "GEAR_RawGoldeye" or "GEAR_RabbitCarcass" => "GEAR_Hatchet",
            "GEAR_Burdock" or "GEAR_HatchWheel" or "GEAR_SurvivalElevatorCrank" or "GEAR_Tinder" or "GEAR_BottleVitaminC" or "GEAR_HeavyBandage" or "GEAR_Travois" => "GEAR_Firestriker",
            "GEAR_Tale2SecurityChiefBones" or "GEAR_TraderWyattBones" or "GEAR_TraderWyattBonesNote" => "GEAR_Hatchet",
            "GEAR_Rope" or "GEAR_ReclaimedWoodB"
                or "GEAR_Charcoal" or "GEAR_CattailTinder" or "GEAR_BottleAntibiotics"
                or "GEAR_BottlePainKillers" or "GEAR_BottleHydrogenPeroxide" => "GEAR_Hammer",
            _ => "GEAR_HatchetImprovised",
        };
        var pose = RoundReference(family, hand.Right).Pose;
        var roll = Quaternion.identity;
        if (carry)
        {
            // Keep the case below the handle at a neutral wrist. Only roll
            // around its shaft, never rotate the tracked hand.
            var wrist = hand.Right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
            var up = Quaternion.Inverse(wrist * pose.MeshRotation) * Vector3.up;
            roll = Quaternion.AngleAxis(Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg, Vector3.right);
        }
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);
        var channels = gear.name switch
        {
            "GEAR_CattailTinder" => new Vector3(.072f, .09f, -.50f),
            "GEAR_Burdock" => new Vector3(.227f, .25f, -.06f),
            "GEAR_BottleAntibiotics" or "GEAR_BottlePainKillers" => new Vector3(.185f, .18f, -.21f),
            _ when IsStockFlask(gear.name) => new Vector3(.076f, .088f, -.50f),
            "GEAR_BottleHydrogenPeroxide" => new Vector3(.067f, .070f, -.50f),
            "GEAR_Charcoal" => new Vector3(.113f, .113f, -.43f),
            "GEAR_HatchWheel" => new Vector3(.19f, .18f, -.21f),
            "GEAR_SurvivalElevatorCrank" => new Vector3(.202f, .21f, -.12f),
            "GEAR_BoltCutters" => new Vector3(.41f, .40f, .14f),
            "GEAR_TrainBrakeLever" => new Vector3(.403f, .4f, .10f),
            "GEAR_MagnifyingLens" => new Vector3(.55f, .53f, .195f),
            "GEAR_JerrycanRusty" => new Vector3(.34f, .34f, .084f),
            "GEAR_Travois" => new Vector3(.254f, .306f, -.048f),
            "GEAR_MooseHideBag" => new Vector3(.479f, .493f, .13f),
            "GEAR_HeavyBandage" => new Vector3(.262f, .315f, -.05f),
            "GEAR_BottleVitaminC" => new Vector3(.24f, .275f, -.052f),
            "GEAR_Rope" => new Vector3(.115f, .143f, -.46f),
            "GEAR_ReclaimedWoodB" => new Vector3(.095f, .098f, -.48f),
            "GEAR_Snare" => new Vector3(.325f, .33f, .041f),
            "GEAR_Tale2SecurityChiefBones" or "GEAR_TraderWyattBones" or "GEAR_TraderWyattBonesNote"
                => new Vector3(.532f, .55f, .18f),
            "GEAR_CattailPlant" => new Vector3(.435f, .48f, .12f),
            "GEAR_Stick" => new Vector3(.353f, .401f, .045f),
            _ when carry => new Vector3(.57f, .55f, .21f),
            _ => pose.Channels,
        };
        float clearance = gear.name switch
        {
            _ when IsStockFlask(gear.name) => .008f,
            "GEAR_BottleHydrogenPeroxide" => .010f,
            "GEAR_Rope" or "GEAR_Charcoal" or "GEAR_CattailTinder" => .007f,
            _ => 0f,
        };
        var normal = visual.NativePalmNormal;
        if (clearance > 0f && model is "fph_barehands_m.prefab" or "fph_barehands_f.prefab")
            normal = BareGripPalmFrame(hand.Right) * Vector3.up;
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = channels, ItemCentre = point,
            HandPoint = visual.NativePalmWrist + pose.WristOffset + clearance * normal,
            HandRotation = pose.MeshRotation * roll * correction, ExactToolHandle = carry || gear.name == "GEAR_EarMuffs",
        };
        return true;
    }

    private static (MeshGripPose Pose, Vector3 Contact) RoundReference(string profile, bool right, Vector3? cupLoop = null) =>
        (profile, right) switch
        {
            ("GEAR_Hammer", false) => (
                new MeshGripPose(new Vector3(-0.0458734f, 0.0083058f, -0.1000120f),
                    new Quaternion(0.2892302f, -0.1611760f, -0.6114050f, -0.7187156f), new Vector3(0.1360000f, 0.1360000f, -0.4200000f)),
                new Vector3(-0.4629630f, 0.1328500f, -0.0128205f)),
            ("GEAR_Hammer", true) => (
                new MeshGripPose(new Vector3(-0.0482448f, -0.0075876f, 0.0951842f),
                    new Quaternion(0.7350224f, 0.5724966f, 0.2851857f, -0.2250753f), new Vector3(0.1350000f, 0.1350000f, -0.4200000f)),
                new Vector3(-0.4629630f, 0.1328500f, -0.0128205f)),
            ("GEAR_Firestriker", false) => (
                new MeshGripPose(new Vector3(-0.0403238f, 0.0076402f, -0.0996675f),
                    new Quaternion(-0.0621085f, 0.3615733f, 0.5884415f, 0.7205164f), new Vector3(0.2400000f, 0.2400000f, 0.0000000f)),
                new Vector3(-0.0540000f, 0.0235090f, 0.0000000f)),
            ("GEAR_Firestriker", true) => (
                new MeshGripPose(new Vector3(-0.0426620f, -0.0077723f, 0.0947869f),
                    new Quaternion(-0.6703903f, -0.6417908f, -0.2596027f, 0.2669981f), new Vector3(0.2400000f, 0.2400000f, 0.0000000f)),
                new Vector3(-0.0540000f, 0.0235090f, 0.0000000f)),
            ("GEAR_Hatchet", false) => (
                new MeshGripPose(new Vector3(-0.0312759f, 0.0066128f, -0.1011093f),
                    new Quaternion(0.6842441f, 0.6834655f, -0.1354515f, 0.2152622f), new Vector3(0.4860000f, 0.4860000f, 0.1550000f)),
                new Vector3(-0.1140000f, 0.0000000f, -0.0380000f)),
            ("GEAR_Hatchet", true) => (
                new MeshGripPose(new Vector3(-0.0335550f, -0.0082732f, 0.0961333f),
                    new Quaternion(0.1827230f, -0.2536237f, 0.6609596f, 0.6822168f), new Vector3(0.4860000f, 0.4860000f, 0.1550000f)),
                new Vector3(-0.1140000f, 0.0000000f, -0.0380000f)),
            ("GEAR_HatchetImprovised", false) => (
                new MeshGripPose(new Vector3(-0.0363598f, 0.0071647f, -0.0994215f),
                    new Quaternion(0.6681478f, 0.6813581f, -0.1723020f, 0.2442166f), new Vector3(0.3030000f, 0.3030000f, 0.0360000f)),
                new Vector3(-0.5700000f, 0.0000000f, -0.0181800f)),
            ("GEAR_HatchetImprovised", true) => (
                new MeshGripPose(new Vector3(-0.0386742f, -0.0079042f, 0.0945031f),
                    new Quaternion(0.2161418f, -0.2855570f, 0.6472965f, 0.6728649f), new Vector3(0.3030000f, 0.3030000f, 0.0360000f)),
                new Vector3(-0.5700000f, 0.0000000f, -0.0181800f)),
            ("cup", false) => (
                new MeshGripPose(new Vector3(-0.0376977f, 0.0151818f, -0.1274025f),
                    new Quaternion(0.1633491f, 0.6405078f, 0.1419972f, 0.7368199f), new Vector3(0.4800000f, 0.4800000f, 0.1200000f)),
                cupLoop.GetValueOrDefault()),
            ("cup", true) => (
                new MeshGripPose(new Vector3(-0.0404989f, -0.0036700f, 0.1232736f),
                    new Quaternion(-0.1633491f, -0.6405078f, 0.1419972f, 0.7368199f), new Vector3(0.4800000f, 0.4800000f, 0.1200000f)),
                cupLoop.GetValueOrDefault()),
            _ => (default, Vector3.zero),
        };
}
