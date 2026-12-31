using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct StockToolPose(MeshGripPose Hand, Vector3 ItemPoint);
    private readonly record struct StockCarry(string Mesh, Vector3 Size, Vector3 Point, float Yaw = 0f, float Pitch = 0f);

    private static string PalmCarryMesh(string gear) => gear switch
    {
        "GEAR_Coal" => "GEAR_Coal",
        "GEAR_GoldNugget" => "OBJ_GoldNugget",
        "GEAR_AcornCookedBig" => "OBJ_AcornShelledCooked",
        "GEAR_AcornShelledBig" => "OBJ_AcornShelledUncooked",
        "GEAR_PtarmiganCarcass" => "OBJ_Ptarmigan_Fresh_L_LOD0",
        "GEAR_GunpowderCan" => "OBJ_GunpowderCanMesh",
        "GEAR_CarBattery" => "CarBatteryMesh",
        "GEAR_Crampons" => "OBJ_Crampons_A_LOD0",
        "GEAR_ImprovisedCrampons" => "OBJ_Crampons_B_LOD0",
        "GEAR_HiddenWallCache" or "GEAR_HiddenWallCache2" or "GEAR_HiddenWallCache3" or "GEAR_HiddenWallCache4" => "OBJ_LockBox",
        _ => null,
    };

    private static bool BindPalmCarryGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual, string meshName)
    {
        if (!gear.GetComponentsInChildren<MeshFilter>(false).Any(filter => filter?.sharedMesh?.name == meshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds))
            return false;

        // The entire native cluster rests over the outer palm. Keep its original
        // scale and base orientation while the fingers and thumb steady the rim.
        var support = bounds.center;
        support.y = bounds.min.y;
        var correction = Quaternion.identity;
        // These rigid volumes are too large for a closed fist. Rest the
        // underside on the upturned pads. Pivots remain in unscaled mesh space.
        var (pad, height) = gear.name switch
        {
            "GEAR_HiddenWallCache" or "GEAR_HiddenWallCache2" or "GEAR_HiddenWallCache3" or "GEAR_HiddenWallCache4"
                => (new Vector3(.022f, 0f, -.140f), hand.Right ? .078f : .072f),
            "GEAR_CarBattery" => (new Vector3(hand.Right ? .058f : -.058f, 0f, -.123f), hand.Right ? .078f : .072f),
            "GEAR_PtarmiganCarcass" => (new Vector3(.045f, -.005f, -.045f), hand.Right ? .070f : .064f),
            "GEAR_AcornShelledBig" => (new Vector3(.009f, -.001f, -.064f), .056f),
            "GEAR_AcornCookedBig" => (new Vector3(-.012f, -.013f, -.023f), .056f),
            "GEAR_Coal" => (new Vector3(.065f, -.013f, -.055f), .070f),
            "GEAR_GoldNugget" => (new Vector3(.025f, -.006f, -.124f), .064f),
            "GEAR_Potato" or "GEAR_PotatoCooked" => (new Vector3(-.005f, -.003f, -.055f), .064f),
            "GEAR_StumpRemover" => (new Vector3(0f, 0f, -.056f), .070f),
            "GEAR_Firelog" => (new Vector3(.054f, 0f, 0f), hand.Right ? .078f : .070f),
            _ => (Vector3.zero, 0f),
        };
        if (height > 0f)
        {
            var expected = gear.name is "GEAR_Coal" or "GEAR_GoldNugget" ? .4f : 1f;
            if ((gear.transform.lossyScale - expected * Vector3.one).sqrMagnitude > .018f * .018f) return false;
            // Rounded food sits between the thumb pad and the curved fingers.
            // A wide, flat base needs a slightly tilted support plane instead.
            if (gear.name is "GEAR_Potato" or "GEAR_PotatoCooked" or "GEAR_Coal"
                or "GEAR_StumpRemover" or "GEAR_CarBattery")
                return BindBroadSupport(hand, gear, visual);
            support = pad;
            if (gear.name == "GEAR_Firelog") correction = Quaternion.AngleAxis(90f, Vector3.up);
        }
        bool looseWood = gear.name is "GEAR_Hardwood" or "GEAR_Softwood";
        bool looseCluster = looseWood || gear.name == "GEAR_Acorn";
        if (looseCluster)
        {
            if ((gear.transform.lossyScale - Vector3.one).sqrMagnitude > .018f * .018f)
                return false;
            var size = looseWood ? StockShaftSource(gear.name).Size : FoldedEdgeSource(gear.name).Size;
            if ((bounds.size - size).sqrMagnitude > .020f * .020f)
                return false;
            // Support the joined logs across the palm near their centre of mass.
            if (looseWood)
            {
                support = new Vector3(gear.name == "GEAR_Hardwood" ? .047f : .051f, -.019f, 0f);
                correction = Quaternion.AngleAxis(90f, Vector3.up);
            }
            else support.y -= .009f;
        }
        var channels = gear.name switch
        {
            _ when meshName == "OBJ_LockBox" || gear.name == "GEAR_CarBattery" => new Vector3(0f, 0f, .20f),
            "GEAR_Firelog" => new Vector3(0f, 0f, .19f),
            "GEAR_PtarmiganCarcass" => new Vector3(.02f, .04f, .108f),
            "GEAR_AcornShelledBig" or "GEAR_AcornCookedBig" => new Vector3(.1f, .1f, .07f),
            _ when height > 0f => new Vector3(.02f, .04f, .055f),
            _ when looseWood => new Vector3(0f, 0f, gear.name == "GEAR_Hardwood" ? .21f : .083f),
            "GEAR_Acorn" => new Vector3(.10f, .10f, -.18f),
            _ => new Vector3(.28f, .32f, .24f),
        };
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = channels,
            ItemCentre = support,
            HandPoint = visual.NativePalmWrist + .9f * visual.NativePalmLength * visual.NativePalmAlong
                + (height > 0f ? height : looseWood ? (hand.Right ? .044f : .037f) : .014f) * visual.NativePalmNormal,
            HandRotation = Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal) * correction,
        };
        return true;
    }

    private static bool IsPackedStockBedroll(GearItem gear) =>
        gear.name is "GEAR_BedRoll" or "GEAR_BedRoll_Down" or "GEAR_BearSkinBedRoll"
        && gear.m_Bed is { } bed && bed.m_BedRollMesh != null && bed.m_BedRollMesh.activeInHierarchy
        && (bed.m_BedRollPlacedMesh == null || !bed.m_BedRollPlacedMesh.activeInHierarchy);

    private static StockCarry StockCarrySource(string gear) => gear switch
    {
        "GEAR_MooseHideBag" => new("OBJ_MooseHideBag_uv", new(.40480f, .56932f, .60752f), new(-.130f, .195f, .365f)),
        "GEAR_TechnicalBackpack" => new("OBJ_TechnicalBackpack_lod0", new(.53249f, .76861f, .38040f), new(.100f, .438f, .192f), Pitch: -79f),
        "GEAR_BedRoll" => new("BedRollMesh", new(.49345f, .39492f, 1.00599f), new(.022f, .387f, .197f)),
        "GEAR_BedRoll_Down" => new("BedRollDown", new(.60979f, .45381f, 1.00653f), new(.023f, .400f, .205f)),
        "GEAR_BearSkinBedRoll" => new("BearSkinBedRollMesh", new(.59800f, .44757f, 1.08385f), new(.023f, .404f, .205f)),
        "GEAR_RifleScabbardA" => new("CLTH_ACC_RifleScabbardA_FOLD", new(.39450f, .10565f, .75024f), new(-.035f, .023f, .116f)),
        "GEAR_EarMuffs" => new("Mesh", new(.18309f, .09481f, .24047f), new(.003f, .027f, .124f), Yaw: -90f),
        // The rail is exposed near the center. The rear wrap hides the entire hand.
        "GEAR_Travois" => new("OBJ_TravoisDeconstructed", new(.43314f, .41901f, 3.07107f), new(-.057f, .087f, .020f)),
        _ => StockQuarterCarrySource(gear),
    };

    private static StockCarry StockQuarterCarrySource(string gear) => gear switch
    {
        "GEAR_BearQuarter" or "GEAR_MooseQuarter" => new("OBJ_MeatBag_Bear_LOD0",
            new(.60775f, .75607f, .50295f), new(-.046f, .675f, -.026f)),
        "GEAR_StagQuarter" or "GEAR_WolfQuarter" or "GEAR_TimberwolfQuarter" or "GEAR_CougarQuarter" => new("OBJ_MeatBag_LOD0",
            new(.46042f, .57278f, .38103f), new(-.035f, .510f, -.019f)),
        _ => default,
    };

    private static bool CanGripPortableStockObject(GearItem gear)
    {
        bool portableHarvest = (StockQuarterCarrySource(gear.name).Mesh != null
            || gear.name is "GEAR_RabbitCarcass" or "GEAR_PtarmiganCarcass") && gear.GetComponent<BodyHarvest>() != null;
        bool airlineTray = (gear.name is "GEAR_AirlineFoodChick" or "GEAR_AirlineFoodVeg") && gear.m_FoodItem != null;
        bool battery = gear.name == "GEAR_CarBattery"
            && gear.GetComponentsInChildren<MeshFilter>(false).Any(filter => filter?.sharedMesh?.name == "CarBatteryMesh");
        return (portableHarvest || airlineTray || battery)
            && gear.GetComponentsInChildren<BoxCollider>(false).Any(collider => collider != null
                && collider.enabled && !collider.isTrigger && collider.attachedRigidbody == null);
    }

#if !WINTERMUTE
    private static bool IsPackedStockTravois(GearItem gear) => gear.name == "GEAR_Travois"
        && gear.GetComponent<Il2CppTLD.Gear.TravoisItem>() != null
        && gear.GetComponentsInChildren<MeshFilter>(false).Any(filter => filter?.sharedMesh?.name == "OBJ_TravoisDeconstructed");
#else
    private static bool IsPackedStockTravois(GearItem gear) => false;
#endif

    private static bool BindStockCarryGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, StockCarry source)
    {
        bool band = IsPackedStockBedroll(gear);
        var grasp = band ? TipPinchPose(model, hand.Right) : StockToolPoseForHand("GEAR_JerrycanRusty", model, hand.Right)?.Hand;
        float expectedScale = band && hand.Roll?.Gear == gear ? PackedCarryScale : 1f;
        if (grasp is not { } pose
            || (gear.transform.lossyScale - Vector3.one * expectedScale).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == source.Mesh)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            // The packed original's slanted child inflates the root-space AABB.
            // The original component and active mesh identify this one arrangement.
            || (!IsPackedStockTravois(gear) && (bounds.size - source.Size).sqrMagnitude > .014f * .014f))
            return false;

        if (source.Mesh is "OBJ_MeatBag_LOD0" or "OBJ_MeatBag_Bear_LOD0")
        {
            bool large = source.Mesh == "OBJ_MeatBag_Bear_LOD0";
            return BindEdgePads(hand, gear, visual, model,
                large ? new Vector3(-.090f, .706f, -.050f) : new Vector3(-.063f, .532f, -.038f), false, true,
                large ? new Vector3(.01f, .09f, -.03f) : new Vector3(.015f, .095f, .03f),
                Quaternion.LookRotation(Vector3.left, Vector3.back));
        }
        if (gear.name == "GEAR_TechnicalBackpack")
            return BindEdgePads(hand, gear, visual, model, new Vector3(.113f, .430f, .195f), false, true,
                new Vector3(.145f, .225f, .173f), Quaternion.Euler(90f, 0f, -90f));
        if (gear.name == "GEAR_MooseHideBag")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.128f, .257f, .351f),
                Quaternion.Euler(-90f, 0f, -90f) * Quaternion.AngleAxis(21f, Vector3.right), carry: true);
        if (gear.name == "GEAR_Travois")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.057f, .082f, 0f),
                Quaternion.AngleAxis(90f, Vector3.up));
        if (gear.name == "GEAR_EarMuffs")
            return BindSharedShaft(hand, gear, visual, model, source.Point, Quaternion.identity);
        // The native strap is at the roll's +Y side. Face it back toward the
        // wrist in the pinch frame and keep the long axis across the fingers.
        var correction = band
            ? Quaternion.LookRotation(hand.Right ? Vector3.right : Vector3.left, Vector3.back)
            : Quaternion.Euler(source.Pitch, source.Yaw, 0f);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels,
            ItemCentre = source.Point,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation * correction, ExactToolHandle = true,
        };
        return true;
    }

    private static bool IsStockFlask(string gear) => gear is
        "GEAR_InsulatedFlask_A" or "GEAR_InsulatedFlask_B" or "GEAR_InsulatedFlask_C"
        or "GEAR_InsulatedFlask_D" or "GEAR_InsulatedFlask_E" or "GEAR_InsulatedFlask_F"
        or "GEAR_InsulatedFlask_G";

    private static (string MeshName, Vector3 Size) CupSource(string gear) => gear switch
    {
        "GEAR_CoffeeCup" or "GEAR_AcornCoffeeCup" => ("CoffeeCupMesh", new Vector3(.1682f, .1278f, .1359f)),
        "GEAR_BirchbarkTea" => ("BirchBarkTeaCupMesh", new Vector3(.1582f, .1251f, .1251f)),
        "GEAR_BurdockTea" => ("OBJ_BurdockTea_Mesh", new Vector3(.1556f, .1288f, .1239f)),
        "GEAR_ReishiTea" => ("ReishiTeaCupMesh", new Vector3(.1519f, .1095f, .1239f)),
        "GEAR_RoseHipTea" => ("RosehipTeaCupMesh", new Vector3(.1566f, .1238f, .1239f)),
        "GEAR_GreenTeaCup" or "GEAR_HomeMadeSoup" => ("GreenTeaCupMesh", new Vector3(.1519f, .1095f, .1239f)),
        _ => default,
    };

    private static bool BindStockToolGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model)
    {
        // The seven original finishes share native mesh surfaces at identical scale.
        string gearName = IsStockFlask(gear.name) ? "GEAR_InsulatedFlask_A" : gear.name;
        var cup = CupSource(gearName);
        bool toolbox = gearName is "GEAR_SimpleTools" or "GEAR_HighQualityTools" or "GEAR_WoodworkingTools";
        string qualifiedGrip = cup.MeshName != null ? "GEAR_InsulatedFlask_A"
            : toolbox ? "GEAR_JerrycanRusty" : gearName == "GEAR_Water1000ml" ? "GEAR_Water500ml" : gearName;
        var (meshName, size, scale) = gearName switch
        {
            "GEAR_Hatchet" => ("HatchetMesh", new Vector3(.41962f, .02301f, .16699f), 1f),
            "GEAR_Hammer" => ("OBJ_Hammer", new Vector3(1.55784f, .38733f, .69921f), .27f),
            "GEAR_Water500ml" => ("WaterBottle500mlMesh_LOD0", new Vector3(.08658f, .25072f, .08658f), 1f),
            "GEAR_Water1000ml" => ("WaterBottle1000mlMesh_LOD0", new Vector3(.112f, .302f, .112f), 1f),
            "GEAR_JerrycanRusty" => ("JerrycanMesh", new Vector3(.10989f, .49831f, .31523f), 1f),
            "GEAR_SimpleTools" => ("OBJ_Toolbox_Simple_LOD0", new Vector3(.39314f, .22078f, .19730f), 1f),
            "GEAR_HighQualityTools" => ("OBJ_Toolbox_Pro_LOD0", new Vector3(.39190f, .22061f, .18008f), 1f),
            "GEAR_WoodworkingTools" => ("OBJ_Toolbox_Wood_LOD0", new Vector3(.49668f, .30326f, .22400f), 1f),
            "GEAR_CanOpener" => ("CanOpenerMesh", new Vector3(.08709f, .03064f, .25217f), 1f),
            "GEAR_InsulatedFlask_A" => ("OBJ_InsulatedFlask_LOD0", new Vector3(.13455f, .42918f, .10977f), 1f),
            _ => (cup.MeshName, cup.Size, 1f),
        };
        if (meshName == null || StockToolPoseForHand(qualifiedGrip, model, hand.Right) is not { } pose
            || (gear.transform.lossyScale - Vector3.one * scale).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == meshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || (bounds.size - size).sqrMagnitude > .008f * .008f)
        {
            return false;
        }
        if (gearName == "GEAR_InsulatedFlask_A")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(0f, .364f, 0f),
                Quaternion.AngleAxis(-90f, Vector3.forward));
        if (gearName == "GEAR_CanOpener")
            return BindKnifeHandleReference(hand, gear, visual, model, pose.ItemPoint,
                Quaternion.AngleAxis(hand.Right?-90f:90f, Vector3.up), exactTool: true);

        // All these mugs have their original loop on the negative X side.
        if (cup.MeshName != null)
            return BindRecoveredRoundHandle(hand, gear, visual, model,
                new Vector3(bounds.min.x + (hand.Right ? .008f : .017f),
                    bounds.min.y + .59f * bounds.size.y - (hand.Right ? .006f : .003f), hand.Right ? -.016f : .013f));
        var point = gearName switch
        {
            "GEAR_SimpleTools" => new Vector3(0f, .218f, -.001f),
            "GEAR_HighQualityTools" => new Vector3(.001f, .214f, 0f),
            "GEAR_WoodworkingTools" => new Vector3(.003f, .293f, 0f),
            "GEAR_Water1000ml" => new Vector3(0f, pose.ItemPoint.y > .18f ? .276f : .257f, 0f),
            "GEAR_Hammer" => new Vector3(-.330f, .133f, -.012f),
            _ => pose.ItemPoint,
        };
        if (toolbox || gearName == "GEAR_JerrycanRusty")
            return BindSharedShaft(hand, gear, visual, model, point,
                toolbox ? Quaternion.identity : Quaternion.AngleAxis(90f, Vector3.up), carry: true);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear,
            Hand = visual,
            Channels = pose.Hand.Channels,
            ItemCentre = point,
            HandPoint = visual.NativePalmWrist + pose.Hand.WristOffset,
            HandRotation = pose.Hand.MeshRotation,
            ExactToolHandle = true,
            LegacyHammerCurl = gearName == "GEAR_Hammer",
        };
        return true;
    }

    // Fit against the physical carry section of each stock model.
    private static StockToolPose? StockToolPoseForHand(string gear, string model, bool right) =>
        (gear, model, right) switch
        {
            ("GEAR_CanOpener", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0605908f, 0.0088319f, -0.0674591f),
                    new Quaternion(0.5696914f, 0.4300464f, 0.4563512f, -0.5312770f), new Vector3(0.6192788f, 0.4778692f, 0.3172062f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0600798f, 0.0125531f, 0.0642716f),
                    new Quaternion(-0.5289786f, 0.3813017f, 0.4440574f, 0.6144947f), new Vector3(0.6634128f, 0.4916304f, 0.2379355f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0631214f, 0.0083014f, -0.0589901f),
                    new Quaternion(-0.4665464f, 0.6095262f, 0.4760740f, 0.4291455f), new Vector3(0.6297558f, 0.3648363f, 0.8131821f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0624452f, -0.0017603f, 0.0518125f),
                    new Quaternion(0.3661535f, 0.5524799f, 0.6413094f, -0.3865486f), new Vector3(0.5618668f, 0.4925981f, 0.7320488f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0601573f, 0.0285859f, -0.0696323f),
                    new Quaternion(0.4939109f, 0.3245652f, 0.6963177f, -0.4072482f), new Vector3(0.4916254f, 0.5113420f, 0.7420053f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0066367f, -0.0240254f, 0.1077545f),
                    new Quaternion(-0.4650100f, 0.1096029f, 0.2404035f, 0.8449610f), new Vector3(0.7919062f, 0.7790785f, 0.4439789f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0622936f, 0.0062467f, -0.0565576f),
                    new Quaternion(-0.4774486f, 0.6012232f, 0.4702043f, 0.4352945f), new Vector3(0.6232205f, 0.4324817f, 0.7199226f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_CanOpener", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0594086f, 0.0019281f, 0.0511669f),
                    new Quaternion(-0.4022899f, 0.3000587f, 0.5899104f, 0.6325609f), new Vector3(0.6647508f, 0.5951203f, 0.5513919f)),
                new Vector3(-0.0210000f, 0.0068000f, 0.0680000f)),
            ("GEAR_Hammer", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0567471f, -0.0043234f, -0.0825530f),
                    new Quaternion(0.2870069f, 0.5986748f, 0.4738469f, 0.5785193f), new Vector3(0.1513012f, 0.3312474f, 0.8461254f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0618502f, -0.0147332f, 0.0633775f),
                    new Quaternion(0.5169987f, 0.4181137f, 0.6667598f, 0.3366373f), new Vector3(0.2384652f, 0.4444722f, 0.7664552f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0670826f, 0.0478127f, -0.1032186f),
                    new Quaternion(0.1796317f, -0.1665308f, -0.5299333f, -0.8118932f), new Vector3(0.2628835f, 0.3296512f, 0.9414143f)),
                new Vector3(-0.4518518f, 0.1329630f, -0.0125926f)),
            ("GEAR_Hammer", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0664655f, 0.0231407f, 0.1077489f),
                    new Quaternion(0.0922746f, -0.3360536f, 0.5155630f, 0.7827823f), new Vector3(0.1781662f, 0.3000346f, 0.9101948f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0585554f, -0.0073155f, -0.0856092f),
                    new Quaternion(0.6032567f, 0.7601037f, -0.2299928f, 0.0736691f), new Vector3(0.0610705f, 0.2927969f, 0.8942773f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0668977f, -0.0101961f, 0.0568590f),
                    new Quaternion(0.5659538f, 0.6317878f, 0.5125719f, 0.1334562f), new Vector3(0.2535949f, 0.4659633f, 0.7953986f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0669182f, 0.0263517f, -0.0961593f),
                    new Quaternion(0.7592582f, 0.4685172f, -0.4400079f, -0.1020378f), new Vector3(0.1867454f, 0.2844509f, 0.9479760f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hammer", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0671305f, 0.0364792f, 0.0590479f),
                    new Quaternion(-0.6002049f, -0.5781942f, 0.1687785f, 0.5262694f), new Vector3(0.3561265f, 0.5913022f, 0.9496947f)),
                new Vector3(0.3074074f, 0.1329630f, -0.0022222f)),
            ("GEAR_Hatchet", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0594424f, 0.0045269f, -0.0553384f),
                    new Quaternion(0.7775997f, 0.5956701f, -0.1793262f, 0.0914225f), new Vector3(0.6449600f, 0.3702441f, 0.9055146f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0508036f, -0.0010239f, 0.0490536f),
                    new Quaternion(0.1414466f, -0.2669184f, 0.7380248f, 0.6033795f), new Vector3(0.4190126f, 0.6848728f, 0.4976686f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0598573f, -0.0107917f, -0.0502466f),
                    new Quaternion(0.5888791f, 0.7669329f, -0.1103786f, 0.2298953f), new Vector3(0.3516413f, 0.5749110f, 0.4452589f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0584681f, -0.0209011f, 0.0527514f),
                    new Quaternion(0.1295952f, -0.1261506f, 0.7544390f, 0.6309619f), new Vector3(0.2500988f, 0.6205197f, 0.6359365f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0635343f, 0.0351124f, -0.0632570f),
                    new Quaternion(0.7166701f, 0.6793140f, -0.1467224f, 0.0582150f), new Vector3(0.5980573f, 0.5883737f, 0.5601666f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0503922f, -0.0029871f, 0.0569739f),
                    new Quaternion(0.2504311f, -0.0843495f, 0.7872008f, 0.5572112f), new Vector3(0.4434820f, 0.7731373f, 0.9457895f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0308280f, 0.0134686f, -0.0503159f),
                    new Quaternion(0.6061656f, 0.7794360f, 0.0772561f, 0.1381097f), new Vector3(0.5938356f, 0.8377954f, 0.3327839f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_Hatchet", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0598341f, -0.0013282f, 0.0474262f),
                    new Quaternion(0.1290539f, -0.2191711f, 0.6664326f, 0.7008400f), new Vector3(0.2863038f, 0.7219911f, 0.8599375f)),
                new Vector3(-0.1450000f, 0.0000000f, -0.0320000f)),
            ("GEAR_JerrycanRusty", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0048421f, 0.0469677f, -0.0696815f),
                    new Quaternion(-0.3805122f, 0.6867198f, 0.5144693f, 0.3448880f), new Vector3(0.2444178f, 0.2534762f, 0.2747940f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0487680f, 0.0016200f, 0.0675378f),
                    new Quaternion(-0.3292016f, -0.3174706f, -0.3649243f, 0.8109679f), new Vector3(0.4317674f, 0.8424179f, 0.6680333f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0185965f, -0.0121929f, -0.1132844f),
                    new Quaternion(0.2671352f, 0.7415434f, 0.5999849f, 0.1370045f), new Vector3(0.3592978f, 0.2881068f, 0.9315257f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0617809f, -0.0005929f, 0.0630905f),
                    new Quaternion(-0.3456329f, -0.3088928f, -0.3464372f, 0.8155393f), new Vector3(0.3543027f, 0.6703043f, 0.5594734f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0560492f, 0.0080168f, -0.0559518f),
                    new Quaternion(0.3543536f, 0.7854698f, 0.4214252f, -0.2826156f), new Vector3(0.3672412f, 0.5816635f, 0.8076751f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0591040f, 0.0095919f, 0.0611665f),
                    new Quaternion(-0.3459812f, -0.2841651f, -0.3504052f, 0.8226563f), new Vector3(0.3744572f, 0.5832328f, 0.7086507f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0155772f, 0.0085869f, -0.1137916f),
                    new Quaternion(0.0937611f, 0.8010539f, 0.5224812f, -0.2766494f), new Vector3(0.9143975f, 0.3387558f, 0.3330721f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_JerrycanRusty", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0606114f, 0.0050553f, 0.0536090f),
                    new Quaternion(-0.5316787f, -0.2306553f, -0.2577261f, 0.7731062f), new Vector3(0.7033852f, 0.7219765f, 0.5718151f)),
                new Vector3(0.0000000f, 0.4730000f, 0.0140000f)),
            ("GEAR_Water500ml", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.1106787f, 0.0814095f, -0.0763432f),
                    new Quaternion(0.0335419f, -0.2927541f, 0.1922076f, 0.9360695f), new Vector3(0.1384178f, 0.3949270f, 0.6032293f)),
                new Vector3(-0.0001316f, 0.1252049f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0914929f, 0.0333972f, 0.0727548f),
                    new Quaternion(0.0206027f, 0.7133498f, 0.1786735f, 0.6773355f), new Vector3(0.1331643f, 0.4506244f, 0.6181620f)),
                new Vector3(-0.0001316f, 0.1252049f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0667545f, -0.0070239f, -0.1135300f),
                    new Quaternion(0.1576231f, 0.6821836f, 0.2489063f, 0.6691982f), new Vector3(0.8968801f, 0.6871159f, 0.1543647f)),
                new Vector3(0.0000000f, 0.2230000f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0657750f, -0.0282755f, 0.1125567f),
                    new Quaternion(-0.1125761f, -0.0336978f, 0.2471134f, 0.9618347f), new Vector3(0.8978289f, 0.6069140f, 0.2186451f)),
                new Vector3(0.0000000f, 0.2230000f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.1183272f, 0.0610843f, -0.0945143f),
                    new Quaternion(-0.0683006f, -0.3088529f, 0.3040585f, 0.8986063f), new Vector3(0.0982852f, 0.3638270f, 0.4024984f)),
                new Vector3(-0.0001316f, 0.1252049f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.1201763f, 0.0541871f, 0.0952131f),
                    new Quaternion(0.2789335f, -0.5037402f, 0.1107018f, 0.8100537f), new Vector3(0.0768985f, 0.3728968f, 0.2483457f)),
                new Vector3(-0.0001316f, 0.1252049f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0659443f, -0.0086474f, -0.1039597f),
                    new Quaternion(-0.1432906f, 0.6682412f, 0.1211447f, -0.7198926f), new Vector3(0.9072794f, 0.5085438f, 0.1614943f)),
                new Vector3(0.0000000f, 0.2230000f, 0.0000000f)),
            ("GEAR_Water500ml", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0665304f, -0.0241245f, 0.1116365f),
                    new Quaternion(-0.2410273f, 0.7939551f, -0.0198994f, 0.5578039f), new Vector3(0.8005703f, 0.4883870f, 0.3509341f)),
                new Vector3(0.0000000f, 0.2230000f, 0.0000000f)),
            ("GEAR_InsulatedFlask_A", "fph_basicgloves_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0177492f, 0.0466543f, -0.1063525f),
                    new Quaternion(0.0661024f, 0.7355096f, 0.0036552f, 0.6742720f),
                    new Vector3(0.7545849f, 0.8966612f, 0.1775157f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_basicgloves_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0071541f, 0.0134009f, 0.1018554f),
                    new Quaternion(0.0212184f, -0.0702718f, 0.1834607f, 0.9802825f),
                    new Vector3(0.2063014f, 0.7822569f, 0.9247904f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_barehands_m.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0170286f, 0.0368157f, -0.0749993f),
                    new Quaternion(0.3018643f, 0.4426041f, 0.1157120f, 0.8364151f),
                    new Vector3(0.2622502f, 0.2704343f, 0.8717423f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_barehands_m.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0013489f, 0.0010341f, 0.1039671f),
                    new Quaternion(-0.1428613f, -0.3799752f, 0.0582392f, 0.9120404f),
                    new Vector3(0.4015590f, 0.2601235f, 0.6384780f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_basicgloves_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0468658f, 0.0213127f, -0.0711542f),
                    new Quaternion(0.2275096f, 0.9553695f, 0.1031432f, -0.1577024f),
                    new Vector3(0.9117308f, 0.4998241f, 0.7237077f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_basicgloves_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(-0.0473623f, 0.0216555f, 0.0579860f),
                    new Quaternion(0.3140346f, 0.8914318f, -0.1298322f, 0.2997919f),
                    new Vector3(0.7516227f, 0.5035068f, 0.7813460f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_barehands_f.prefab", false) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0109954f, 0.0023048f, -0.1066275f),
                    new Quaternion(-0.0063044f, 0.3729069f, 0.2458643f, 0.8946795f),
                    new Vector3(0.3420950f, 0.3998883f, 0.7641117f)), new Vector3(-.070f, .165f, 0f)),
            ("GEAR_InsulatedFlask_A", "fph_barehands_f.prefab", true) => new StockToolPose(
                new MeshGripPose(new Vector3(0.0021710f, 0.0242018f, 0.0987989f),
                    new Quaternion(-0.1085845f, -0.3425177f, 0.0325721f, 0.9326468f),
                    new Vector3(0.5800940f, 0.5347776f, 0.8061470f)), new Vector3(-.070f, .165f, 0f)),
            _ => null,
        };
}
