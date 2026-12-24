using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private enum TrialMount
    {
        None,
        Ears,
        Neck,
        Chest,
        Waist,
        Shoulder,
        Feet,
    }

    private static TrialMount MountOf(GearItem gear)
    {
        if (gear?.m_ClothingItem == null) return TrialMount.None;
        return gear.name switch {
            "GEAR_EarMuffs" => TrialMount.Ears,
            "GEAR_BasicWoolScarf" or "GEAR_CottonScarf" or "GEAR_WoolWrap" => TrialMount.Neck,
            "GEAR_BallisticVest" or "GEAR_NewsprintInsulation" or "GEAR_ImprovisedDownInsulation" => TrialMount.Chest,
            "GEAR_MooseHideBag" or "GEAR_ToolBelt" => TrialMount.Waist,
            "GEAR_RifleScabbardA" => TrialMount.Shoulder,
            "GEAR_Crampons" or "GEAR_ImprovisedCrampons" or "GEAR_NewsprintBootStuffing" => TrialMount.Feet,
            _ => TrialMount.None
        };
    }

    private bool TrialMountContact(TrialMount part, Vector3 anchor, out float distance)
    {
        distance = float.PositiveInfinity;
        if (part == TrialMount.None || !TryP5BodyFrame(out var origin, out var yaw, out var height))
            return false;
        var local = Quaternion.Inverse(yaw) * (anchor - origin);
        float side = local.x < 0 ? -1 : 1;
        Vector3 place;
        float radius;
        switch (part) {
            case TrialMount.Ears:
                place = new Vector3(side*.087f,height+.005f,.025f);
                radius = .10f;
                break;
            case TrialMount.Neck:
                place = new Vector3(0,height-.22f,.095f);
                radius = .115f;
                break;
            case TrialMount.Chest:
                place = new Vector3(0,height*.73f,.135f);
                radius = .16f;
                break;
            case TrialMount.Waist:
                place = new Vector3(side*.155f,height*.54f,.055f);
                radius = .16f;
                break;
            case TrialMount.Shoulder:
                place = new Vector3(side*.17f,height*.86f,-.09f);
                radius = .13f;
                break;
            case TrialMount.Feet:
                place = new Vector3(side*.12f,.135f,.08f);
                radius = .165f;
                break;
            default:
                return false;
        }
        distance = Vector3.Distance(local, place);
        return distance <= radius;
    }

    private readonly (int Item, Vector3 Centre)[] trialWearCentres = new (int, Vector3)[2];

    private bool TrialHatWearContact(PhysicalHandGrabState hand, Transform anchor, float padding)
    {
        const float fitMargin = .023f;
        if (TrialHeadContact(anchor.position, padding + fitMargin)) return true;
        var centre = HeldWearCentre(hand);
        return (centre - anchor.position).sqrMagnitude <= .20f * .20f
            && TrialHeadContact(centre, padding + fitMargin);
    }

    private Vector3 HeldWearCentre(PhysicalHandGrabState hand)
    {
        var gear = hand.HeldItem;
        int side = hand.Right ? 1 : 0;
        int item = gear.GetInstanceID();
        if (trialWearCentres[side].Item != item)
        {
            trialWearCentres[side] = (item, TryGetGearLocalVisualBounds(gear, out var bounds)
                ? bounds.center : Vector3.zero);
        }
        return gear.transform.TransformPoint(trialWearCentres[side].Centre);
    }

    private bool TrialGloveWearContact(PhysicalHandGrabState hand, Transform anchor, float padding)
    {
        var other = hand.Right ? _leftPhysicalGrab : _rightPhysicalGrab;
        var opposite = hand.Right ? _leftControllerAnchor : _rightControllerAnchor;
        if (opposite == null || HandOwnsItem(other) || !(hand.Right ? _leftControllerTracked : _rightControllerTracked))
            return false;
        if (trialRig?.FullBody != true) return TryP5ClothingZone(hand, anchor, out _);
        int side = hand.Right ? 0 : 1;
        Vector3 wrist = trialRig.Joint(trialWardrobe.Actor.hands[side].wrist).position;
        Vector3 elbow = trialRig.Joint(3 + 3 * side).position;
        Vector3 cuff = Vector3.MoveTowards(wrist, elbow, .082f);
        bool Touches(Vector3 point)
        {
            Vector3 axis = opposite.position - cuff;
            float t = Mathf.Clamp01(Vector3.Dot(point - cuff, axis) / Mathf.Max(.000001f, axis.sqrMagnitude));
            return (point - (cuff + t * axis)).sqrMagnitude <= (.13f + padding) * (.13f + padding);
        }
        if (Touches(anchor.position)) return true;
        Vector3 centre = HeldWearCentre(hand);
        return (centre - anchor.position).sqrMagnitude < .22f * .22f && Touches(centre);
    }

    private bool TrialWearZone(PhysicalHandGrabState hand, Transform anchor, float padding = 0f)
    {
        if (anchor == null || hand.HeldItem?.m_ClothingItem == null) return false;
        var mount = MountOf(hand.HeldItem);
        if (mount != TrialMount.None) return TrialMountContact(mount, anchor.position, out _);
        return hand.HeldItem.m_ClothingItem.m_Region switch
        {
            ClothingRegion.Hands => TrialGloveWearContact(hand, anchor, padding),
            ClothingRegion.Head => TrialHatWearContact(hand, anchor, padding),
            ClothingRegion.Feet => trialRig?.FullBody == true
                && trialRig.FootwearContact(anchor.position, padding),
            ClothingRegion.Legs => TrialWaistContact(anchor.position, padding),
            _ => TryP5ClothingZone(hand, anchor, out _)
        };
    }

    private GearItem TrialSpecialGarment(Vector3 anchor)
    {
        var items = GameManager.GetInventoryComponent()?.m_Items;
        if (items == null || trialRig?.FullBody != true) return null;
        GearItem closest = null;
        float distance = float.PositiveInfinity;
        int layer = int.MinValue;
        for (int i=0; i<items.Count; i++) {
            var gear = items[i].m_GearItem;
            if (gear?.m_ClothingItem?.IsWearing() != true || !gear.m_InPlayerInventory || gear.m_CantDropItem)
                continue;
            var mount=MountOf(gear);
            if (!TrialMountContact(mount,anchor,out float measured)) continue;
            if ((gear.name is "GEAR_NewsprintInsulation" or "GEAR_ImprovisedDownInsulation")
                && OutermostClothing(ClothingRegion.Chest) != null) continue;
            if (gear.name=="GEAR_NewsprintBootStuffing" && OutermostClothing(ClothingRegion.Feet)!=null) continue;
            int wornLayer = (int)gear.m_ClothingItem.GetEquippedLayer();
            if (measured > distance + .01f || (Mathf.Abs(measured-distance) < .01f && wornLayer <= layer))
                continue;
            closest = gear;
            distance = measured;
            layer = wornLayer;
        }
        return closest;
    }
}
