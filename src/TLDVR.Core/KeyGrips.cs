using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct ThinPinch(string MeshName, Vector3 Size, Vector3 Contact,
        float Scale = 2f, float Turn = -145f, Vector3 Extension = default, float Opening = 0f);

    private static ThinPinch ThinPinchSource(string gear) => gear switch
    {
        "GEAR_BIKey1" or "GEAR_BIKey2" or "GEAR_BRKey1" or "GEAR_BRKey2" or "GEAR_MountainTownFarmKey"
        or "GEAR_Tale2_CorpseKey" or "GEAR_VisorNoteACKey1" or "GEAR_VisorNoteDPKey1"
            => new ThinPinch("farmhouse_key:Mountain_farm_key:GEAR_MountainTownFarmKey",
                new Vector3(.04611f, .00298f, .02004f), new Vector3(.009f, .0015f, 0f), Extension: Vector3.left),
        "GEAR_LangstonMineLockboxKey1" or "GEAR_VisorNoteBlackrockKey3" or "GEAR_VisorNoteHRVKey1"
        or "GEAR_VisorNoteMLKey2" or "GEAR_VisorNoteMLKey3" or "GEAR_VisorNoteMTKey1"
            => new ThinPinch("MT_lock_box_key:MT_lock_box_key:GEAR_MountainTownLockBoxKey",
                new Vector3(.03080f, .00660f, .02164f), new Vector3(.006f, .003f, 0f), Extension: Vector3.left),
        "GEAR_LangstonMineKey1" => new ThinPinch("bank_manager_house_key:BM_house_key_tweak:pCube1",
            new Vector3(.04230f, .00313f, .01957f), new Vector3(.009f, .0016f, 0f), Extension: Vector3.left),
        "GEAR_Tale2_LockerKey" => new ThinPinch("GEAR_Basement_Key_EP3",
            new Vector3(.04529f, .00562f, .01727f), new Vector3(.010f, .0001f, 0f), Extension: Vector3.left),
        "GEAR_Tale3_ForemanRefugeKey" => new ThinPinch("GEAR_ForemanKey",
            new Vector3(.04536f, .00300f, .01956f), new Vector3(.008f, 0f, 0f), Extension: Vector3.left),
        "GEAR_Line" => new ThinPinch("FishingLineMesh", new Vector3(.06327f, .00377f, .29325f),
            new Vector3(-.02030f, .00252f, -.12093f), 1f, Extension: Vector3.forward),
        "GEAR_HookAndLine" => new ThinPinch("FishingHookLineMesh", new Vector3(.1068f, .0117f, .3215f),
            new Vector3(-.047f, .0018f, -.113f), 1f, Extension: new Vector3(-.573576f, 0f, .819152f)),
        "GEAR_FishingBaitA" => new ThinPinch("OBJ_FishingBait_A", new Vector3(.0493f, .0162f, .1589f),
            new Vector3(.011f, .002f, .044f), 1f, Extension: new Vector3(-.06071f, 0f, -.99816f)),
        "GEAR_FishingLureA" => new ThinPinch("OBJ_FishingLure_A", new Vector3(.1569f, .0319f, .1424f),
            new Vector3(-.068f, -.001f, -.009f), 1f, Extension: new Vector3(.94063f, 0f, .33942f)),
        // The native child has a yaw. The binding compares the transformed
        // renderer box, while the actual pinch point stays in gear coordinates.
        "GEAR_FishingLureB" => new ThinPinch("OBJ_FishingLure_B", new Vector3(.24402f, .05334f, .20289f),
            new Vector3(.030f, 0f, -.009f), 1f, Extension: new Vector3(-.97117f, 0f, .23837f)),
        "GEAR_FishingLureC" => new ThinPinch("OBJ_FishingLure_C", new Vector3(.2188f, .0608f, .2311f),
            new Vector3(-.045f, .009f, -.063f), 1f, Extension: new Vector3(-.36794f, 0f, .92985f)),
        "GEAR_FishingLureD" => new ThinPinch("OBJ_FishingLure_D", new Vector3(.2279f, .1199f, .1581f),
            new Vector3(.087f, .007f, .001f), 1f, Extension: new Vector3(-.90311f, 0f, -.42941f)),
        "GEAR_Hook" => new ThinPinch("FishingHookMesh", new Vector3(.0673f, .0061f, .1558f),
            new Vector3(-.017f, 0f, -.065f), 1f, Extension: new Vector3(.14755f, 0f, .98905f)),
        "GEAR_CougarClaw" => new ThinPinch("CougarClawMesh", new Vector3(.0583f, .0260f, .0933f),
            new Vector3(.003f, 0f, .026f), 1f, Extension: new Vector3(.03295f, 0f, -.99946f)),
        "GEAR_CrowFeather" => new ThinPinch("Crow_feather", new Vector3(.0459f, .0051f, .1341f),
            new Vector3(-.015f, .002f, -.051f), 1.35f, Extension: new Vector3(.18664f, 0f, .98243f)),
        "GEAR_ArrowHead" => new ThinPinch("Arrowhead", new Vector3(.0811f, .0059f, .0245f),
            new Vector3(-.033f, .0014f, 0f), 1.2f, Extension: new Vector3(.99979f, 0f, -.02072f)),
        "GEAR_ArrowManufacturedHead " => new ThinPinch("GEAR_ArrowManufacturedHead", new Vector3(.09439f, .01234f, .04294f),
            new Vector3(.023f, 0f, 0f), 1.2f, Extension: Vector3.left, Opening: .035f),
        "GEAR_Bullet" => new ThinPinch("OBJ_RifleAmmoSingleBullet", new Vector3(.01842f, .01842f, .04272f),
            new Vector3(0f, 0f, -.011f), 1f, Extension: Vector3.forward, Opening: .18f),
        "GEAR_ArrowShaft" => new ThinPinch("Arrow_new", new Vector3(.7258f, .0148f, .0133f),
            new Vector3(-.2029f, .0008f, .0009f), 1f),
        "GEAR_ArrowManufacturedShaft" => new ThinPinch("GEAR_ArrowManufacturedShaft", new Vector3(.6956f, .0133f, .0148f),
            new Vector3(-.2029f, 0f, -.0008f), 1f),
        _ => default,
    };

    private static bool BindThinPinchGrip(PhysicalHandGrabState hand, GearItem gear, MotionHandVisual visual,
        string model, ThinPinch source)
    {
        if ((gear.transform.lossyScale - source.Scale * Vector3.one).sqrMagnitude > .018f * .018f
            || !gear.GetComponentsInChildren<MeshFilter>(true).Any(filter => filter?.sharedMesh?.name == source.MeshName)
            || !TryGetActiveGearLocalVisualBounds(gear, out var bounds)
            || (bounds.size - source.Size).sqrMagnitude > .006f * .006f)
            return false;

        Vector3 pinch;
        MeshGripPose pose;
        float turn;
        if (source.Extension != Vector3.zero)
        {
            if (TipPinchPose(model, hand.Right) is not { } tip) return false;
            pose = tip;
            pinch = Vector3.zero;
            turn = Vector3.SignedAngle(source.Extension, Vector3.forward, Vector3.up);
        }
        else
        {
            if (!TryCardboardMatchesPose(model, hand.Right, out pose)) return false;
            pinch = new Vector3(-.019f, .001f, .031f);
            turn = source.Turn;
            pose = pose with { Channels = new Vector3(pose.Channels.x,
                Mathf.Min(1f, pose.Channels.y + .025f), Mathf.Min(1f, pose.Channels.z + .035f)) };
        }
        hand.UtilityGrip = new UtilityGripBinding
        {
            Gear = gear, Hand = visual, ItemCentre = source.Contact,
            Channels = new Vector3(gear.name == "GEAR_HookAndLine" ? .22f : pose.Channels.x,
                Mathf.Max(0f, pose.Channels.y - source.Opening), pose.Channels.z - source.Opening),
            HandPoint = visual.NativePalmWrist + pose.WristOffset + pose.MeshRotation * pinch,
            HandRotation = pose.MeshRotation * Quaternion.AngleAxis(turn, Vector3.up),
        };
        return true;
    }
}
