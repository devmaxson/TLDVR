using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool BindOrdinaryUtilityGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model)
    {
        var (meshName, size, scale) = gear.name switch
        {
            "GEAR_SodaEnergy" when gear.m_FoodItem != null =>
                // The stock mesh child is rotated by 75 degrees. The active
                // bounds check transforms the mesh bounds corners into root space.
                ("OBJ_FoodEnergyDrink_A_LOD0", new Vector3(.06835f, .12772f, .07036f), 1f),
            "GEAR_BottleHydrogenPeroxide" when gear.m_FirstAidItem != null =>
                ("HydrogenPeroxideMesh", new Vector3(.08689f, .21042f, .08263f), 1f),
            "GEAR_BottleVitaminC" when gear.m_FoodItem != null =>
                ("OBJ_BottleVitaminC_LOD0", new Vector3(.04880f, .14451f, .04880f), 1f),
            _ => (null, Vector3.zero, 0f),
        };
        var fit = OrdinaryUtilityPose(gear.name, model, hand.Right);
        if (meshName == null || fit is not { } pose
            || (gear.transform.lossyScale - Vector3.one * scale).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == meshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || (bounds.size - size).sqrMagnitude > .008f * .008f)
        {
            return false;
        }

        if (gear.name == "GEAR_BottleVitaminC")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(0f, .057f, 0f),
                Quaternion.AngleAxis(-90f, Vector3.forward));
        if (gear.name == "GEAR_BottleHydrogenPeroxide")
            return BindSharedShaft(hand, gear, visual, model, new Vector3(0f, .122f, 0f),
                Quaternion.AngleAxis(-90f, Vector3.forward));

        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear,
            Hand = visual,
            Channels = pose.Channels,
            // Soda Energy was fitted around the centre of its actual root-space
            // triangles, which is independent of the conservative bounds test.
            ItemCentre = gear.name == "GEAR_SodaEnergy" ? new Vector3(0f, .04996f, 0f) : bounds.center,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation,
        };
        return true;
    }

    // Measured mesh-local targets from the stock models and native hand curves.
    private static MeshGripPose? OrdinaryUtilityPose(string gear, string model, bool right) =>
        (gear, model, right) switch
        {
            ("GEAR_BottleHydrogenPeroxide", "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0873383f, 0.0300572f, -0.0741130f),
                new Quaternion(-0.1094715f, 0.9537422f, -0.1086094f, -0.2580617f),
                new Vector3(0.0722574f, 0.4009275f, 0.6040055f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.1004006f, 0.0136390f, 0.0679978f),
                new Quaternion(0.2825216f, 0.2374192f, 0.1448596f, 0.9180574f),
                new Vector3(0.2880067f, 0.6228562f, 0.1230499f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0985874f, 0.0192137f, -0.0634755f),
                new Quaternion(-0.2525002f, -0.0454494f, 0.0400019f, 0.9657007f),
                new Vector3(0.6308379f, 0.4134963f, 0.5277339f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.1066116f, -0.0234977f, 0.0554053f),
                new Quaternion(0.3431666f, -0.2463129f, -0.0727092f, 0.9034822f),
                new Vector3(0.6417628f, 0.4043269f, 0.1530783f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.1122031f, 0.0444563f, -0.0904936f),
                new Quaternion(-0.1861155f, 0.0177237f, 0.2864555f, 0.9396756f),
                new Vector3(0.1045702f, 0.3674822f, 0.5487718f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.1162173f, 0.0303796f, 0.0878071f),
                new Quaternion(-0.3559324f, 0.8931920f, 0.1035565f, -0.2545511f),
                new Vector3(0.0925823f, 0.3992792f, 0.6119090f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0969168f, 0.0244008f, -0.0645104f),
                new Quaternion(-0.2601996f, -0.0404613f, 0.0419911f, 0.9637924f),
                new Vector3(0.6313444f, 0.4134963f, 0.5284019f)),
            ("GEAR_BottleHydrogenPeroxide", "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.1053979f, -0.0092332f, 0.0717100f),
                new Quaternion(0.2858923f, -0.6451223f, -0.1829585f, 0.6845502f),
                new Vector3(0.6317026f, 0.0806378f, 0.1626728f)),
            ("GEAR_BottleVitaminC", "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0752085f, 0.0336223f, -0.0801398f),
                new Quaternion(0.1225923f, -0.3271490f, 0.2810274f, 0.8938503f),
                new Vector3(0.3108068f, 0.4560520f, 0.1247342f)),
            ("GEAR_BottleVitaminC", "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0555587f, -0.0110954f, 0.0615849f),
                new Quaternion(-0.1396002f, 0.9343308f, 0.1046180f, 0.3107939f),
                new Vector3(0.3059280f, 0.6110611f, 0.4738091f)),
            ("GEAR_BottleVitaminC", "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0866956f, 0.0224844f, -0.0836480f),
                new Quaternion(-0.3205852f, 0.2404530f, 0.0936696f, 0.9113909f),
                new Vector3(0.3100885f, 0.5506628f, 0.1082986f)),
            ("GEAR_BottleVitaminC", "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0738149f, -0.0102639f, 0.0649358f),
                new Quaternion(0.2677540f, 0.1625272f, 0.1551988f, 0.9369130f),
                new Vector3(0.2845385f, 0.4517299f, 0.4171447f)),
            ("GEAR_BottleVitaminC", "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0760996f, 0.0344636f, -0.0686723f),
                new Quaternion(-0.2572568f, 0.8802820f, 0.1691142f, 0.3610027f),
                new Vector3(0.3122759f, 0.4780530f, 0.7656201f)),
            ("GEAR_BottleVitaminC", "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0782453f, 0.0182918f, 0.0718449f),
                new Quaternion(-0.2985045f, 0.9176503f, -0.1406144f, -0.2214510f),
                new Vector3(0.2047693f, 0.4849199f, 0.6125529f)),
            ("GEAR_BottleVitaminC", "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0718837f, 0.0316509f, -0.0720348f),
                new Quaternion(-0.0116739f, 0.7974713f, -0.1555448f, -0.5828457f),
                new Vector3(0.2664020f, 0.4967964f, 0.7754546f)),
            ("GEAR_BottleVitaminC", "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0782827f, -0.0455492f, 0.0519256f),
                new Quaternion(0.2594657f, -0.5388774f, -0.1251924f, 0.7915905f),
                new Vector3(0.6522510f, 0.4145252f, 0.2567929f)),
            ("GEAR_SodaEnergy", "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0768718f, 0.0239961f, -0.0802507f),
                new Quaternion(-0.2886862f, 0.9449921f, -0.1025083f, -0.1146397f),
                new Vector3(0.2378524f, 0.4237558f, 0.2094230f)),
            ("GEAR_SodaEnergy", "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0830688f, 0.0117301f, 0.0714962f),
                new Quaternion(-0.4138952f, 0.9066131f, -0.0323340f, 0.0754852f),
                new Vector3(0.2436488f, 0.4704740f, 0.5987510f)),
            ("GEAR_SodaEnergy", "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0795341f, 0.0160589f, -0.0791479f),
                new Quaternion(-0.2808586f, -0.0548985f, 0.1129326f, 0.9514992f),
                new Vector3(0.2557805f, 0.3968437f, 0.6839183f)),
            ("GEAR_SodaEnergy", "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0881920f, -0.0357477f, 0.0589650f),
                new Quaternion(0.2624894f, 0.4030854f, 0.0147547f, 0.8765864f),
                new Vector3(0.8182956f, 0.6200089f, 0.2115595f)),
            ("GEAR_SodaEnergy", "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0616720f, 0.0016220f, -0.0893302f),
                new Quaternion(-0.1681245f, 0.7854230f, -0.1043741f, 0.5864733f),
                new Vector3(0.0603222f, 0.3028982f, 0.8568017f)),
            ("GEAR_SodaEnergy", "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0805878f, 0.0098964f, 0.0788164f),
                new Quaternion(0.1547983f, 0.3132829f, 0.3247026f, 0.8788968f),
                new Vector3(0.2358750f, 0.4133104f, 0.2336822f)),
            ("GEAR_SodaEnergy", "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0782516f, 0.0167147f, -0.0765756f),
                new Quaternion(0.0062752f, 0.8930730f, -0.3491204f, -0.2837186f),
                new Vector3(0.2700904f, 0.3812155f, 0.6688446f)),
            ("GEAR_SodaEnergy", "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0733111f, -0.0070357f, 0.0610983f),
                new Quaternion(0.0532156f, 0.7271400f, 0.1316508f, 0.6716424f),
                new Vector3(0.1625538f, 0.4861375f, 0.8743163f)),
            _ => null,
        };
}
