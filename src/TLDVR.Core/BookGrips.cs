using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct StockBook(bool Hardback, string MeshName, Vector3 VariantSize = default,
        float Scale = 1f, bool UprightPackage = false, float MaxOpeningAdjustment = .05f,
        float? GripHeight = null, float EdgeInset = 0f, Vector3? SkinnedCentre = null, int SkinnedVertexCount = 0,
        Vector3? SheetEdge = null, Quaternion? RotationToFlat = null);

    private static bool BindBookGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, StockBook book)
    {
        var sourceSize = book.Hardback ? new Vector3(.24583f, .04438f, .36123f) : new Vector3(.16501f, .01649f, .23577f);
        bool variant = book.VariantSize != Vector3.zero;
        var size = variant ? book.VariantSize : sourceSize;
        var centre = book.Hardback ? new Vector3(0f, .02219f, 0f) : new Vector3(-.00004f, .00660f, 0f);
        if ((gear.transform.lossyScale - Vector3.one * book.Scale).sqrMagnitude > .018f * .018f)
            return false;
        if (book.SheetEdge is { } edge)
            return BindSheetGrip(hand, gear, visual, model, book, edge);
        bool sharedEdge = !variant || gear.name is "GEAR_BookArchery" or "GEAR_BookMending"
            or "GEAR_BookRifleFirearmAdvanced" or "GEAR_SharpeningStone";
        var poseSource = sharedEdge
            ? ReferenceBookEdge(book.Hardback, model, hand.Right, visual)
            : BookGripForHand(book.Hardback, model, hand.Right);
        if (poseSource is not { } pose) return false;

        Vector3 actualCentre;
        if (book.SkinnedCentre is { } posedCentre)
        {
            // These original narratives render their covers with bones. Use the
            // measured closed hold rather than the unposed shared mesh bounds.
            if (!gear.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(renderer =>
                renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy
                && renderer.sharedMesh?.name == book.MeshName && renderer.sharedMesh.vertexCount == book.SkinnedVertexCount))
                return false;
            actualCentre = posedCentre;
        }
        else
        {
            if (!gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == book.MeshName)
                || !TryGetActiveGearLocalVisualBounds(gear, out var actual)
                || (actual.size - size).sqrMagnitude > .012f * .012f)
                return false;
            actualCentre = actual.center;
        }

        if (IsReadableCover(book))
        {
            // Use the same palm reference across cover thicknesses. Derive
            // the four edge poses in the actual page plane, also for the manual.
            var poseBase = ClosedCoverReference(true, hand.Right).Pose;
            if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
                poseBase = RetargetBareReference(poseBase, visual, hand.Right);
            var grip = hand.UtilityGrip = new UtilityGripBinding
            {
                Gear = gear, Hand = visual, ExactToolHandle = true,
                HandPoint = visual.NativePalmWrist + poseBase.WristOffset,
                HandRotation = poseBase.MeshRotation,
            };
            ChooseCoverEdge(grip, hand.Right, null, false);
            return true;
        }
        if (TryMeasuredEdge(hand, gear, visual, model, exact: true)) return true;
        if (gear.name == "GEAR_DustingSulfur")
            return BindEdgePads(hand, gear, visual, model, new Vector3(0f, .234f, .001f), false, true,
                new Vector3(.12f, .20f, .16f), Quaternion.AngleAxis(-90f, Vector3.right));
        // Already gated by exact stock identity, mesh, size and scale. On
        // curled sheets the printed surface sits above the bounds midpoint.
        float paperY = book.MeshName switch
        {
            "OBJ_Postcard_01" or "OBJ_Postcard_02" or "OBJ_Postcard_04" or
                "OBJ_Postcard_05" or "OBJ_Postcard_06" or "OBJ_Postcard_07" or
                "OBJ_Postcard_08" => .008f,
            "OBJ_RecipeCard_BarPemmican" or "OBJ_RecipeCard_Fishcakes" or "OBJ_RecipeCard_PancakePeach" or
                "OBJ_RecipeCard_PieFishermans" or "OBJ_RecipeCard_PieForagers" or "OBJ_RecipeCard_PieMeat" or
                "OBJ_RecipeCard_PiePredator" or "OBJ_RecipeCard_PorridgeFruit" or "OBJ_RecipeCard_SoupPotato" or
                "OBJ_RecipeCard_SoupPtarmigan" or "OBJ_RecipeCard_SoupRabbit" or "OBJ_RecipeCard_StewMeat" or
                "OBJ_RecipeCard_StewVegetables" => .006f,
            "OBJ_ClimbersJournalPage" => .018f,
            "OBJ_CollectibleNoteMedium" or "OBJ_CollectibleNoteSmall" => .016f,
            _ => 0f,
        };
        if (gear.name is "GEAR_PostCard_AC_CentralSpire" or "GEAR_PostCard_Tale02") paperY = .002f;
        if (gear.name is "GEAR_CougarPoster1" or "GEAR_CougarPoster2")
            return BindEdgePads(hand, gear, visual, model, new Vector3(0f, .363f, .010f), false, true,
                new Vector3(.154f, .237f, .235f), Quaternion.AngleAxis(-90f, Vector3.right));
        if (paperY > 0f)
            return BindEdgePads(hand, gear, visual, model,
                new Vector3(0f, paperY, actualCentre.z - size.z * .5f + .028f / book.Scale), false, true,
                new Vector3(.16f, .234f, paperY > .01f ? .23f : .27f));

        if (book.MeshName is "OBJ_CollectibleNoteMediumFlatWide" or "OBJ_CollectibleNoteMediumFlat1")
        {
            // These flat paper meshes need the same thumb-to-index hold as a
            // sheet. Put the measured lower corner between the fingertip pads.
            var corner = actualCentre + new Vector3(size.x * .38f, 0f, size.z * -.42f);
            return BindSheetGrip(hand, gear, visual, model, book, corner);
        }

        var channels = pose.Channels;
        var correction = book.RotationToFlat
            ?? (book.UprightPackage ? Quaternion.AngleAxis(90f, Vector3.right) : Quaternion.identity);
        if (variant)
        {
            // These flat closed covers use the established paperback pinch at
            // the same outside corner. Shift the object datum as the cover
            // grows around that corner. The hand orientation stays intact.
            bool nearNegativeX = sharedEdge
                ? !book.Hardback && !hand.Right && model is "fph_barehands_m.prefab" or "fph_basicgloves_m.prefab"
                : model == "fph_barehands_m.prefab" && !hand.Right || model == "fph_basicgloves_f.prefab" && hand.Right;
            var pinchSize = book.RotationToFlat.HasValue ? correction * size
                : book.UprightPackage ? new Vector3(size.x, size.z, size.y) : size;
            var change = (pinchSize - sourceSize / book.Scale) * .5f;
            centre = actualCentre + Quaternion.Inverse(correction)
                * new Vector3((nearNegativeX ? -1f : 1f) * (change.x - book.EdgeInset), 0f, -change.z);
            if (book.GripHeight is float gripHeight) centre.y = gripHeight;
            float opening = book.GripHeight.HasValue ? 0f
                : Mathf.Clamp(change.y * book.Scale * 6f, -book.MaxOpeningAdjustment, book.MaxOpeningAdjustment);
            channels.y = Mathf.Clamp01(channels.y - opening);
            channels.z = Mathf.Clamp01(channels.z - opening);
        }

        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear,
            Hand = visual,
            Channels = channels,
            ItemCentre = centre,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation * correction,
            ExactToolHandle = true,
        };
        return true;
    }

    private static bool BindSheetGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, StockBook source, Vector3 edge)
    {
        if (TipPinchPose(model, hand.Right) is not { } pose) return false;
        bool matches = source.SkinnedVertexCount != 0
            ? gear.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(renderer =>
                renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy
                && renderer.sharedMesh?.name == source.MeshName && renderer.sharedMesh.vertexCount == source.SkinnedVertexCount)
            : gear.GetComponentsInChildren<MeshFilter>(true).Any(filter =>
                filter != null && filter.gameObject.activeInHierarchy && filter.sharedMesh?.name == source.MeshName);
        if (!matches) return false;

        // The acquired clipboard or paper edge fits between the same two pads
        // as a small loose object. Its face sits under the thumb on either hand.
        edge.x = hand.Right ? edge.x : -edge.x;
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels, ItemCentre = edge,
            HandPoint = visual.NativePalmWrist + pose.WristOffset, HandRotation = pose.MeshRotation,
            ExactToolHandle = true,
        };
        return true;
    }

    // Both groups share the exact authored shape and scale in the installed catalogs.
    private static StockBook StockBookSource(string gear) => gear switch
    {
        "GEAR_ClipBoardBunker_A" or "GEAR_ClipBoardBunker_B" or "GEAR_ClipBoardBunker_C" or "GEAR_ClipBoardBunker_D"
        or "GEAR_ClipBoardTale2_A" or "GEAR_ClipBoardTale2_B" or "GEAR_ClipBoardTale2_C" or "GEAR_ClipBoardTale2_D"
            => new StockBook(false, "OBJ_ClipBoardBunker_A", SkinnedVertexCount: 1585,
                SheetEdge: new Vector3(.060f, -.00114f, -.174f)),
        "GEAR_Logbook_A01" or "GEAR_LogbookTale2_A01" => StockLogbook(1),
        "GEAR_Logbook_A02" or "GEAR_LogbookTale2_A02" => StockLogbook(2),
        "GEAR_Logbook_A03" or "GEAR_LogbookTale2_A03" => StockLogbook(3),
        "GEAR_Logbook_A04" or "GEAR_LogbookTale2_A04" => StockLogbook(4),
        "GEAR_Tale3ForemanLog1" or "GEAR_Tale3ForemanLog2" or "GEAR_Tale3ForemanLog3" or "GEAR_Tale3ForemanLog4"
            => new StockBook(false, "OBJ_ClipBoardPapersMP_A", SheetEdge: new Vector3(.054f, .031f, -.124f)),
        "GEAR_BookA" or "GEAR_BookD" or "GEAR_BookG" or "GEAR_BookLabE_02"
            => new StockBook(true, "BookAMesh"),
        "GEAR_BookB" or "GEAR_BookE" or "GEAR_BookH" or "GEAR_BookLabE_01"
            => new StockBook(true, "BookBMesh"),
        "GEAR_BookC" or "GEAR_BookF" or "GEAR_BookI" or "GEAR_BookLabE_03"
            => new StockBook(true, "BookCMesh"),
        "GEAR_BookCarcassHarvesting" or "GEAR_BookCooking" or "GEAR_BookFireStarting" or "GEAR_BookGunsmithing" or "GEAR_BookRevolverFirearm"
            => new StockBook(true, "OBJ_BookHardcover"),
        "GEAR_BookIceFishing" or "GEAR_BookRifleFirearm"
            => new StockBook(false, "OBJ_BookSoftcover"),
        "GEAR_BookManual" => new StockBook(true, "IinstructionalManualMesh",
            new Vector3(.07369f, .48583f, .33814f), Scale: .8f, MaxOpeningAdjustment: .085f,
            EdgeInset: .010f, RotationToFlat: Quaternion.LookRotation(Vector3.right, Vector3.forward)),
        "GEAR_BookBopen" or "GEAR_BookEopen" or "GEAR_BookHopen" or "GEAR_BookLabE_Open_01"
            => new StockBook(true, "BookBOpenMesh", new Vector3(.51500f, .07857f, .36123f), GripHeight: .025f, EdgeInset: .020f),
        "GEAR_BookFopen"
            => new StockBook(true, "BookCOpenMesh", new Vector3(.51500f, .07857f, .36123f), GripHeight: .025f, EdgeInset: .020f),
        "GEAR_BunkerSchematic_A" => new StockBook(false, "OBJ_PaperSchematics_A", new Vector3(.2154f, .0070f, .2874f), EdgeInset: .010f),
        "GEAR_BunkerSchematic_B" => new StockBook(false, "OBJ_PaperSchematics_B", new Vector3(.2166f, .0070f, .2876f), EdgeInset: .010f),
        "GEAR_BunkerSchematic_C" => new StockBook(false, "OBJ_PaperSchematics_C", new Vector3(.2170f, .0070f, .2874f), EdgeInset: .010f),
        "GEAR_PaperStack"
            => new StockBook(true, "OBJ_PaperDecoStack", new Vector3(.3892f, .0750f, .5750f), MaxOpeningAdjustment: .085f),
        "GEAR_Cereal_A"
            => new StockBook(true, "OBJ_CerealBox_LOD0", new Vector3(.2752f, .3662f, .0981f), UprightPackage: true, MaxOpeningAdjustment: .18f),
        "GEAR_Crackers"
            => new StockBook(true, "OBJ_BoxedCrackers_LOD0", new Vector3(.2804f, .3524f, .0866f), UprightPackage: true, MaxOpeningAdjustment: .16f),
        "GEAR_DriedApples"
            => new StockBook(true, "OBJ_DriedApples_LOD0", new Vector3(.2559f, .3443f, .0968f), Scale: .8f, UprightPackage: true, MaxOpeningAdjustment: .18f),
        "GEAR_DustingSulfur"
            => new StockBook(false, "OBJ_SulfurBagMesh", new Vector3(.207f, .265f, .108f), UprightPackage: true, MaxOpeningAdjustment: .20f),
        "GEAR_Flour"
            => new StockBook(false, "OBJ_FlourBag_LOD0", new Vector3(.226f, .27382f, .15675f), UprightPackage: true, MaxOpeningAdjustment: .20f),
        "GEAR_KetchupChips"
            => new StockBook(false, "OBJ_KetchupChips_geo_LOD0", new Vector3(.1756f, .0601f, .2600f), MaxOpeningAdjustment: .10f),
        "GEAR_GreenTeaPackage"
            => new StockBook(false, "GreenTeaPackageMesh_LOD0", new Vector3(.0670f, .0620f, .1698f), MaxOpeningAdjustment: .10f),
        "GEAR_Newsprint" or "GEAR_NewsprintBootStuffing" or "GEAR_NewsprintInsulation"
            => new StockBook(false, "NewsPaperMesh", new Vector3(.34642f, .04825f, .45241f), GripHeight: .014f),
        "GEAR_BookArchery"
            => new StockBook(false, "OBJ_BookMagazineB", new Vector3(.24583f, .02706f, .29259f)),
        "GEAR_BookMending"
            => new StockBook(false, "OBJ_BookHardcoverB", new Vector3(.22583f, .03127f, .32123f)),
        "GEAR_BookRifleFirearmAdvanced"
            => new StockBook(false, "OBJ_BookMagazine", new Vector3(.24583f, .01731f, .36123f)),
        "GEAR_HeatPad"
            => new StockBook(false, "OBJ_HeatPad_LOD0", new Vector3(.1599f, .0176f, .1402f)),
        "GEAR_SewingKit"
            => new StockBook(false, "SewingKitMesh", new Vector3(.14615f, .03877f, .20455f), MaxOpeningAdjustment: .085f),
        "GEAR_BeefJerky"
            => new StockBook(false, "OBJ_FoodBeefJerky_LOD0", new Vector3(.16370f, .03414f, .26385f), MaxOpeningAdjustment: .085f),
        "GEAR_CannedSardines"
            => new StockBook(false, "CannedSardinesMesh", new Vector3(.18216f, .04173f, .10930f), MaxOpeningAdjustment: .10f),
        "GEAR_CannedHam"
            => new StockBook(false, "OBJ_CannedHam", new Vector3(.23285f, .04494f, .17440f), MaxOpeningAdjustment: .10f),
        "GEAR_FilmBoxBW" or "GEAR_FilmBoxColour" or "GEAR_FilmBoxSepia"
            => new StockBook(false, "OBJ_Film_Box_LOD0", new Vector3(.11867f, .12238f, .02916f), UprightPackage: true),
        "GEAR_BottleCaffeine"
            => new StockBook(false, "OBJ_Caffeine_Box_LODA", new Vector3(.13557f, .10529f, .02789f), UprightPackage: true),
        "GEAR_MRE"
            => new StockBook(false, "Obj_FoodMRE_LOD0", new Vector3(.18319f, .04915f, .19897f), MaxOpeningAdjustment: .12f),
        "GEAR_WaterPurificationTablets"
            => new StockBook(false, "WaterPurificationTabletsMesh", new Vector3(.18255f, .03490f, .09958f), MaxOpeningAdjustment: .085f),
        "GEAR_SharpeningStone"
            => new StockBook(true, "OBJ_SharpeningStone", new Vector3(.15300f, .06577f, .30600f), .7f),
        _ => StockPaperSource(gear),
    };

    private static StockBook StockLogbook(int variant) =>
        new(false, $"OBJ_LogbookBottom_A0{variant}", new Vector3(.1816f, .0248f, .2668f),
            EdgeInset: .009f, SkinnedCentre: new Vector3(-.0008f, .0004f, .0118f), SkinnedVertexCount: 324);

    private static MeshGripPose? BookGripForHand(bool hardback, string model, bool right) =>
        (hardback, model, right) switch
        {
            (true, "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.1910275f, 0.1026825f, -0.2638352f),
                new Quaternion(-0.4731461f, 0.7018282f, 0.2408489f, -0.4749334f),
                new Vector3(0.1179539f, 0.6420567f, 0.3133186f)),
            (true, "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.1604231f, 0.0702747f, 0.2636123f),
                new Quaternion(0.3309049f, -0.2790658f, -0.6361279f, 0.6387218f),
                new Vector3(0.6674620f, 0.6165037f, 0.2987772f)),
            (true, "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.1171967f, 0.1189240f, -0.2356106f),
                new Quaternion(0.9291516f, 0.0521790f, 0.1737732f, -0.3221141f),
                new Vector3(0.3454576f, 0.2824309f, 0.6685264f)),
            (true, "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.1311635f, 0.1061362f, 0.2562088f),
                new Quaternion(-0.2823444f, -0.1492186f, 0.3625182f, 0.8755547f),
                new Vector3(0.3381721f, 0.7857068f, 0.2777504f)),
            (true, "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.1120426f, -0.0930615f, -0.1951664f),
                new Quaternion(0.7452065f, 0.5886280f, -0.2369263f, 0.2050618f),
                new Vector3(0.5716207f, 0.2865650f, 0.3620348f)),
            (true, "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.1055364f, -0.1270924f, 0.2161677f),
                new Quaternion(-0.0922823f, -0.3946247f, 0.8400890f, -0.3605633f),
                new Vector3(0.2780093f, 0.6146896f, 0.2764929f)),
            (true, "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.1563167f, 0.1568150f, -0.0904973f),
                new Quaternion(0.6251732f, -0.1896250f, -0.5674482f, -0.5012020f),
                new Vector3(0.7035923f, 0.8634785f, 0.4050139f)),
            (true, "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0513970f, -0.1364491f, 0.2049412f),
                new Quaternion(-0.2572981f, -0.5299112f, 0.7246578f, -0.3575792f),
                new Vector3(0.5423075f, 0.8241866f, 0.3228736f)),
            (false, "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.1237281f, 0.0838315f, -0.2054968f),
                new Quaternion(-0.4711256f, 0.6945386f, 0.1691245f, -0.5167724f),
                new Vector3(0.2586216f, 0.6888236f, 0.2803141f)),
            (false, "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.1185620f, 0.0852624f, 0.2085011f),
                new Quaternion(-0.3455505f, 0.2011633f, 0.6407008f, -0.6554622f),
                new Vector3(0.3512050f, 0.4137186f, 0.2350288f)),
            (false, "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.1039532f, 0.1118860f, -0.1823776f),
                new Quaternion(0.3311449f, 0.9252462f, 0.1848304f, 0.0100095f),
                new Vector3(0.1158744f, 0.4629254f, 0.4463575f)),
            (false, "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0946205f, 0.0342230f, 0.2438105f),
                new Quaternion(0.2821922f, 0.0719838f, -0.5512736f, 0.7818461f),
                new Vector3(0.5245007f, 0.7879838f, 0.2200000f)),
            (false, "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0950725f, 0.0769024f, -0.2288831f),
                new Quaternion(0.9323226f, -0.3354486f, 0.1344294f, -0.0133229f),
                new Vector3(0.0293272f, 0.5171538f, 0.3950107f)),
            (false, "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.1261664f, 0.0877242f, 0.1998157f),
                new Quaternion(-0.2280261f, -0.2613912f, 0.7722740f, 0.5322326f),
                new Vector3(0.4916210f, 0.3991270f, 0.2568242f)),
            (false, "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0237933f, 0.1244063f, -0.1911536f),
                new Quaternion(0.8127726f, -0.4227414f, 0.2669694f, -0.2990279f),
                new Vector3(0.3022879f, 0.4722218f, 0.4637405f)),
            (false, "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0626635f, 0.0968187f, 0.2146725f),
                new Quaternion(-0.2089182f, 0.1083526f, 0.7662870f, -0.5978438f),
                new Vector3(0.7042940f, 0.8012339f, 0.2535188f)),
            _ => null,
        };
}
