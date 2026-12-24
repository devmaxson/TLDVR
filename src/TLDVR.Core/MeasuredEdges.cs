using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One closed-cover pose. The sampled point is already in item space:
    // do not subtract a second book-sized datum. Width is the material
    // between the pads at this edge, not the height of the whole object.
    // Offline samples from kantenpruefung.py on the installed 2.61 meshes.
    private static bool TryMeasuredEdge(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, bool exact)
    {
        // A shallow pinch on the loose cuff and on the sloping paper edge.
        if (gear.name is "GEAR_BasicWinterCoat" or "GEAR_Tale3RudigerNote1" or "GEAR_Tale3RudigerNote2" or "GEAR_Tale3RudigerNote3")
        {
            bool cuff = gear.name == "GEAR_BasicWinterCoat";
            return BindEdgePads(hand, gear, visual, model,
                cuff ? new Vector3(0f, .023f, -.256f) : new Vector3(.036f, .004f, -.119f),
                false, exact, new Vector3(.161f, .242f, .216f),
                Quaternion.AngleAxis(cuff ? 0f : 9f, Vector3.right));
        }
        var (point, width, reverse) = gear.name switch
        {
            "GEAR_WolfSkinCape" =>
                (new Vector3(0.20433f, 0.08456f, -0.16369f), 44.4f, false),
            "GEAR_HeavyParka" =>
                (new Vector3(-0.18907f, 0.03559f, -0.32553f), 53.4f, false),
            "GEAR_LightParka" =>
                (new Vector3(0.18733f, 0.04567f, -0.22651f), 31.7f, false),
            "GEAR_BearSkinCoat" =>
                (new Vector3(0.14502f, -0.05248f, 0.47980f), 22.9f, true),
            "GEAR_InsulatedVest" =>
                (new Vector3(-0.10426f, 0.04893f, -0.20184f), 45.5f, false),
            "GEAR_DeerSkinCoat" =>
                (new Vector3(0.00000f, 0.12387f, -0.22013f), 25.1f, false),
            "GEAR_DownSkiJacket" =>
                (new Vector3(0.18871f, 0.04677f, -0.16296f), 28.6f, false),
            "GEAR_FleeceSweater" =>
                (new Vector3(-0.11237f, 0.03273f, -0.20540f), 30.4f, false),
            "GEAR_MooseHideCloak" =>
                (new Vector3(-0.00051f, 0.02620f, -0.43555f), 33.2f, false),
            "GEAR_MilitaryParka" =>
                (new Vector3(-0.11613f, 0.04809f, -0.29317f), 49.2f, false),
            "GEAR_MinersPants" =>
                (new Vector3(-0.14764f, 0.05062f, -0.29859f), 51.6f, false),
            "GEAR_SkiJacket" =>
                (new Vector3(0.18733f, 0.04858f, -0.21496f), 29.8f, false),
            "GEAR_SkiGloves" =>
                (new Vector3(-0.11810f, 0.03105f, 0.14788f), 22.9f, true),
            "GEAR_JacketLeatherFlightA" =>
                (new Vector3(0.12416f, 0.03793f, -0.16790f), 36.7f, false),
            "GEAR_OldMansBeardHarvested" =>
                (new Vector3(0.13404f, 0.00727f, 0.30700f), 4.0f, true),
            "GEAR_FleeceMittens" =>
                (new Vector3(-0.00122f, 0.03290f, -0.10240f), 47.6f, false),
            "GEAR_TeeShirt" =>
                (new Vector3(-0.02034f, 0.03274f, -0.22446f), 24.3f, false),
            "GEAR_TShirtSnappy" =>
                (new Vector3(0.00000f, 0.04951f, -0.29204f), 24.5f, false),
            "GEAR_DeerSkinPants" =>
                (new Vector3(0.00000f, 0.05221f, 0.22929f), 22.8f, true),
            "GEAR_MRE" =>
                (new Vector3(0.03742f, 0.02404f, -0.06865f), 48.5f, false),
            "GEAR_CookedMeatCougar" =>
                (new Vector3(0.01810f, 0.00017f, -0.14275f), 37.4f, false),
            "GEAR_CookedMeatWolf" =>
                (new Vector3(0.06501f, 0.02012f, -0.17042f), 20.3f, false),
            "GEAR_BeefJerky" =>
                (new Vector3(-0.03438f, 0.01688f, 0.10193f), 20.5f, true),
            "GEAR_ScrapLead" =>
                (new Vector3(-0.05032f, 0.00672f, -0.09446f), 17.3f, false),
            "GEAR_CuredFish" =>
                (new Vector3(0.00600f, 0.02325f, -0.04442f), 6.4f, false),
            "GEAR_DarkwalkerID" =>
                (new Vector3(0.00000f, 0.01661f, -0.03875f), 4.0f, false),
            "GEAR_TShirtGBI" =>
                (new Vector3(0.00000f, 0.04951f, -0.29204f), 24.5f, false),
            "GEAR_MooseHide" =>
                (new Vector3(-0.03177f, 0.02753f, 1.38375f), 26.1f, true),
            "GEAR_MooseHideDried" =>
                (new Vector3(-0.03177f, 0.02753f, 1.38375f), 26.1f, true),
            "GEAR_CougarWrap" =>
                (new Vector3(-0.12958f, 0.03320f, 0.21500f), 27.8f, true),
            "GEAR_ImprovisedDownInsulation" =>
                (new Vector3(-0.14573f, 0.02866f, -0.15707f), 46.7f, false),
            "GEAR_WoolWrapCap" =>
                (new Vector3(-0.08052f, 0.02028f, -0.16924f), 25.1f, false),
            "GEAR_QualityWinterCoat" =>
                (new Vector3(-0.19019f, 0.04868f, -0.23792f), 34.1f, false),
            "GEAR_CookedMeatDeer" =>
                (new Vector3(0.05534f, 0.03009f, 0.18242f), 34.6f, true),
            "GEAR_InsulatedPants" =>
                (new Vector3(0.15370f, 0.05642f, -0.26989f), 62.4f, false),
            "GEAR_DownVest" =>
                (new Vector3(0.17377f, 0.06248f, 0.22371f), 43.8f, true),
            "GEAR_SweaterChristmasA" =>
                (new Vector3(0.00000f, 0.02863f, -0.21465f), 22.6f, false),
            "GEAR_AcornGrounds" =>
                (new Vector3(-0.0202122f, 0.0262050f, -0.0529045f), 48.7f, false),
            "GEAR_AcornShelled" =>
                (new Vector3(0.0001219f, 0.0162922f, -0.0209997f), 24.9f, false),
            "GEAR_AirlineFoodChick" or "GEAR_AirlineFoodVeg" =>
                (new Vector3(0.0030373f, 0.0505549f, -0.1325925f), 17.4f, false),
            "GEAR_AnimalFat" =>
                (new Vector3(0.0000072f, 0.0030783f, -0.0703973f), 10.3f, false),
            "GEAR_Balaclava" =>
                (new Vector3(0.0000000f, 0.0096294f, -0.1492539f), 21.3f, false),
            "GEAR_BasicGloves" =>
                (new Vector3(0.0274487f, 0.0365280f, -0.0758041f), 28.1f, false),
            "GEAR_BasicWoolHat" =>
                (new Vector3(-0.0010033f, -0.0024706f, 0.0615687f), 4.3f, true),
            "GEAR_BasicWoolScarf" =>
                (new Vector3(-0.0144908f, 0.0201403f, -0.1805377f), 25.9f, false),
            "GEAR_CargoPants" =>
                (new Vector3(-0.1171073f, 0.0630061f, -0.2726616f), 75.7f, false),
            "GEAR_ClimbingSocks" or "GEAR_WoolSocks" =>
                (new Vector3(0.0000000f, 0.0565999f, -0.0805855f), 25.9f, false),
            "GEAR_CookedGoldeye" =>
                (new Vector3(0.0016505f, 0.0045018f, 0.0659889f), 14.8f, true),
            "GEAR_CookedMeatRabbit" =>
                (new Vector3(-0.0008360f, 0.0190135f, -0.1607902f), 21.5f, false),
            "GEAR_CookedRedIrishLord" =>
                (new Vector3(-0.0012271f, 0.0079013f, 0.0992241f), 20.1f, true),
            "GEAR_CookedRockfish" =>
                (new Vector3(-0.0159207f, 0.0101289f, 0.1522974f), 19.7f, true),
            "GEAR_CottonHoodie" =>
                (new Vector3(0.0000000f, -0.0025315f, -0.2791800f), 37.9f, false),
            "GEAR_CottonScarf" =>
                (new Vector3(0.0014503f, 0.0006093f, -0.1512874f), 36.3f, false),
            "GEAR_CottonShirt" =>
                (new Vector3(0.0000000f, 0.0243154f, -0.2494897f), 8.9f, false),
            "GEAR_CottonSocks" =>
                (new Vector3(-0.0401264f, 0.0170087f, -0.0345977f), 26.0f, false),
            "GEAR_DeerSkinGloves" =>
                (new Vector3(-0.0371268f, 0.0314881f, -0.0478106f), 42.2f, false),
            "GEAR_DeerSkinHat" =>
                (new Vector3(0.0392844f, 0.0451221f, -0.1266416f), 30.5f, false),
            "GEAR_DownParka" =>
                (new Vector3(-0.11767f, 0.02350f, -0.34125f), 41.4f, false),
            "GEAR_FishermanSweater" =>
                (new Vector3(0.0000000f, 0.0297195f, -0.2706787f), 22.6f, false),
            "GEAR_Gauntlets" =>
                (new Vector3(0.0089616f, 0.0063706f, -0.1634921f), 8.4f, false),
            "GEAR_HeavyWoolSweater" =>
                (new Vector3(0.0000000f, 0.0079745f, -0.2621329f), 8.0f, false),
            "GEAR_ImprovisedMittens" =>
                (new Vector3(.070f, .011f, .067f), 32f, true),
            "GEAR_Jeans" =>
                (new Vector3(0.0518916f, 0.0025421f, -0.2650968f), 5.6f, false),
            "GEAR_MinersJacket" =>
                (new Vector3(0.00000f, 0.05141f, 0.20961f), 41.9f, true),
            "GEAR_PlaidShirt" or "GEAR_WoolShirt" =>
                (new Vector3(0.0000000f, 0.0170291f, -0.2470070f), 7.0f, false),
            "GEAR_PremiumWinterCoat" =>
                (new Vector3(-0.1400834f, 0.0470355f, -0.3267293f), 46.9f, false),
            "GEAR_RabbitPelt" or "GEAR_RabbitPeltDried" =>
                (new Vector3(-0.0015813f, 0.0049682f, -0.2968844f), 2.8f, false),
            "GEAR_RabbitSkinMittens" =>
                (new Vector3(-0.0001340f, 0.0439289f, -0.1357136f), 38.7f, false),
            "GEAR_RabbitskinHat" =>
                (new Vector3(-0.0362901f, 0.0532041f, -0.1155741f), 47.1f, false),
            "GEAR_RawMeatBear" or "GEAR_RawMeatMoose" =>
                (new Vector3(0.0247794f, 0.0406948f, -0.2924684f), 36.7f, false),
            "GEAR_RawMeatRabbit" =>
                (new Vector3(-0.0008360f, 0.0190135f, -0.1607903f), 21.5f, false),
            "GEAR_ReishiPrepared" =>
                (new Vector3(0.0244434f, 0.0082604f, -0.0258370f), 18.7f, false),
            "GEAR_RoseHip" =>
                (new Vector3(0.0000000f, 0.0145263f, -0.0068090f), 29.8f, false),
            "GEAR_Rudiger_Watch" =>
                (new Vector3(-0.0000933f, -0.0077858f, -0.0341209f), 27.9f, false),
            "GEAR_SecurityChiefID" =>
                (new Vector3(0.0000000f, 0.0058977f, -0.1665101f), 15.5f, false),
            "GEAR_TacticalGloves" =>
                (new Vector3(0.0721593f, 0.0865671f, -0.0500403f), 33.6f, false),
            "GEAR_TacticalJacket" =>
                (new Vector3(-0.1195944f, 0.0231089f, -0.2087310f), 10.8f, false),
            "GEAR_ToolBelt" =>
                (new Vector3(0.0000000f, 0.0591850f, -0.1231486f), 2.1f, false),
            "GEAR_Toque" =>
                (new Vector3(-0.0012137f, 0.0205039f, 0.0754410f), 42.6f, true),
            "GEAR_WolfSkinHat" =>
                (new Vector3(0.0000000f, 0.0303924f, -0.2166745f), 28.4f, false),
            "GEAR_WoolSweater" =>
                (new Vector3(-0.0001763f, 0.0213572f, -0.2641504f), 4.6f, false),
            "GEAR_WoolWrap" =>
                (new Vector3(0.0021382f, 0.1668897f, -0.3082251f), 49.7f, false),
            "GEAR_WorkGloves" =>
                (new Vector3(0.0043633f, 0.0465019f, -0.1356813f), 21.5f, false),
            "GEAR_WorkPants" =>
                (new Vector3(-0.1109260f, 0.0459999f, -0.2604012f), 66.9f, false),
            "GEAR_CannedHam" =>
                (new Vector3(0.0000000f, 0.0204000f, -0.0631987f), 37.4f, false),
            "GEAR_KetchupChips" =>
                (new Vector3(-0.0041628f, 0.0129381f, -0.1125191f), 20.6f, false),
            "GEAR_PaperStack" =>
                (new Vector3(0.0000000f, 0.0176129f, -0.2635123f), 37.7f, false),
            // Research books share a short-edge hold at the foot of the
            // cover. On curved spines use the local width at that edge.
            "GEAR_BookArchery" => (new Vector3(0f, .0034f, .1303f), 9.5f, true),
            "GEAR_BookIceFishing" or "GEAR_BookRifleFirearm" =>
                (new Vector3(0f, .0072f, .1019f), 12.6f, true),
            "GEAR_BookMending" => (new Vector3(0f, .01563f, .1446f), 31.27f, true),
            "GEAR_BookRifleFirearmAdvanced" => (new Vector3(0f, .0047f, .1646f), 9.5f, true),
            "GEAR_BookManual" => (new Vector3(0f, -.224f, 0f), 58.95f, false),
            "GEAR_CookedSmallMouthBass" =>
                (new Vector3(0.0820000f, 0.0796325f, -0.4470870f), 31.1f, false),
            "GEAR_BookBopen" or "GEAR_BookEopen" or "GEAR_BookHopen" or "GEAR_BookFopen" or "GEAR_BookLabE_Open_01" =>
                (new Vector3(0.1287511f, 0.0297567f, -0.1606140f), 32.8f, false),
            "GEAR_DriedApples" => (new Vector3(0f, .303f, 0f), 13f, false),
            "GEAR_HeatPad" => (new Vector3(-.0009384f, .0056912f, -.0524824f), .8f, false),
            "GEAR_CookedRainbowTrout" or "GEAR_CookedLakeWhiteFish" =>
                (new Vector3(-.0555517f, .0608754f, -.2284203f), 21.8f, false),
            "GEAR_CookedCohoSalmon" => (new Vector3(-.0555517f, .0548502f, -.2235423f), 20.6f, false),
            _ => (Vector3.zero, -1f, false),
        };
        if (width < 0f) return false;
        float curl = Mathf.Clamp((46f - width) / 258f, 0f, .153f);
        float thumb = Mathf.Clamp((46f - width) / 216f, -.09f, .19f);
        return BindEdgePads(hand, gear, visual, model, point, reverse, exact, new Vector3(curl, curl + .08f, thumb));
    }

    private static bool BindEdgePads(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, Vector3 point, bool reverse, bool exact, Vector3 channels, Quaternion? orientation = null)
    {
        var pose = ClosedCoverReference(true, hand.Right).Pose;
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);

        if (orientation.HasValue)
            pose = pose with { MeshRotation = pose.MeshRotation * orientation.Value };
        if (gear.name == "GEAR_BookManual")
            pose = pose with { MeshRotation = pose.MeshRotation * Quaternion.LookRotation(Vector3.right, Vector3.forward) };
        if (gear.name == "GEAR_DriedApples")
            pose = pose with { MeshRotation = pose.MeshRotation * Quaternion.AngleAxis(-90f, Vector3.right) };
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = point,
            Channels = channels,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = reverse ? pose.MeshRotation * Quaternion.AngleAxis(180f, Vector3.up) : pose.MeshRotation,
            ExactToolHandle = exact,
        };
        return true;
    }
}
