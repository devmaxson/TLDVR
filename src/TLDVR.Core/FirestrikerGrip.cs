using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class UtilityGripBinding
    {
        internal GearItem Gear;
        internal MotionHandVisual Hand;
        internal Vector3 Channels;
        internal Vector3 ItemCentre;
        internal Vector3 HandPoint;
        internal Quaternion HandRotation;
        internal bool ExactToolHandle;
        internal bool LegacyHammerCurl;
        internal bool FixedWoodMatch;
        internal WorldHold? Contact;
        internal PickupBlend? Seating;
        internal Quaternion CoverAdjustment;
    }

    private static bool TryToolGripBounds(GearItem gear, Bounds? display, out Bounds bounds)
    {
        // A selection model is already rendered, while its source in
        // inventory is inactive. Validate its measured mesh in the same
        // local space as the ordinary tool, without enabling the source.
        if (display is { } visible) { bounds = visible; return true; }
        return TryGetActiveGearLocalVisualBounds(gear, out bounds);
    }

    private static bool CanWithRim(string name) => name is "GEAR_Soda" or "GEAR_SodaOrange" or "GEAR_SodaGrape"
            or "GEAR_CannedBeans" or "GEAR_CannedBeansB" or "GEAR_CannedCorn" or "GEAR_CannedPeasAndCarrots"
            or "GEAR_CannedPineapple" or "GEAR_CondensedMilk" or "GEAR_PinnacleCanPeaches" or "GEAR_TomatoSoupCan"
            or "GEAR_DogFood" or "GEAR_RecycledCan" or "GEAR_CoffeeTin" or "GEAR_OatsTin" or "GEAR_SodaEnergy";

    private bool BindUtilityGrip(PhysicalHandGrabState hand, GearItem gear)
        => BindMeasuredGrip(hand, gear, null);

    private bool BindMeasuredGrip(PhysicalHandGrabState hand, GearItem gear, Bounds? displayedTool)
    {
        hand.UtilityGrip = null;
        if (_fieldRequested && FieldDeviceGrip(hand,gear))return true;
        if (gear == null || UsesCanonicalHatchetGrip(gear.name, hand.Right)) return false;
        // The rest of the knife family must reach the same calibrated
        // controller pose as the hunting knife, before generic shafts.
        if (gear.name is "GEAR_KnifeImprovised" or "GEAR_CougarClawKnife" or "GEAR_SurvivalKnife") return false;
        var book = StockBookSource(gear.name);
        var fish = StockFishSource(gear.name);
        var bowl = StockBowlSource(gear.name);
        var shaft = StockShaftSource(gear.name);
        var folded = FoldedEdgeSource(gear.name);
        var pinch = ThinPinchSource(gear.name);
        bool cookware = gear.name is "GEAR_CookingPot" or "GEAR_Skillet";
        bool stockFlask = IsStockFlask(gear.name);
        var carry = StockCarrySource(gear.name);
        string palmCarryMesh = PalmCarryMesh(gear.name);
        bool exactTool = IsExactToolHandle(gear);
        if (book.MeshName == null && fish.MeshName == null && bowl == null && shaft.MeshName == null && folded.Mesh == null && pinch.MeshName == null
            && !cookware && !stockFlask && carry.Mesh == null && palmCarryMesh == null && !exactTool
            && gear.name is not ("GEAR_Firestriker" or "GEAR_WoodMatches" or "GEAR_PackMatches"
            or "GEAR_Soda" or "GEAR_SodaOrange" or "GEAR_SodaGrape"
            or "GEAR_BottlePainKillers" or "GEAR_BottleAntibiotics" or "GEAR_GranolaBar" or "GEAR_CandyBar"
            or "GEAR_EnergyBar" or "GEAR_SodaEnergy" or "GEAR_BottleHydrogenPeroxide" or "GEAR_BottleVitaminC"
            or "GEAR_CannedBeansB" or "GEAR_CannedPeasAndCarrots" or "GEAR_CannedPineapple"
            or "GEAR_CannedCorn" or "GEAR_CannedBeans" or "GEAR_CondensedMilk" or "GEAR_CookingOil" or "GEAR_NewsprintRoll"
            or "GEAR_TomatoSoupCan" or "GEAR_PinnacleCanPeaches" or "GEAR_RecycledCan" or "GEAR_Accelerant" or "GEAR_CoffeeTin"
            or "GEAR_EmergencyStim" or "GEAR_LampFuel" or "GEAR_LampFuelFull" or "GEAR_DogFood"
            or "GEAR_PeanutButter" or "GEAR_MapleSyrup" or "GEAR_OatsTin" or "GEAR_Pickles" or "GEAR_Canister"
            or "GEAR_CookedBarPemmican" or "GEAR_UncookedBarPemmican"
            or "GEAR_Broth" or "GEAR_UncookedBroth" or "GEAR_Salt" or "GEAR_StumpRemover"))
            return false;

        try
        {
            var visual = _motionHandVisuals.FirstOrDefault(candidate => candidate.Right == hand.Right);
            if (visual?.HasNativePalmFrame != true || visual.PoseRenderer == null)
                return false;
            var asset = visual.SkinSource?.NeutralAsset;
            if (asset == null) return false;
            string model = System.IO.Path.GetFileName(asset).ToLowerInvariant();
            if (trialEnabled && visual.IsBareHand && trialDraftSelection?.UsesBareInput == true
                && trialDraftSelection.ClothedHands) return false;
            bool retarget = model is "fph_fleecemittens_m.prefab" or "fph_gauntlets_m.prefab"
                or "fph_improvisedmittens_m.prefab" or "fph_mittens_m.prefab"
                or "fph_rabbitskinmittens_m.prefab" or "fph_skigloves_m.prefab" or "fph_workgloves_m.prefab";
            if (retarget)
                model = PlayerManager.m_VoicePersona == VoicePersona.Female ? "fph_barehands_f.prefab" : "fph_barehands_m.prefab";

            bool bound;
            // Clusters are supported by the actual palm, including gloves.
            if (gear.name is "GEAR_Hardwood" or "GEAR_Softwood" or "GEAR_Acorn" or "GEAR_Firelog"
                or "GEAR_Potato" or "GEAR_PotatoCooked" or "GEAR_StumpRemover")
                return BindPalmCarryGrip(hand, gear, visual, gear.name switch
                {
                    "GEAR_StumpRemover" => "OBJ_PotassiumNitrateMesh",
                    "GEAR_Acorn" or "GEAR_Potato" or "GEAR_PotatoCooked" => folded.Mesh,
                    _ => shaft.MeshName,
                });
            if (book.MeshName != null) bound = BindBookGrip(hand, gear, visual, model, book);
            else if(fish.MeshName!=null && !fish.Fillet && GetGripCalibrationPose(gear,hand.Right,false)==null)
            {
                // In the absence of a touch (e.g. inventory), support the body
                // behind the gills. A physical grasp replaces this station.
                var frame=Quaternion.LookRotation(visual.NativePalmAlong,visual.NativePalmNormal);
                var rotation=Quaternion.Inverse(hand.Right?RightHandGripRotationOffset:LeftHandGripRotationOffset)
                    *FishDisplayRotation(gear.name);
                var profile=SectionsForFish(fish.MeshName);
                var z=Mathf.Lerp(profile.First,profile.Last,fish.OppositeEnd?.38f:.62f);
                var binding=new UtilityGripBinding{Hand=visual,Gear=gear};
                HoldFish(binding,fish,new Vector3(0,0,z),rotation,frame,hand.PreviewScale??gear.transform.lossyScale);
                hand.UtilityGrip=binding;
                return true;
            }
            else if (fish.MeshName != null) bound = BindFishGrip(hand, gear, visual, model, fish);
            else if (bowl != null) bound = BindBowlGrip(hand, gear, visual, model, bowl);
            else if (shaft.MeshName != null) bound = BindStockShaftGrip(hand, gear, visual, model, shaft);
            else if (folded.Mesh != null) bound = BindFoldedEdgeGrip(hand, gear, visual, model, folded);
            else if (pinch.MeshName != null) bound = BindThinPinchGrip(hand, gear, visual, model, pinch);
            else if (cookware) bound = BindCookwareGrip(hand, gear, visual, model);
            else if (stockFlask) bound = BindStockToolGrip(hand, gear, visual, model);
            else if (gear.name is "GEAR_Crampons" or "GEAR_ImprovisedCrampons")
            {
                // Both halves form one mesh. Take the exposed metal edge,
                // away from the void between the two native parts.
                bound = gear.GetComponentsInChildren<MeshFilter>(false).Any(f => f?.sharedMesh?.name == palmCarryMesh)
                    && (gear.transform.lossyScale - Vector3.one).sqrMagnitude <= .018f * .018f
                    && BindEdgePads(hand, gear, visual, model,
                        gear.name == "GEAR_Crampons" ? new Vector3(.089f, .083f, .148f) : new Vector3(.088f, .083f, .153f),
                        false, false, new Vector3(.147f, .227f, .27f), Quaternion.Euler(0f, 180f, 90f));
            }
            else if (palmCarryMesh != null) return BindPalmCarryGrip(hand, gear, visual, palmCarryMesh);
            else if (carry.Mesh != null) bound = BindStockCarryGrip(hand, gear, visual, model, carry);
            else if (BindSharedToolGrip(hand, gear, visual, model, displayedTool)) bound = true;
            else if (exactTool) bound = BindExactToolHandle(hand, gear, visual, model, displayedTool);
            else if (gear.name == "GEAR_Firestriker") bound = BindFirestrikerGrip(hand, gear, visual, model);
            else bound = BindFittedMeshGrip(hand, gear, visual, model);

            if (bound && retarget)
            {
                // The two approved bare hand assets share left/right reference
                // axes. Express the established grip in the current native
                // glove palm basis, without rescaling or reflecting the item.
                var bareFrame = hand.Right
                    ? new Quaternion(.0601868f, -.0112225f, .6927387f, .7185852f)
                    : new Quaternion(-.6636161f, .7473027f, -.0134957f, .0311491f);
                var actualFrame = Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal);
                var rotation = actualFrame * Quaternion.Inverse(bareFrame);
                var binding = hand.UtilityGrip;
                binding.HandPoint = visual.NativePalmWrist + rotation * (binding.HandPoint - visual.NativePalmWrist);
                binding.HandRotation = rotation * binding.HandRotation;
            }
            if (bound && gear.name == "GEAR_WoodMatches")
                TryAlignNativeWoodBox(hand.UtilityGrip,hand.Right);
            return bound;
        }
        catch
        {
            // An unsupported source retains its ordinary physical grab.
            return false;
        }
    }

    private static void TryAlignNativeWoodBox(UtilityGripBinding binding,bool right)
    {
        if (binding?.Hand?.HasNativePalmFrame != true || !binding.FixedWoodMatch) return;
        var prop = GameManager.GetPlayerAnimationComponent()?.m_LeftPropPoint?.transform;
        var wrist = FindTravoisWrist(prop, "LeftWristJoint");
        if (!wrist || !prop || prop.parent?.name != "LeftPalm") return;
        // FPH_Matchbox is attached at this original prop point with identity
        // local rotation. Its native box and the world sleeve share X/Y/Z
        // dimensions. Transfer the authored prop pose between anatomical palms.
        var bones = wrist.GetComponentsInChildren<Transform>(true);
        Transform Bone(string suffix) => bones.SingleOrDefault(t => t.name.EndsWith(suffix,StringComparison.Ordinal));
        var index = Bone("HandIndex1");
        var middle = Bone("HandMiddle1");
        var ring = Bone("HandRing1");
        var pinky = Bone("HandPinky1");
        if (!index || !middle || !ring || !pinky) return;
        var along = (index.position+middle.position+ring.position+pinky.position)*.25f-wrist.position;
        var length = along.magnitude;
        var across = Vector3.ProjectOnPlane(index.position-pinky.position,along);
        if (length<.02f || length>.2f || across.sqrMagnitude<.00001f) return;
        var visual = binding.Hand;
        var curlSide = Mathf.Sign(Vector3.Dot(Vector3.Cross(visual.NativePalmAlong,
            visual.NativePalmAcross),visual.NativePalmNormal));
        var original = Quaternion.LookRotation(along.normalized,
            Vector3.Cross(along,across).normalized*curlSide*(right?-1f:1f));
        var local = Quaternion.Inverse(original)*prop.rotation;
        var point = Quaternion.Inverse(original)*(prop.position-wrist.position);
        if (right)
        {
            local = new Quaternion(local.x,-local.y,-local.z,local.w);
            point.x = -point.x;
        }
        var palm = Quaternion.LookRotation(visual.NativePalmAlong,visual.NativePalmNormal);
        binding.HandRotation = palm*local*Quaternion.AngleAxis(180f,Vector3.right);
        binding.HandPoint = visual.NativePalmWrist+palm*point*(visual.NativePalmLength/length);
    }

    private static bool BindFirestrikerGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model)
    {
        if (gear.m_FireStarterItem == null) return false;
        // The firestriker and the narrow hammer shaft are round handles.
        // Reuse the supported stock-tool pose and seat the original rod at
        // its own measured cross section. Close slightly on the thinner rod.
        if (!TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || (bounds.size - new Vector3(.24884f, .04702f, .04702f)).sqrMagnitude > .012f * .012f)
            return false;
        return BindKnifeHandleReference(hand, gear, visual, model, new Vector3(-.045f, .02351f, 0f),
            Quaternion.identity, exactTool: false);
    }

    private static bool BindKnifeHandleReference(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, Vector3 contact, Quaternion itemAxes, bool exactTool, float palmDepth = 0f,
        Vector3? fingerChannels = null, float palmNormalOffset = 0f, float palmAcrossOffset = 0f,
        float palmTilt = 0f)
    {
        // The unscaled wrist-to-handle points and orientations come from the actual
        // established bare knife hold, with a more opposed native thumb channel.
        var channels = fingerChannels ?? new Vector3(.62f, .62f, .42f);
        var pose = hand.Right
            ? new MeshGripPose(new Vector3(-.02987f, -.01187f, .10333f), new Quaternion(-.684584f, -.684584f, -.177046f, .177045f), channels)
            : new MeshGripPose(new Vector3(-.02963f, -.00952f, -.10852f), new Quaternion(-.251258f, .099387f, .615325f, .740518f), channels);
        if (palmDepth != 0f)
            pose = pose with { WristOffset = pose.WristOffset - BareGripPalmFrame(hand.Right) * (Vector3.forward * palmDepth) };
        if (palmNormalOffset != 0f || palmAcrossOffset != 0f)
            pose = pose with { WristOffset = pose.WristOffset
                + BareGripPalmFrame(hand.Right) * new Vector3(palmAcrossOffset, palmNormalOffset, 0f) };
        if (palmTilt != 0f)
        {
            var palm = BareGripPalmFrame(hand.Right);
            pose = pose with { MeshRotation = Quaternion.AngleAxis(palmTilt, palm * Vector3.right) * pose.MeshRotation };
        }
        if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
            pose = RetargetBareReference(pose, visual, hand.Right);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels, ItemCentre = contact,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation * itemAxes, ExactToolHandle = exactTool,
        };
        return true;
    }

    private static bool BindRoundShaftGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, Vector3 contact, Quaternion correction)
    {
        if (StockToolPoseForHand("GEAR_Hammer", model, hand.Right) is not { } shaft)
            return false;
        var pose = shaft.Hand;
        var channels = new Vector3(Mathf.Min(1f, pose.Channels.x + .04f),
            Mathf.Min(1f, pose.Channels.y + .03f), Mathf.Min(1f, pose.Channels.z + .08f));
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = channels,
            ItemCentre = contact,
            HandPoint = visual.NativePalmWrist + pose.WristOffset,
            HandRotation = pose.MeshRotation * correction,
        };
        return true;
    }

    private static bool BindFittedMeshGrip(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model)
    {
        var correction = Quaternion.identity;
        MeshGripPose pose = default;
        bool fitted;
        Vector3 authoredSize;
        Vector3? alternateSize = null;
        Vector3? itemPoint = null;
        float openFingers = 0f;
        bool fixedWoodMatch = false;
        switch (gear.name)
        {
            case "GEAR_WoodMatches":
                pose = FixedWoodMatchPose(model, hand.Right);
                fixedWoodMatch = pose.Channels != Vector3.zero;
                fitted = gear.m_FireStarterItem != null && (fixedWoodMatch || TryWoodMatchesPose(model, hand.Right, out pose));
                authoredSize = new Vector3(.10334f, .020f, .048f);
                // Only the native wood box LOD is turned about X under the item root.
                correction = Quaternion.AngleAxis(180f, Vector3.right);
                break;
            case "GEAR_PackMatches":
                fitted = gear.m_FireStarterItem != null;
                authoredSize = new Vector3(.080f, .01346f, .06508f);
                break;
            case "GEAR_EmergencyStim":
                return gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == "GEAR_EmergencyStim")
                    && TryGetActiveGearLocalVisualBounds(gear, out var barrel)
                    && (barrel.size - new Vector3(.15833f, .02908f, .02916f)).sqrMagnitude < .012f * .012f
                    && BindSharedShaft(hand, gear, visual, model, new Vector3(.003f, .014f, 0f),
                        Quaternion.AngleAxis(5f, Vector3.up));
            case "GEAR_CannedBeansB":
            case "GEAR_CannedPeasAndCarrots":
            case "GEAR_CannedPineapple":
                fitted = gear.m_FoodItem != null
                    && gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == "CannedFoodMesh_LOD0")
                    && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.1060f, .1240f, .1090f);
                openFingers = .16f;
                break;
            case "GEAR_CannedCorn":
            case "GEAR_CannedBeans":
            case "GEAR_CondensedMilk":
                fitted = gear.m_FoodItem != null
                    && gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name
                        is "CannedFoodMesh_LOD0" or "CondensedMilkMesh_LOD0")
                    && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = gear.name == "GEAR_CondensedMilk" ? new Vector3(.109f, .124f, .104f)
                    : new Vector3(.108f, .157f, .108f);
                openFingers = .16f;
                break;
            case "GEAR_DogFood":
            case "GEAR_TomatoSoupCan":
            case "GEAR_PinnacleCanPeaches":
            case "GEAR_RecycledCan":
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name
                    is "DogFoodMesh_LOD0" or "TomatoSoupCanMesh_LOD0" or "CannedFoodMesh_LOD0" or "CannedFoodUsedMesh_LOD0")
                    && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = gear.name == "GEAR_RecycledCan" ? new Vector3(.1127f, .1618f, .1135f)
                    : new Vector3(.106f, .157f, .109f);
                if (gear.name != "GEAR_RecycledCan")
                    alternateSize = new Vector3(.1095f, .240f, .1125f);
                // Use the body of the open can and leave its extended lid clear.
                itemPoint = new Vector3(0f, .079f, 0f);
                openFingers = .16f;
                break;
            case "GEAR_CookingOil":
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name
                    == "OBJ_CookingOil_Jar_Glass_LOD0") && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.079f, .270f, .080f);
                alternateSize = new Vector3(.0858f, .276f, .090f);
                break;
            case "GEAR_Canister":
            case "GEAR_Broth":
            case "GEAR_UncookedBroth":
            case "GEAR_Salt":
            case "GEAR_PeanutButter":
            case "GEAR_MapleSyrup":
            case "GEAR_OatsTin":
            case "GEAR_Pickles":
                // The native containers have an upright cylindrical body. Keep
                // the grip below the syrup's shoulder and its off-centre loop.
                var (potMesh, potSize, band, extraOpening) = gear.name switch
                {
                    "GEAR_Canister" => ("OBJ_Respirator_Canister_LOD0", new Vector3(.0981f, .0554f, .0965f), .027f, .12f),
                    "GEAR_Broth" or "GEAR_UncookedBroth" => ("OBJ_Broth_Jar_Glass_LOD0", new Vector3(.16975f, .24640f, .16144f), .110f, .24f),
                    "GEAR_Salt" => ("OBJ_Salt_Jar_Glass_LOD0", new Vector3(.1474f, .1425f, .1300f), .058f, .19f),
                    "GEAR_PeanutButter" => ("PeanutButterMesh_LOD0", new Vector3(.095f, .158f, .095f), .076f, .10f),
                    "GEAR_MapleSyrup" => ("OBJ_MapleSyrupBottle_geo_LOD0", new Vector3(.132f, .213f, .115f), .081f, .16f),
                    "GEAR_OatsTin" => ("OBJ_OatsTin_LOD0", new Vector3(.144f, .251f, .148f), .115f, .21f),
                    _ => ("OBJ_Pickles_LOD0", new Vector3(.138f, .201f, .131f), .087f, .19f),
                };
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == potMesh)
                    && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = potSize;
                if (gear.name is "GEAR_Broth" or "GEAR_UncookedBroth")
                    alternateSize = new Vector3(.15161f, .24640f, .14419f);
                itemPoint = new Vector3(0f, band, 0f);
                openFingers = extraOpening;
                break;
            case "GEAR_LampFuel":
            case "GEAR_LampFuelFull":
            case "GEAR_Accelerant":
                bool lampFuel = gear.name != "GEAR_Accelerant";
                string fuelMesh = lampFuel ? "LampFuelMesh" : "AccelerantLighterFuel_LOD0";
                fitted = (lampFuel || gear.m_FireStarterItem != null)
                    && gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == fuelMesh)
                    && TryPainkillerBottleGrip(model, hand.Right, out pose);
                authoredSize = lampFuel ? new Vector3(.107f, .210f, .042f) : new Vector3(.08985f, .24323f, .04971f);
                alternateSize = lampFuel ? null : new Vector3(.08536f, .19310f, .04553f);
                itemPoint = new Vector3(0f, .090f, 0f);
                openFingers = lampFuel ? .10f : .06f;
                // The old right bottle profile has an inverted authored axis.
                // Turn this particular bottle inside that same wrap so the nozzle stays exposed.
                var manualFrame = hand.Right ? RightHandGripRotationOffset : LeftHandGripRotationOffset;
                if (Vector3.Dot(manualFrame * pose.MeshRotation * Vector3.up, Vector3.up) < 0f)
                    correction = Quaternion.AngleAxis(180f, Vector3.right);
                break;
            case "GEAR_CoffeeTin":
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == "OBJ_CoffeeTin_LOD0")
                    && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.12908f, .17644f, .12276f);
                openFingers = .20f;
                break;
            case "GEAR_NewsprintRoll":
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name
                    == "NewspaperRollMesh") && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.14486f, .06690f, .42930f);
                itemPoint = new Vector3(0f, .0334f, -.020f);
                correction = Quaternion.AngleAxis(-90f, Vector3.right);
                openFingers = .10f;
                break;
            case "GEAR_Soda":
            case "GEAR_SodaOrange":
            case "GEAR_SodaGrape":
            case "GEAR_SodaEnergy":
                fitted = gear.m_FoodItem != null && TrySodaCanGrip(model, hand.Right, out pose);
                authoredSize = gear.name=="GEAR_SodaEnergy"?new Vector3(.06835f,.12772f,.07036f):new Vector3(.0754f, .1244f, .0716f);
                    break;
            case "GEAR_BottlePainKillers":
            case "GEAR_BottleAntibiotics":
                fitted = gear.m_FirstAidItem != null && TryPainkillerBottleGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.0593f, .1059f, .0593f);
                break;
            case "GEAR_GranolaBar":
            case "GEAR_CandyBar":
            case "GEAR_EnergyBar":
                return BindSnackBarGrip(hand, gear, visual, model);
            case "GEAR_CookedBarPemmican":
            case "GEAR_UncookedBarPemmican":
                fitted = gear.GetComponentsInChildren<MeshFilter>(true).Any(filter =>
                    filter?.sharedMesh?.name == "OBJ_Pemmican_LOD0")
                    && TryGranolaBarGrip(model, hand.Right, out pose);
                authoredSize = new Vector3(.12942f, .05248f, .07784f);
                correction = Quaternion.AngleAxis(90f, Vector3.up);
                openFingers = .14f;
                break;
            case "GEAR_BottleHydrogenPeroxide":
            case "GEAR_BottleVitaminC":
                return BindOrdinaryUtilityGrip(hand, gear, visual, model);
            default:
                return false;
        }
        bool recycled = gear.name=="GEAR_RecycledCan" && gear.GetComponent<CookingPotItem>();
        if (fitted && (recycled || (gear.m_FoodItem && gear.m_FoodItem.m_GearRequiredToOpen && CanWithRim(gear.name))
            || gear.name is "GEAR_Soda" or "GEAR_SodaOrange" or "GEAR_SodaGrape" or "GEAR_SodaEnergy"))
        {
            // Use identical thumb side and wrist basis for the original drinks
            // and the cooking can. The latter is wider even when empty.
            var snack = NarrowFaceReference(hand.Right);
            var up=pose.MeshRotation*Vector3.up;
            var fit=snack.MeshRotation*Quaternion.AngleAxis(90f,Vector3.right);
            if(Vector3.Dot(fit*Vector3.up,up)<0)fit*=Quaternion.AngleAxis(180f,Vector3.right);
            pose = new MeshGripPose(snack.WristOffset,fit,new Vector3(.255f,.285f,.075f));
            if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
                pose=RetargetBareReference(pose,visual,hand.Right);
            if(recycled || gear.m_FoodItem?.m_GearRequiredToOpen==true)openFingers=Mathf.Max(openFingers,.20f);
        }
        if (!fitted) return false;
        // Never let the cooking contents, water mesh or steam move the grip.
        Bounds bounds;
        if (recycled)
        {
            var body=gear.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f?.sharedMesh?.name
                is "CannedFoodMesh_LOD0" or "CannedFoodUsedMesh_LOD0");
            if(!body)return false;
            var local=body.sharedMesh.bounds;
            var matrix=gear.transform.worldToLocalMatrix*body.transform.localToWorldMatrix;
            bounds=new Bounds(matrix.MultiplyPoint3x4(local.center),
                Abs(matrix.MultiplyVector(Vector3.right*local.size.x))+
                Abs(matrix.MultiplyVector(Vector3.up*local.size.y))+
                Abs(matrix.MultiplyVector(Vector3.forward*local.size.z)));
            itemPoint=bounds.center;
        }
        else if (!TryGetActiveGearLocalVisualBounds(gear, out bounds)) return false;
        if ((bounds.size - authoredSize).sqrMagnitude > .012f * .012f
            && !HasAlternateLooseBounds(gear.name, bounds.size)
            && (alternateSize is not { } alternate || (bounds.size - alternate).sqrMagnitude > .012f * .012f))
            return false;
        if (gear.name is "GEAR_LampFuel" or "GEAR_LampFuelFull")
            return BindEdgePads(hand, gear, visual, model, new Vector3(.036f, .093f, 0f), false, false,
                new Vector3(.025f, .105f, .04f), Quaternion.Euler(90f, 0f, -90f));
        if (gear.name == "GEAR_PackMatches")
        {
            pose = ClosedCoverReference(true, hand.Right).Pose;
            if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
                pose = RetargetBareReference(pose, visual, hand.Right);
            pose = pose with { Channels = new Vector3(.121f, .222f, .185f) };
            itemPoint = new Vector3(0f, .0048f, -.019f);
        }
        if (gear.name is "GEAR_BottleAntibiotics" or "GEAR_BottlePainKillers"
            && (gear.transform.lossyScale - Vector3.one).sqrMagnitude <= .008f * .008f)
            return BindSharedShaft(hand, gear, visual, model, new Vector3(0f, .041f, 0f),
                Quaternion.AngleAxis(-90f, Vector3.forward));
        // The extra height of a raised lid must not pull the hand up.
        if (gear.name is "GEAR_CannedPineapple" or "GEAR_CondensedMilk")
            itemPoint = new Vector3(0f, .062f, 0f);
        if (gear.name is "GEAR_CannedCorn" or "GEAR_CannedBeans")
            itemPoint = new Vector3(0f, .079f, 0f);
        // Keep the hand fixed. Lower the grasp band along each actual can,
        // including opened lids whose bounds no longer centre on the can.
        if (CanWithRim(gear.name))
            itemPoint=(itemPoint??bounds.center)-Vector3.up*.014f;
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = itemPoint ?? bounds.center,
            Channels = new Vector3(Mathf.Max(0f, pose.Channels.x - openFingers),
                Mathf.Max(0f, pose.Channels.y - openFingers), Mathf.Max(0f, pose.Channels.z - openFingers)),
            HandPoint = visual.NativePalmWrist + pose.WristOffset, HandRotation = pose.MeshRotation * correction,
            FixedWoodMatch = fixedWoodMatch,
        };
        return true;
    }

    private static void AlignUtilityGrip(PhysicalHandGrabState hand, Transform anchor,
        ref Vector3 position, ref Quaternion rotation)
    {
        if(hand.KeepTouch) {
            position=anchor.position+anchor.rotation*hand.PositionOffset;
            rotation=anchor.rotation*hand.RotationOffset;
            return;
        }
        var binding = hand.UtilityGrip;
        if (binding == null || binding.Gear != hand.HeldItem || binding.Hand.PoseRenderer == null)
            return;
        var trackedHand = binding.Hand.PoseRenderer.transform;
        var scale=hand.PreviewScale ?? binding.Gear.transform.lossyScale;
        rotation = trackedHand.rotation * binding.HandRotation;
        position = trackedHand.TransformPoint(binding.HandPoint)
            - rotation * Vector3.Scale(binding.ItemCentre, scale);
        if (binding.Seating is { } seating)
        {
            float u = Mathf.Clamp01((Time.unscaledTime - seating.Start) / seating.Duration);
            if (u >= 1f) binding.Seating = null;
            else
            {
                // Interpolate at the point actually touched. Interpolating a
                // distant root sweeps long sticks and rails away from the hand.
                u = u * u * (3f - 2f * u);
                var contact = Vector3.Scale(seating.Sample, scale);
                var from = trackedHand.position + trackedHand.rotation * seating.Offset;
                var to = position + rotation * contact;
                rotation = Quaternion.Slerp(trackedHand.rotation * seating.Rotation, rotation, u);
                position = Vector3.Lerp(from, to, u) - rotation * contact;
            }
        }
        var inverse = Quaternion.Inverse(anchor.rotation);
        hand.PositionOffset = inverse * (position - anchor.position);
        hand.RotationOffset = inverse * rotation;
    }
}
