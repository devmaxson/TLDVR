using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct StockShaft(string MeshName, Vector3 Size, Vector3 Contact, float Turn = 90f,
        float Scale = 1f, float Pitch = 0f);

    private static StockShaft StockShaftSource(string gear) => gear switch
    {
        "GEAR_Stick" => new StockShaft("BranchB_LOD0", new Vector3(.1860f, .0819f, .8571f),
            new Vector3(.0111f, -.0063f, -.020f)),
        "GEAR_BirchSapling" or "GEAR_BirchSaplingDried" => new StockShaft(
            gear == "GEAR_BirchSapling" ? "OBJ_BirchSaplingStick" : "OBJ_BirchSaplingDried",
            new Vector3(.1065f, .0933f, .7017f), new Vector3(.011f, .021f, -.160f), 82f),
        "GEAR_MapleSapling" or "GEAR_MapleSaplingDried" => new StockShaft(
            gear == "GEAR_MapleSapling" ? "OBJ_MapleSaplingStick" : "OBJ_MapleSaplingDried",
            new Vector3(.1292f, .1329f, .6962f), new Vector3(.0374f, .0547f, .190f), -90f),
        "GEAR_CattailStalk" => new StockShaft("CatTailStalksMesh", new Vector3(.17548f, .03428f, .49003f),
            new Vector3(.016f, .015f, -.039f), 50f),
        "GEAR_CattailPlant" => new StockShaft("CatTailShrubBaseMesh", new Vector3(.35755f, 1.91802f, .28169f),
            new Vector3(-.028f, .335f, .048f), Pitch: 90f),
        "GEAR_Tinder" => new StockShaft("TinderHayMesh", new Vector3(.08005f, .04572f, .32768f),
            new Vector3(0f, .022f, 0f)),
        "GEAR_Hardwood" => new StockShaft("HardwoodBundleMesh", new Vector3(.212f, .149f, .744f),
            new Vector3(.069f, .089f, -.190f)),
        "GEAR_Softwood" => new StockShaft("SoftwoodBundleMesh", new Vector3(.234f, .112f, .748f),
            new Vector3(.084f, .055f, -.177f)),
        "GEAR_CattailTinder" => new StockShaft("CatTailTinderMesh", new Vector3(.360f, .072f, .115f),
            new Vector3(.090f, .036f, -.013f), 9f),
        "GEAR_Firelog" => new StockShaft("FirelogMesh", new Vector3(.11970f, .098f, .45013f),
            new Vector3(.012f, .042f, 0f)),
        "GEAR_TrainBrakeLever" => new StockShaft("OBJ_Locomotive_BrakeLever_A", new Vector3(.27652f, .05437f, .05846f),
            new Vector3(-.175f, -.007f, .001f), 0f),
        "GEAR_TrainThrottleLever" => new StockShaft("OBJ_Locomotive_GearLever_A", new Vector3(.47332f, .22237f, .11448f),
            new Vector3(.168f, .003f, -.057f), 180f),
        "GEAR_ReclaimedWoodB" => new StockShaft("ChairWoodDamagedMesh", new Vector3(.30490f, .28710f, .63230f),
            new Vector3(.104f, .082f, .278f)),
        "GEAR_HatchWheel" => new StockShaft("OBJ_HatchWheel_LOD0", new Vector3(.83135f, .18587f, .81025f),
            new Vector3(0f, .069f, .376f), 0f),
        "GEAR_BoltCutters" => new StockShaft("BoltCuttersMesh", new Vector3(.7680f, .0269f, .2300f),
            new Vector3(-.311f, .013f, .091f), -5.4f),
        "GEAR_RifleCleaningKit" => new StockShaft("OBJ_RifleCleaningKit_LOD0", new Vector3(.11533f, .08225f, .33574f),
            new Vector3(.024f, .032f, -.050f), -90f),
        "GEAR_Vice" => new StockShaft("OBJ_ViceDeskA", new Vector3(.44865f, .14618f, .38193f),
            new Vector3(-.1623f, .0603f, .132f), -90f),
        "GEAR_SurvivalElevatorCrank" => new StockShaft("GEO_ElevatorCrank", new Vector3(.5000f, .0945f, .4560f),
            new Vector3(-.214f, .039f, .251f)),
        "GEAR_TipUp" => new StockShaft("OBJ_Tipup_Crafted", new Vector3(.8609f, .0433f, .2390f),
            new Vector3(.263f, .015f, -.031f), 180f),
        "GEAR_Snare" => new StockShaft("SnareMesh", new Vector3(.8094f, .1002f, .3530f),
            new Vector3(-.311f, .013f, -.112f), 19f),
        "GEAR_MagnifyingLens" => new StockShaft("MagnifyingGlassMesh1", new Vector3(.1370f, .0215f, .2517f),
            new Vector3(-.001f, .010f, .068f), -90f),
        "GEAR_Fuse" => new StockShaft("OBJ_Fuse_Live", new Vector3(.0544f, .0336f, .1285f),
            new Vector3(-.0057f, .0165f, .002f), 90f, 2f),
        "GEAR_KnifeImprovised" => new StockShaft("OBJ_KnifeImprovised", new Vector3(1.1032f, .2657f, .3102f),
            new Vector3(-.235f, .062f, -.009f), 0f, .22f),
        "GEAR_CougarClawKnife" => new StockShaft("CougarClawKnifeMesh", new Vector3(.2319f, .0192f, .0834f),
            new Vector3(-.052f, .012f, .006f), 0f, 1.2f),
        "GEAR_SurvivalKnife" => new StockShaft("SurvivalKnifeMesh", new Vector3(.2941f, .0212f, .0817f),
            new Vector3(-.067f, .015f, -.002f), 0f),
        "GEAR_Charcoal" => new StockShaft("GEAR_Charcoal", new Vector3(.52012f, .22567f, .23814f),
            new Vector3(.240f, .087f, .017f), 0f, .4f),
        "GEAR_RabbitCarcass" => new StockShaft("OBJ_Rabbit_Fresh_R", new Vector3(.40215f, .15084f, .49786f),
            new Vector3(.218f, .057f, .274f), 25f, 1.5f),
        "GEAR_Tale2SecurityChiefBones" or "GEAR_TraderWyattBones" or "GEAR_TraderWyattBonesNote"
            => new StockShaft("OBJ_BonesHumanPileA_LOD0", new Vector3(1.59997f, .24760f, .54190f),
                new Vector3(.105f, .055f, -.038f), 0f, 1.25f),
        _ => default,
    };

    private static bool BindStockShaftGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, StockShaft shaft)
    {
        if ((gear.transform.lossyScale - Vector3.one * shaft.Scale).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == shaft.MeshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || ((bounds.size - shaft.Size).sqrMagnitude > .020f * .020f && !HasAlternateLooseBounds(gear.name, bounds.size)))
            return false;
        var correction = Quaternion.AngleAxis(shaft.Turn, Vector3.up) * Quaternion.AngleAxis(shaft.Pitch, Vector3.right);
        if (gear.name is "GEAR_TraderWyattBones" or "GEAR_TraderWyattBonesNote" or "GEAR_Tale2SecurityChiefBones")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.808f, .006f, -.014f), Quaternion.identity);
        if (gear.name == "GEAR_Charcoal")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(.156f, .085f, .011f), Quaternion.identity);
        if (gear.name == "GEAR_CattailPlant")
            return BindSharedShaft(hand, gear, visual, model, shaft.Contact, Quaternion.AngleAxis(-94f, Vector3.forward));
        if (gear.name is "GEAR_Fuse" or "GEAR_CattailTinder")
            return BindSharedShaft(hand, gear, visual, model, shaft.Contact, correction);
        if (gear.name == "GEAR_ReclaimedWoodB")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(.104f, .063f, .170f),
                Quaternion.Euler(-4f, -90f, 0f));
        if (gear.name == "GEAR_Snare")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.334f, .023f, -.119f),
                Quaternion.AngleAxis(-5f, Vector3.forward));
        if (gear.name == "GEAR_Stick")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(-.031f, 0f, .194f),
                Quaternion.AngleAxis(101f, Vector3.up));
        if (gear.name is "GEAR_RifleCleaningKit" or "GEAR_Vice")
            return BindKnifeHandleReference(hand, gear, visual, model, shaft.Contact, correction, exactTool: false);
        if (gear.name is "GEAR_TrainBrakeLever" or "GEAR_TrainThrottleLever" or "GEAR_TipUp"
            or "GEAR_BoltCutters" or "GEAR_MagnifyingLens" or "GEAR_HatchWheel" or "GEAR_SurvivalElevatorCrank"
            or "GEAR_BirchSapling" or "GEAR_BirchSaplingDried" or "GEAR_CattailStalk" or "GEAR_Tinder"
            or "GEAR_MapleSapling" or "GEAR_MapleSaplingDried" or "GEAR_RabbitCarcass")
            return BindSharedShaft(hand, gear, visual, model, shaft.Contact, correction);
        return BindRoundShaftGrip(hand, gear, visual, model, shaft.Contact, correction);
    }
}
