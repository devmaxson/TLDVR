using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool UsesCanonicalHatchetGrip(string gearName, bool right)
    {
        if (gearName != "GEAR_Hatchet") return false;
        var side = right ? "right" : "left";
        var family = $"hatchet:{side}";
        var item = $"native-handle:{gearName}:{side}";
        if (_gripCalibrationPoses.ContainsKey(item) ||
            _gripCalibrationPoses.ContainsKey($"{GripSeriesKeyPrefix}{gearName}:{item}"))
            return false;
        if (_gripCalibrationPoses.ContainsKey($"{GripSeriesKeyPrefix}{gearName}:{family}"))
            return true;
        if (!_gripCalibrationPoses.TryGetValue(family, out var saved)) return false;

        // The F8 development file includes the same values as the shipped
        // legacy profile. Migrate those values by selection only. An edited
        // family still needs its original controller-local coordinate frame.
        var old = DefaultGripCorrections[family];
        return !saved.Position.Equals(old.Position) || !saved.Euler.Equals(old.Euler)
            || !saved.HandEuler.Equals(old.HandEuler) || saved.HandClosure != old.HandClosure
            || saved.HandThumb != old.HandThumb;
    }

    private GripCalibrationPose HammerHandCorrection(PhysicalHandGrabState hand)
    {
        if (hand.UtilityGrip is not { ExactToolHandle: true, LegacyHammerCurl: true } grip || grip.Gear == null
            || grip.Gear != hand.HeldItem || grip.Gear.name != "GEAR_Hammer") return null;
        var side = hand.Right ? "right" : "left";
        return _gripCalibrationPoses.GetValueOrDefault($"heavy-hammer:{side}")
            ?? (hand.Right ? DefaultHammerRight : DefaultHammerLeft);
    }

    private static bool IsExactToolHandle(GearItem gear) =>
        gear?.name is "GEAR_HatchetImprovised" or "GEAR_Prybar" or "GEAR_Hatchet" or "GEAR_Hammer"
            or "GEAR_Water500ml" or "GEAR_Water1000ml" or "GEAR_JerrycanRusty" or "GEAR_CanOpener"
            or "GEAR_SimpleTools" or "GEAR_HighQualityTools" or "GEAR_WoodworkingTools"
        || CupSource(gear?.name).MeshName != null;

    private static bool BindExactToolHandle(PhysicalHandGrabState hand, GearItem gear,
        MotionHandVisual visual, string model, Bounds? display)
    {
        if (gear.name is not ("GEAR_HatchetImprovised" or "GEAR_Prybar"))
            return BindStockToolGrip(hand, gear, visual, model);

        bool improvisedHatchet = gear.name == "GEAR_HatchetImprovised";
        var nativeSize = improvisedHatchet ? new Vector3(2.4677f, .2754f, .5247f) : new Vector3(.7255f, .0928f, .1299f);
        if (!TryToolGripBounds(gear, display, out var bounds)
            || (bounds.size - nativeSize).sqrMagnitude > .018f * .018f)
            return false;

        if (improvisedHatchet && (gear.transform.lossyScale - Vector3.one * .22f).sqrMagnitude <= .008f * .008f)
            return BindRecoveredRoundHandle(hand, gear, visual, model);

        if (!improvisedHatchet && (gear.transform.lossyScale - Vector3.one).sqrMagnitude <= .008f * .008f)
        {
            // The straight metal section is a thin strip. Seat its flat sides
            // between the thumb and the pads. Keep the bend on the native mesh.
            var flat = NarrowFaceReference(hand.Right);
            if (model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab")
                flat = RetargetBareReference(flat, visual, hand.Right);
            hand.UtilityGrip = new UtilityGripBinding
            {
                Gear = gear, Hand = visual, Channels = flat.Channels, ExactToolHandle = true,
                ItemCentre = new Vector3(-.115f, .023f, -.017f),
                HandPoint = visual.NativePalmWrist + flat.WristOffset,
                HandRotation = flat.MeshRotation * Quaternion.LookRotation(hand.Right ? Vector3.down : Vector3.up, Vector3.right),
            };
            return true;
        }

        var fit = NativeToolHandlePose(improvisedHatchet, model, hand.Right);
        if (fit is not { } pose) return false;
        // Both pivot points came from the exact authored straight handle, in
        // the native prefab root. AlignUtilityGrip applies the live root scale.
        var pivot = improvisedHatchet ? new Vector3(-.704545f, 0f, -.018182f) : new Vector3(-.115f, .036f, -.017f);
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, Channels = pose.Channels, ItemCentre = pivot,
            HandPoint = visual.NativePalmWrist + pose.WristOffset, HandRotation = pose.MeshRotation,
            ExactToolHandle = true,
        };
        return true;
    }

    private static bool TrySetCanonicalToolGrip(PhysicalHandGrabState hand, GearItem gear,
        Transform anchor, GripProfile profile)
    {
        if (!profile.CanonicalWorldGrip || !TryCreateDirectToolGripPose(gear, anchor, hand.Right, profile,
                out var position, out var rotation)) return false;
        hand.PositionOffset = position;
        hand.RotationOffset = rotation;
        return true;
    }

    private static void ApplyFieldToolFit(PhysicalHandGrabState hand, GearItem gear)
    {
        if(gear && hand.UtilityGrip is { } tool && tool.Hand!=null){
            if(gear.name is "GEAR_Hatchet" or "GEAR_MagnifyingLens")
                tool.HandPoint-=tool.Hand.NativePalmAlong*.012f;
            if(gear.name=="GEAR_Prybar" && tool.Contact==null) tool.HandRotation*=Quaternion.AngleAxis(180f,Vector3.right);
            if(gear.name=="GEAR_MagnifyingLens") tool.HandRotation*=Quaternion.AngleAxis(90f,Vector3.forward);
        }
    }

    private void RefreshHeldUtilityGrip(PhysicalHandGrabState hand, Transform anchor)
    {
        var gear = hand.HeldItem;
        if(!gear)return;
        if(hand.KeepTouch){
            // A new glove replaces the pose renderer, not the held reference frame.
            var replacement=_motionHandVisuals.Find(x=>x.Right==hand.Right && x.HasNativePalmFrame && x.PoseRenderer);
            if(hand.UtilityGrip!=null && replacement!=null)hand.UtilityGrip.Hand=replacement;
            return;
        }
        bool heldByExactToolFit = hand.UtilityGrip?.ExactToolHandle == true;
        var previous = hand.UtilityGrip;
        if (BindUtilityGrip(hand, gear) || (previous?.Contact!=null && gear!=null && BindLoosePalm(hand,gear)))
        {
            if (previous?.Gear == gear && previous?.Contact is { } pick)
            {
                ApplyWorldHold(hand, pick);
                hand.UtilityGrip.Seating = previous.Seating;
            }
            ApplyFieldToolFit(hand,gear);
        }
        else if (heldByExactToolFit)
            TrySetCanonicalToolGrip(hand, gear, anchor, GripProfiles.Resolve(gear.name, hand.DirectToolActive));
    }

    // Offline native handle and hand mesh fits in FB261's exact fit receipts.
    private static MeshGripPose? NativeToolHandlePose(bool improvisedHatchet, string model, bool right) =>
        (improvisedHatchet, model, right) switch
        {
            (true, "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0152270f, 0.0419708f, -0.0846921f),
                new Quaternion(0.6277947f, 0.5463623f, 0.3817532f, 0.4020280f),
                new Vector3(0.9198889f, 0.7912839f, 0.9363396f)),
            (true, "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0074022f, 0.0342929f, 0.0964206f),
                new Quaternion(-0.2148511f, -0.2312721f, 0.6373002f, 0.7029941f),
                new Vector3(0.9022684f, 0.3667603f, 0.8547622f)),
            (true, "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0307721f, 0.0323715f, -0.0836806f),
                new Quaternion(0.4304088f, 0.4608753f, 0.4577400f, 0.6267506f),
                new Vector3(0.7108101f, 0.6351623f, 0.6934785f)),
            (true, "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0336651f, 0.0255797f, 0.0840558f),
                new Quaternion(0.2876675f, 0.2290994f, 0.6353941f, 0.6789958f),
                new Vector3(0.6974394f, 0.4488552f, 0.6199357f)),
            (true, "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0244426f, 0.0410019f, -0.0825050f),
                new Quaternion(0.6120968f, 0.5101062f, 0.3940562f, 0.4580926f),
                new Vector3(0.7832522f, 0.5083031f, 0.7610665f)),
            (true, "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0330345f, 0.0286890f, 0.0922670f),
                new Quaternion(0.5247978f, 0.5320886f, 0.4551917f, 0.4840140f),
                new Vector3(0.5510702f, 0.7340004f, 0.6519462f)),
            (true, "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0313945f, 0.0300455f, -0.0904831f),
                new Quaternion(0.6768263f, 0.6502936f, 0.2296885f, 0.2574248f),
                new Vector3(0.6253138f, 0.8855989f, 0.7452880f)),
            (true, "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0339000f, 0.0190045f, 0.0930767f),
                new Quaternion(-0.5503851f, -0.5587618f, 0.3908236f, 0.4817867f),
                new Vector3(0.7395635f, 0.4019367f, 0.6599378f)),
            (false, "fph_basicgloves_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0354155f, 0.0133429f, -0.0433091f),
                new Quaternion(0.8200556f, 0.5161367f, -0.1287300f, 0.2110458f),
                new Vector3(0.7928668f, 0.9204572f, 0.5168509f)),
            (false, "fph_basicgloves_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0547021f, -0.0145206f, 0.0510700f),
                new Quaternion(-0.3505310f, -0.6559632f, 0.3877578f, 0.5445036f),
                new Vector3(0.2992600f, 0.7300311f, 0.5993527f)),
            (false, "fph_barehands_m.prefab", false) => new MeshGripPose(
                new Vector3(-0.0631503f, 0.0215084f, -0.0714178f),
                new Quaternion(0.4696628f, 0.3510906f, -0.6324184f, -0.5061612f),
                new Vector3(0.5784723f, 0.5546223f, 0.4791769f)),
            (false, "fph_barehands_m.prefab", true) => new MeshGripPose(
                new Vector3(-0.0441013f, -0.0125803f, 0.0517352f),
                new Quaternion(0.4439572f, 0.5160654f, 0.6350608f, 0.3650702f),
                new Vector3(0.3112948f, 0.7137322f, 0.4933754f)),
            (false, "fph_basicgloves_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0646197f, 0.0219754f, -0.0662840f),
                new Quaternion(0.5449803f, 0.3443581f, -0.6328854f, -0.4288006f),
                new Vector3(0.6014838f, 0.3927433f, 0.5524618f)),
            (false, "fph_basicgloves_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0567518f, 0.0176877f, 0.0487137f),
                new Quaternion(-0.3995500f, -0.6271032f, 0.3529731f, 0.5679009f),
                new Vector3(0.7168636f, 0.6491842f, 0.7810219f)),
            (false, "fph_barehands_f.prefab", false) => new MeshGripPose(
                new Vector3(-0.0534170f, 0.0081788f, -0.0688073f),
                new Quaternion(0.3517986f, 0.1626811f, -0.7327078f, -0.5593853f),
                new Vector3(0.2849479f, 0.6021242f, 0.9327299f)),
            (false, "fph_barehands_f.prefab", true) => new MeshGripPose(
                new Vector3(-0.0652160f, -0.0065649f, 0.0669751f),
                new Quaternion(0.3138364f, -0.0437132f, 0.6246700f, 0.7137109f),
                new Vector3(0.4043070f, 0.6017700f, 0.8668504f)),
            _ => null,
        };
}
