using System;
using Il2Cpp;
using UnityEngine;
using TLDVR.FullBodyTrial;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly System.Collections.Generic.Dictionary<int,(GearItem Gear,ClothingLayer Slot)> trialRemovedLayers = new();

    private void WearTrialClothing(PhysicalHandGrabState hand, Transform anchor, GearItem gear, PlayerManager player)
    {
        int id=SafeInstanceId(gear);
        ClothingLayer? previous=null;
        if(trialRemovedLayers.TryGetValue(id,out var removed) && removed.Gear==gear) {
            var piece=gear.m_ClothingItem;
            int slot=(int)removed.Slot;
            if(slot>=(int)piece.m_MinLayer && slot<=(int)piece.m_MaxLayer
                && slot<PlayerManager.GetNumLayersForClothingRegion(piece.m_Region)
                && player.GetClothingInSlot(piece.m_Region,removed.Slot)==null) previous=removed.Slot;
        }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        WearP5PhysicalClothing(hand,anchor,gear,player,previous);
        LogTrialGarmentTiming("wear", gear, started);
        if(gear!=null && gear.m_ClothingItem.IsWearing()) trialRemovedLayers.Remove(id);
    }

    private readonly float[] trialOccupiedLayerCue = new float[2];
    private readonly DressingContact[] trialDressing = { new(), new() };
    private readonly TrialDressingGesture[] trialDressingGesture = { new(), new() };
    private readonly GearItem[] trialJustRemoved = new GearItem[2];
    private readonly Vector3[] trialRemovalPoint = new Vector3[2];

    private sealed class DressingContact
    {
        public GearItem Gear;
        public bool Removing;
        public int Player, Frame;
        public float Since, LastInside;
        public bool WearCue;
        public Vector3 Origin, Contact;
        public Quaternion Rotation;
        public readonly TrialGarmentPull Pull = new();

        public void Reset()
        {
            Gear = null;
        }
    }

    private void ResetTrialDressing()
    {
        foreach (var contact in trialDressing) contact.Reset();
    }

    private static GearItem OutermostClothing(ClothingRegion region)
    {
        var player = GameManager.GetPlayerManagerComponent();
        if (player == null) return null;
        for (int layer = PlayerManager.GetNumLayersForClothingRegion(region) - 1; layer >= 0; layer--)
        {
            var gear = player.GetClothingInSlot(region, (ClothingLayer)layer);
            if (gear?.m_ClothingItem?.IsWearing() == true && gear.m_InPlayerInventory) return gear;
        }
        return null;
    }

    private static bool TrialLayerAvailable(ClothingItem piece, PlayerManager player)
    {
        if (piece == null || (piece.m_Region == ClothingRegion.Hands && OutermostClothing(piece.m_Region) != null))
            return false;
        int last = Math.Min((int)piece.m_MaxLayer, PlayerManager.GetNumLayersForClothingRegion(piece.m_Region) - 1);
        for (int i = (int)piece.m_MinLayer; i <= last; i++)
            if (player.GetClothingInSlot(piece.m_Region, (ClothingLayer)i) == null) return true;
        return false;
    }

    private bool TrialDressingEnabled => trialEnabled && trialFull && !trialFault && !_p5ClothingFaultLogged;

    private bool TrialDressingReady(PlayerManager player)
        => P5ClothingReady(player) && _leftControllerTracked && _rightControllerTracked;

    private bool TrialKeepContact(DressingContact contact, PlayerManager player)
        => contact.Gear != null && contact.Player == SafeInstanceId(player)
           && contact.Frame >= Time.frameCount - 1
           && Vector3.Distance(contact.Origin, _trackingOriginPosition) < .01f
           && Quaternion.Angle(contact.Rotation, _trackingOriginRotation) < 1f;

    private void BeginTrialDressing(DressingContact contact, GearItem gear, bool removing,
        PlayerManager player, Vector3 local, bool right)
    {
        contact.Gear = gear;
        contact.Removing = removing;
        contact.Player = SafeInstanceId(player);
        contact.Frame = Time.frameCount;
        contact.Origin = _trackingOriginPosition;
        contact.Rotation = _trackingOriginRotation;
        contact.Contact = local;
        contact.Since = contact.LastInside = Time.unscaledTime;
        contact.WearCue = false;
        if (removing)
        {
            contact.Pull.Begin(contact.Since);
            PulseControllerHaptics(right, .12f, .025f);
        }
    }

    private void UpdateTrialWear()
    {
        var player = GameManager.GetPlayerManagerComponent();
        if (!TrialDressingReady(player)) { ResetTrialDressing(); return; }
        for (int i = 0; i < 2; i++) {
            bool right = i == 1;
            var entry = trialDressing[i];
            var hand = right ? _rightPhysicalGrab : _leftPhysicalGrab;
            var anchor = right ? _rightControllerAnchor : _leftControllerAnchor;
            var grip = right ? _rightGripButton : _leftGripButton;
            bool stripReady = trialDressingGesture[i].Ready(grip.Held, P5SmallTriggerState(right).Held);
            if (entry.Gear != null && entry.Removing)
            {
                if (stripReady && TrialKeepContact(entry, player)) continue;
                entry.Reset();
            }
            var gear = hand.HeldItem;
            bool sameContact = gear != null && entry.Gear == gear && TrialKeepContact(entry, player);
            bool wearable = gear?.m_ClothingItem != null && !gear.IsWornOut();
            bool inside = wearable && TrialWearZone(hand, anchor, sameContact ? .021f : 0f);
            if (!inside || trialJustRemoved[i] != gear || (anchor != null
                && (anchor.position - trialRemovalPoint[i]).sqrMagnitude >= .051f * .051f))
                trialJustRemoved[i] = null;
            bool headwear = wearable && gear.m_ClothingItem.m_Region == ClothingRegion.Head
                && MountOf(gear) == TrialMount.None;
            bool glove = wearable && gear.m_ClothingItem.m_Region == ClothingRegion.Hands;
            bool recentContact = wearable && sameContact && entry.WearCue
                && Time.unscaledTime - entry.LastInside <= (glove ? .16f : headwear ? .10f : .055f);
            bool recentRelease = recentContact && grip.ReleasedThisFrame;
            if (!inside && (headwear || glove) && recentContact && grip.Held && !grip.ReleasedThisFrame)
            {
                // Hold the armed target across a brief loss of contact at
                // the edge of the hat zone. A release still commits the fit.
                entry.Frame = Time.frameCount;
                continue;
            }
            if ((!inside && !recentRelease) || trialJustRemoved[i] != null)
            {
                if (grip.ReleasedThisFrame) trialJustRemoved[i] = null;
                entry.Reset();
                continue;
            }
            if (inside && sameContact) entry.LastInside = Time.unscaledTime;
            if (grip.ReleasedThisFrame)
            {
                bool wear = TrialDressingGesture.WearOnRelease(sameContact, true, Time.unscaledTime-entry.Since)
                    && TrialLayerAvailable(gear.m_ClothingItem, player);
                entry.Reset();
                if (wear)
                {
                    WearTrialClothing(hand, anchor, gear, player);
                    trialNextClothes = 0;
                }
                continue;
            }
            if (!grip.Held) { entry.Reset(); continue; }
            if (!TrialLayerAvailable(gear.m_ClothingItem, player))
            {
                if (Time.unscaledTime >= trialOccupiedLayerCue[i])
                {
                    trialOccupiedLayerCue[i] = Time.unscaledTime + .8f;
                    PulseControllerHaptics(right, .09f, .10f);
                }
                continue;
            }
            if (!sameContact) BeginTrialDressing(entry, gear, false, player, default, right);
            entry.Frame = Time.frameCount;
            if (!entry.WearCue && TrialDressingGesture.WearOnRelease(true, true, Time.unscaledTime-entry.Since))
            {
                entry.WearCue = true;
                PulseControllerHaptics(right, .22f, .045f);
            }
        }
    }

    // The hand pull is measured relative to the other hand or the garment's body frame.
    // Room turns and locomotion therefore cannot pull a garment off on their own.
    private bool TrialClothingPullFrame(ClothingRegion region, bool right, out Transform target,
        out Vector3 origin, out Quaternion orientation)
    {
        target = null;
        origin = default;
        orientation = Quaternion.identity;
        if (region == ClothingRegion.Hands) {
            target = right ? _leftControllerAnchor : _rightControllerAnchor;
            if (target == null) return false;
            origin = target.position;
            orientation = target.rotation;
            return true;
        }
        if (trialRig?.FullBody != true) return false;
        if (region == ClothingRegion.Head)
        {
            target = _xrWorldCamera?.transform;
            if (target == null) return false;
            var rightward = Vector3.ProjectOnPlane(target.right, Vector3.up).normalized;
            if (rightward.sqrMagnitude < .5f) return false;
            origin = target.position;
            orientation = Quaternion.LookRotation(Vector3.Cross(rightward, Vector3.up), Vector3.up);
            return true;
        }
        target = trialRig.Root;
        origin = target.position;
        orientation = target.rotation;
        return true;
    }

    private GearItem TrialTouchedGarment(PhysicalHandGrabState hand, Transform anchor)
    {
        // Native cuff contact has priority next to the opposite wrist.
        var cuff = OutermostClothing(ClothingRegion.Hands);
        if (cuff != null) {
            var opposite = hand.Right ? _leftControllerAnchor : _rightControllerAnchor;
            var cuffJoint=trialRig?.FullBody==true ? trialRig.Joint(trialWardrobe.Actor.hands[hand.Right?0:1].wrist) : null;
            if ((opposite != null && Vector3.Distance(anchor.position, opposite.position) <= .125f)
                || (cuffJoint!=null && Vector3.Distance(anchor.position,cuffJoint.position)<=.11f))
                return cuff;
        }
        var accessory = TrialSpecialGarment(anchor.position);
        if (accessory != null) return accessory;
        if (trialRig?.FullBody != true || !TryP5BodyFrame(out var origin, out var yaw, out var height)) return null;
        // The fit margin is the same one used when putting a hat on. A
        // layered chest mount cannot claim a contact at the rim of the hat.
        if (TrialHeadContact(anchor.position, .023f)) return OutermostClothing(ClothingRegion.Head);
        var cloth=OutermostClothing(ClothingRegion.Chest);
        if (cloth!=null && mountFrame>=0) {
            for (int side=(int)TrialRig.Mount.LeftChest;side<=(int)TrialRig.Mount.RightChest;side+=2) {
                var site=clothMounts[side];
                if (site.Valid && site.Region==(TrialRig.Mount)side && Vector3.Distance(anchor.position,site.Point)<.135f) return cloth;
            }
        }
        var chest = origin + yaw * new Vector3(0, height * .74f, .12f);
        var neck = origin + yaw * new Vector3(0, height * .89f, .075f);
        if (Vector3.Distance(anchor.position, chest) < .16f
            || Vector3.Distance(anchor.position, neck) < .12f) return OutermostClothing(ClothingRegion.Chest);
        var trousers = OutermostClothing(ClothingRegion.Legs);
        if (trousers != null && TrialWaistContact(anchor.position, 0f)) return trousers;
        if (trialRig.FootwearContact(anchor.position, 0f)) return OutermostClothing(ClothingRegion.Feet);
        return null;
    }

    private bool TrialHeadContact(Vector3 hand, float padding)
    {
        var view = _xrWorldCamera?.transform;
        if (view == null) return false;
        var right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
        if (right.sqrMagnitude < .5f) return false;
        var forward = Vector3.Cross(right, Vector3.up);
        var relative = hand - view.position + forward * .054f - Vector3.up * .094f;
        float x = Vector3.Dot(relative, right), z = Vector3.Dot(relative, forward);
        // Front starts above the eyes. The sides and rear reach to the upper ear.
        if (relative.y < -.12f - padding || (z > .07f && relative.y < -.041f - padding)) return false;
        var fit = new Vector3(x / (.168f + padding), relative.y / (.154f + padding), z / (.177f + padding));
        return fit.sqrMagnitude <= 1f;
    }

    private bool TrialWaistContact(Vector3 hand, float padding)
    {
        if (trialRig?.FullBody != true || !TryP5BodyFrame(out var origin, out var yaw, out var height)) return false;
        var local = Quaternion.Inverse(yaw) * (hand - origin);
        var hip = trialRig.WaistPosition;
        float bandHeight = hip != Vector3.zero ? hip.y + .06f : origin.y + height * .53f;
        if (hand.y < bandHeight - .17f - padding || hand.y > bandHeight + .09f + padding) return false;
        if (hip != Vector3.zero) local = Quaternion.Inverse(yaw) * (hand - hip);
        var fit = new Vector2(local.x / (.30f + padding), local.z / (.23f + padding));
        return fit.sqrMagnitude <= 1f;
    }

    private bool TrialClothingOwnsTrigger(PhysicalHandGrabState hand)
    {
        if (!TrialDressingEnabled || hand == null || !TrialDressingReady(GameManager.GetPlayerManagerComponent())) return false;
        var anchor = hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
        var grip = hand.Right ? _rightGripButton : _leftGripButton;
        if (!grip.Held || anchor == null) return false;
        int side = hand.Right ? 1 : 0;
        if (trialDressingGesture[side].Blocks(grip.Held, P5SmallTriggerState(hand.Right).Held)
            || trialDressing[side].Gear != null) return true;
        if (hand.HeldItem?.m_ClothingItem != null) return TrialWearZone(hand, anchor);
        return !HandOwnsItem(hand) && hand.HoveredItem == null && hand.TouchingItemId == 0
            && TrialTouchedGarment(hand, anchor) != null;
    }

    private bool TryTrialStrip(PhysicalHandGrabState hand, PhysicalHandGrabState other,
        Transform anchor, MotionButtonState grip)
    {
        int side = hand.Right ? 1 : 0;
        var contact = trialDressing[side];
        if (contact.Gear != null && !contact.Removing) return false;
        try {
            var player = GameManager.GetPlayerManagerComponent();
            var trigger = P5SmallTriggerState(hand.Right);
            if (!trialDressingGesture[side].Ready(grip.Held, trigger.Held)
                || !TrialDressingReady(player) || HandOwnsItem(hand)) {
                contact.Reset();
                return false;
            }
            if (contact.Gear == null) {
                // Both buttons may already be held when the hand reaches the garment.
                if (hand.HoveredItem != null || hand.TouchingItemId != 0) return false;
                var gear = TrialTouchedGarment(hand, anchor);
                if (gear?.m_CantDropItem != false
                    || (gear.m_ClothingItem.m_Region == ClothingRegion.Hands && HandOwnsItem(other))
                    || !TrialClothingPullFrame(gear.m_ClothingItem.m_Region, hand.Right, out _, out var point, out var facing))
                    return false;
                BeginTrialDressing(contact, gear, true, player, Quaternion.Inverse(facing) * (anchor.position - point), hand.Right);
                hand.GripIntentUntil = 0;
            }
            var worn = contact.Gear;
            var piece = worn.m_ClothingItem;
            if (!TrialKeepContact(contact, player) || piece?.IsWearing() != true
                || (piece.m_Region == ClothingRegion.Hands && HandOwnsItem(other))
                || !TrialClothingPullFrame(piece.m_Region, hand.Right, out _, out var origin, out var frame)) {
                contact.Reset();
                return false;
            }
            contact.Frame = Time.frameCount;
            var local = Quaternion.Inverse(frame) * (anchor.position - origin);
            var direction = StripPullDirection(worn, piece.m_Region);
            float travel = TrialGarmentPull.Distance(NV(local), NV(contact.Contact), direction);
            float heldTravel = piece.m_Region == ClothingRegion.Feet ? .105f : .135f;
            if (!contact.Pull.Update(travel, Time.unscaledTime, out float tension, heldTravel))
            {
                if (TrialGarmentPull.ContactLost(Vector3.Distance(local, contact.Contact)))
                {
                    trialDressingGesture[side].Consume();
                    contact.Reset();
                }
                else if (tension > 0f) PulseControllerHaptics(hand.Right, tension, .028f);
                return true;
            }
            var pulledAt=contact.Contact;
            contact.Reset();
            trialDressingGesture[side].Consume();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            TransferTrialClothingToHand(hand, anchor, worn, frame, pulledAt);
            LogTrialGarmentTiming("remove", worn, started);
            trialNextClothes = 0;
            return true;
        } catch (Exception e) {
            contact.Reset();
            P5HandGarmentRemovalFault(e);
            return false;
        }
    }

    private static TrialPullDirection StripPullDirection(GearItem gear, ClothingRegion region)
    {
        return region switch
        {
            ClothingRegion.Hands => TrialPullDirection.AwayFromWrist,
            ClothingRegion.Head => TrialPullDirection.Up,
            ClothingRegion.Chest => TrialPullDirection.Forward,
            ClothingRegion.Legs => TrialPullDirection.ForwardOrDown,
            ClothingRegion.Feet => TrialPullDirection.AwayFromContact,
            _ => MountOf(gear) switch
            {
                TrialMount.Ears => TrialPullDirection.Up,
                TrialMount.Feet => TrialPullDirection.ForwardOrDown,
                TrialMount.Neck or TrialMount.Chest => TrialPullDirection.Forward,
                _ => TrialPullDirection.AwayFromContact,
            },
        };
    }

    private void AlignTrialRemovedTop(PhysicalHandGrabState hand, Transform anchor, GearItem gear, Quaternion wornFacing)
    {
        string item = SafeGearName(gear, null);
        if (item is not ("GEAR_BasicWinterCoat" or "GEAR_CottonHoodie") || hand.Body == null) return;
        // Measured on the installed folded world mesh. Its zip side is +Y and
        // collar points -Z. Keep its native mesh and the native item transaction.
        var rotation = wornFacing * Quaternion.Euler(90f, 0f, 0f);
        var scale = gear.transform.lossyScale;
        var collar = item == "GEAR_CottonHoodie" ? new Vector3(0f, .125f, -.16f) : new Vector3(0f, .08316f, -.18f);
        var zipper = Vector3.Scale(collar, scale);
        var palm = GripProfiles.Resolve(gear.name, false).PalmPosition(hand.Right);
        var inv = Quaternion.Inverse(anchor.rotation);
        hand.PositionOffset = palm - inv * (rotation * zipper);
        hand.RotationOffset = inv * rotation;
        FollowHeldPhysicalItem(hand, anchor);
    }

    private int trialGarmentTimings;

    private void LogTrialGarmentTiming(string operation, GearItem gear, long started)
    {
        if (trialGarmentTimings++ >= 36) return;
        double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
            / System.Diagnostics.Stopwatch.Frequency;
        LoggerInstance.Msg($"FB178 dressing {operation} gear={SafeGearName(gear, null)} ms={ms:F2}");
    }

    private void TransferTrialClothingToHand(PhysicalHandGrabState hand, Transform anchor, GearItem worn,
        Quaternion wornFacing, Vector3 pulledAt)
    {
        int before = SafeInstanceId(worn);
        var originalLayer=worn.m_ClothingItem.GetEquippedLayer();
        worn.m_ClothingItem.TakeOff();
        if (!P5OwnsInventoryGear(worn) || worn.m_ClothingItem.IsWearing()) return;
        var dropped = worn.Drop(1,playSound:false,stickToFeet:false,force:false);
        if (!TryGetLiveGearItem(dropped, out var live) || live.m_InPlayerInventory) return;
        foreach(var id in new System.Collections.Generic.List<int>(trialRemovedLayers.Keys))
            if(trialRemovedLayers[id].Gear==null) trialRemovedLayers.Remove(id);
        trialRemovedLayers[SafeInstanceId(live)]=(live,originalLayer);
#if !WINTERMUTE
        live.InitializeInteraction();
#endif
        live.transform.position = anchor.position;
        // A folded object appears for the first time on removal. Carry the
        // actual side of the pull across to the zipper edge on chest pieces.
        // Leave the native clothing transaction and all worn models alone.
        var fold=FoldedEdgeSource(live.name);
        bool paired=live.m_ClothingItem?.m_Region==ClothingRegion.Chest &&
            fold.Mesh!=null && GetGripCalibrationPose(live,hand.Right,false)==null;
        if(paired){
            var t=live.transform;
            t.rotation=wornFacing*Quaternion.Euler(90f,0f,0f);
            var grip=fold.Edge;
            grip.x+=Mathf.Clamp(pulledAt.x,-fold.Size.x*.35f,fold.Size.x*.35f);
            var palm=ReceivingPalm(hand)??anchor.position;
            var point=ProjectLooseContact(live,t.TransformPoint(grip),anchor.position);
            t.position+=palm-point;
            BeginPhysicalGrabAt(hand,anchor,live,false,true,palm);
        } else if(GetGripCalibrationPose(live,hand.Right,false)==null && TryGetActiveGearLocalVisualBounds(live,out var box)){
            // The garment has no world pose before TakeOff. Carry the pull point
            // onto the nearest side of the folded mesh and use the world grab.
            var palm=ReceivingPalm(hand)??anchor.position;
            var t=live.transform;
            t.rotation=wornFacing;
            var sample=box.ClosestPoint(box.center+pulledAt);
            var point=ProjectLooseContact(live,t.TransformPoint(sample),anchor.position);
            t.position+=palm-point;
            BeginPhysicalGrabAt(hand,anchor,live,false,true,palm);
            paired=true;
        }else BeginPhysicalGrab(hand, anchor, live, suppressItemInfoPresentation:true);
        if(live.m_ClothingItem?.m_Region==ClothingRegion.Hands){
            trialGloveRemovedAt=Time.unscaledTime;
            resolveRemovedGloves=true;
            _nextDynamicHandRendererScanAt=0;
        }
        bool held = hand.HeldItem == live;
        if (held)
        {
            if(!paired)AlignTrialRemovedTop(hand, anchor, live, wornFacing);
            int side = hand.Right ? 1 : 0;
            trialJustRemoved[side] = live;
            trialRemovalPoint[side] = anchor.position;
            PulseControllerHaptics(hand.Right, .48f, .065f);
        }
        LoggerInstance.Msg($"FB13 strip source={before} returned={SafeInstanceId(live)} right={hand.Right} held={held}");
    }
}
