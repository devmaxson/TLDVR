using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Utility grips resolve from the wrist of the rendered hand. The wrist is
    // updated later in LateUpdate than the tracked controller. Read it once,
    // after that update, and don't interpolate a kinematic pose across physics ticks.
    private static bool FollowsRenderedHand(PhysicalHandGrabState hand) =>
        (hand.UtilityGrip != null || hand.DirectToolActive || hand.KeepTouch) && !hand.PhysicalNativeGripPresentation;

    private static RigidbodyInterpolation HeldInterpolation(PhysicalHandGrabState hand) =>
        RigidbodyInterpolation.None;

    // Contact determines the pose of the object, the grip family still provides
    // finger channels. Do not select a different pivot when gloves change.
    private static bool ThinPickup(string id) =>
        id is "GEAR_FlareGunAmmoSingle" or "GEAR_RifleAmmoCasing" or "GEAR_RevolverAmmoCasing" or "GEAR_Line" or "GEAR_FishingLine" or "GEAR_HookAndLine" or "GEAR_PackMatches" or "GEAR_WoodMatches";

    private static bool FreeEdgePickup(GearItem gear) =>
        gear.m_ClothingItem != null || IsReadableCover(StockBookSource(gear.name)) ||
        ThinPickup(gear.name) || gear.name is "GEAR_Cloth" or "GEAR_Tinder" or "GEAR_BarkTinder"
            or "GEAR_CattailTinder" or "GEAR_GunpowderCan" or "GEAR_SewingKit" or "GEAR_SaltBag"
            or "GEAR_Salt" or "GEAR_Water500ml" or "GEAR_Water1000ml" or "GEAR_RifleAmmoBox" or "GEAR_RevolverAmmoBox";

    // Keep actual points of contact, including transfers. Only functional grips
    // and the approved edge/shaft solvers may relocate an object to the wrist.
    private bool KeepTouchedPose(GearItem gear, PhysicalHandGrabState hand, GripProfile profile)
    {
        if(gear.name=="GEAR_RecycledCan" && CanScoop(gear.m_CookingPotItem))return true;
        if ((gear.name=="GEAR_HandheldShortwave" && GetGripCalibrationPose(gear,hand.Right,false)==null) ||
            (gear.name=="GEAR_Camera" && FieldInspection(gear))) return true;
        if (UsesP5SmallAmmoGrip(gear) || IsReadableCover(StockBookSource(gear.name)) ||
            IsPackedStockBedroll(gear) || gear.m_StoneItem!=null || gear.m_MatchesItem!=null ||
            gear.m_TorchItem!=null || gear.m_FlareItem!=null || gear.m_NoiseMakerItem!=null || IsArrowGear(gear) ||
            gear.name is "GEAR_Stick" or "GEAR_Firestriker" or "GEAR_WoodMatches" or "GEAR_PackMatches"
            or "GEAR_GranolaBar" or "GEAR_CandyBar" or "GEAR_EnergyBar"
            or "GEAR_Soda" or "GEAR_SodaOrange" or "GEAR_SodaGrape" or "GEAR_RecycledCan"
            or "GEAR_Bandage" or "GEAR_BandageHeavy" or "GEAR_Camera" or "GEAR_HandheldShortwave"
            or "GEAR_MagnifyingLens" or "GEAR_CanOpener" or "GEAR_EmergencyStim"
            or "GEAR_Hacksaw" or "GEAR_Hammer" or "GEAR_HatchetImprovised"
            || gear.m_GunItem!=null || gear.m_BowItem!=null || gear.m_KeroseneLampItem!=null ||
            gear.m_FlashlightItem!=null || profile.Kind is not (GripProfileKind.Generic or GripProfileKind.DirectTool))
            return false;
        // The two old skillet wrist offsets remain available for calibration, but
        // are not appropriate for arbitrary contact with its rim or underside.
        var calibration=GetGripCalibrationPose(gear, hand.Right, false);
        return calibration==null || gear.name=="GEAR_Skillet" &&
            ReferenceEquals(calibration,DefaultGripCorrections.GetValueOrDefault("generic:GEAR_Skillet:"+(hand.Right?"right":"left")));
    }

    private void SeatSurfaceGrip(PhysicalHandGrabState hand, Transform anchor, GearItem gear, bool issued)
    {
        var root=gear.transform;
        var visual=_motionHandVisuals.Find(x=>x.Right==hand.Right && x.HasNativePalmFrame && x.PoseRenderer);
        var size=hand.NativeWorldVisualSize;
        float thin=Mathf.Min(size.x,Mathf.Min(size.y,size.z));
        if (issued && TryGetGearWorldVisualBounds(gear,out var bounds)){
            // In the test carousel the item arrives without a touched point.
            // Use the nearest part of the actual mesh for hollow tools and handles.
            var palm=ReceivingPalm(hand) ?? anchor.position;
            // Only the automatic test sequence lacks a physical pickup point.
            // Sample the outside facing the palm, never the closest face from
            // inside a log. The original world grab and handoff remain exact.
            var inward=visual!=null
                ? visual.PoseRenderer.transform.TransformDirection(visual.NativePalmNormal).normalized
                : anchor.right*(hand.Right?-1f:1f);
            var extent=Vector3.Dot(Abs(inward),bounds.extents);
            var outside=bounds.center-inward*(extent+.025f);
            var contact=bounds.center;
            var probe=CachedGripSurface(gear,SafeInstanceId(gear)).Surface;
            // These three mechanical props have no CPU-readable triangles.
            // Their outer collider has its closest point on the gearbox.
            // Reuse only the known point inside the handle for auto-delivery.
            bool shaft = gear.name is "GEAR_TrainThrottleLever" or "GEAR_TrainBrakeLever" or "GEAR_SurvivalElevatorCrank";
            if(shaft)
                contact=root.TransformPoint(StockShaftSource(gear.name).Contact);
            else if(probe!=null && probe.Nearest(NV(root.InverseTransformPoint(outside)),20f,out var near))
                contact=root.TransformPoint(UV(near));
            else {
                float best=float.PositiveInfinity;
                foreach(var solid in gear.GetComponentsInChildren<Collider>(false)){
                    if(!solid || !solid.enabled || solid.isTrigger || IsAuxiliaryGearCollider(solid) ||
                        !IsDynamicRigidbodyCompatibleCollider(solid))continue;
                    var point=solid.ClosestPoint(outside);
                    var distance=(point-outside).sqrMagnitude;
                    if(distance<best){best=distance;contact=point;}
                }
            }
            root.position+=palm-inward*(shaft?0f:.011f)-contact;
        }
        RememberTouch(hand,anchor,root);
        if(visual==null)return;
        // Independent, limited index/thumb closure. Never use a pinched tool pose
        // on a newspaper, a piece of firewood or another loose object.
        float wide=Mathf.InverseLerp(.012f,.114f,thin);
        float curl=Mathf.Lerp(.48f,.19f,wide);
        if(gear.m_HandheldShortwaveItem!=null)curl*=.78f;
        var channels=new Vector3(curl,curl*.91f,Mathf.Lerp(.145f,.065f,wide)*(gear.m_HandheldShortwaveItem!=null?.78f:1f));
        if(gear.name is "GEAR_Water500ml" or "GEAR_Water1000ml"){
            float opening=gear.name=="GEAR_Water1000ml"?.13f:.06f;
            channels=Vector3.Max(Vector3.zero,new Vector3(.255f,.285f,.075f)-Vector3.one*opening);
        }
        if(gear.name=="GEAR_RecycledCan" && CanScoop(gear.m_CookingPotItem)){
            // Preserve a free rim/bottom pickup. A normal side grip uses
            // the wider can finger pose without rotating the vessel.
            var inward=visual.PoseRenderer.transform.TransformDirection(visual.NativePalmNormal).normalized;
            if(Mathf.Abs(Vector3.Dot(inward,root.up))<.55f)
                channels=new Vector3(.055f,.085f,0f);
        }
        hand.UtilityGrip=new UtilityGripBinding{Hand=visual,Gear=gear,Channels=channels};
    }

    private bool SurfaceHandOff(PhysicalHandGrabState receiver,GearItem gear)
    {
        if (!TryGetGearWorldVisualBounds(gear,out var visible))return false;
        var visual=_motionHandVisuals.Find(v=>v.Right==receiver.Right && v.HandObject);
        return visual!=null && TryTrialStickContact(gear,visual,visible,out _,out _,out _,out _,true);
    }

    private static void RememberTouch(PhysicalHandGrabState hand, Transform anchor, Transform root)
    {
        var inv=Quaternion.Inverse(anchor.rotation);
        hand.PositionOffset=inv*(root.position-anchor.position);
        hand.RotationOffset=inv*root.rotation;
        hand.KeepTouch=true;
        if(hand.UtilityGrip!=null)hand.UtilityGrip.Seating=null;
    }

    private void FollowRenderedHandGrips()
    {
        if (FollowsRenderedHand(_leftPhysicalGrab)) FollowHeldPhysicalItem(_leftPhysicalGrab, _leftControllerAnchor);
        if (FollowsRenderedHand(_rightPhysicalGrab)) FollowHeldPhysicalItem(_rightPhysicalGrab, _rightControllerAnchor);
    }

    private static bool HasContactGrip(GearItem gear) =>
        HasWorldHold(gear.name) || CanGripLooseSurface(gear) || ContactFor(gear.name)!=ContactStyle.None;

    // Keep the packed mesh and its solid hull together. Scale only the held,
    // uncalibrated roll. Never carry a scale into inventory, placement or a drop.
    private const float PackedCarryScale = .75f;
    private readonly record struct HeldRoll(GearItem Gear, Vector3 NativeScale);

    private static void PackHeldRoll(PhysicalHandGrabState hand)
    {
        var b = hand.UtilityGrip;
        if (hand.Roll != null || b?.Contact == null || b.Gear != hand.HeldItem || !IsPackedStockBedroll(b.Gear))
            return;
        var root = b.Gear.transform;
        hand.Roll = new HeldRoll(b.Gear, root.localScale);
        root.localScale *= PackedCarryScale;
    }

    private static void RestoreRoll(PhysicalHandGrabState hand)
    {
        if (hand.Roll is not { } roll) return;
        hand.Roll = null;
        if (roll.Gear != null) roll.Gear.transform.localScale = roll.NativeScale;
    }

    // A native variant may have no exact pose (e.g. cooked coastal fish).
    // Only on a confirmed physical touch, keep its orientation and support the
    // contacted surface. Never override an authored or calibrated grip.
    private bool BindLoosePalm(PhysicalHandGrabState hand,GearItem gear)
    {
        if(ContactFor(gear.name) is not (ContactStyle.Fish or ContactStyle.Surface) || GetGripCalibrationPose(gear,hand.Right,false)!=null)return false;
        var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right && IsGameObjectActive(v.HandObject));
        if(visual?.HasNativePalmFrame!=true || visual.PoseRenderer==null)return false;
        hand.UtilityGrip=new UtilityGripBinding{Hand=visual,Gear=gear};
        return true;
    }

    private static bool CanGripLooseSurface(GearItem gear)
    {
        var id = gear.name;
        return id is "GEAR_Water500ml" or "GEAR_Water1000ml" or "GEAR_Accelerant" or "GEAR_NewsprintRoll" or "GEAR_Newsprint"
            || ContactFor(id) is ContactStyle.Surface or ContactStyle.Fish || CupSource(id).MeshName != null || IsPackedStockBedroll(gear)
            || (gear.m_ClothingItem != null && FoldedEdgeSource(id).Mesh != null
                && HeldFootwearFor(id).VertexCount == 0 && !HasWorldHold(id));
    }

    // Called only for a successful grab. A mean of finger hits (or the
    // receiving palm on transfer) may lie inside a hollow cup or folded cloth.
    // Reuse the contact index and keep the original sample on unavailable meshes.
    private Vector3 ProjectLooseContact(GearItem gear, Vector3 hit, Vector3 wrist)
    {
        try
        {
            var t = gear.transform;
            // The input can go straight through a rolled sleeping bag. In the
            // middle its box accepts a palm over 15 cm from the outer fabric.
            // Start the mesh search on the wrist-facing side of the roll.
            // Keep the longitudinal contact, end caps and existing twist.
            if (IsPackedStockBedroll(gear) && TryGetActiveGearLocalVisualBounds(gear, out var box))
            {
                var e = box.extents;
                var p = t.InverseTransformPoint(hit);
                var delta = p - box.center;
                if (e.x > .001f && e.y > .001f && Mathf.Abs(delta.z) < e.z * .87f)
                {
                    var radial = new Vector2(delta.x / e.x, delta.y / e.y);
                    if (radial.sqrMagnitude < .85f * .85f)
                    {
                        var arm = t.InverseTransformPoint(wrist) - p;
                        var toward = new Vector2(arm.x / e.x, arm.y / e.y);
                        // Only the deepest contacts are ambiguous. A shallow
                        // grab keeps the side the fingertips actually touched.
                        if (toward.sqrMagnitude > .0001f)
                            radial += toward.normalized * Mathf.Max(0f, .52f - radial.magnitude);
                        radial = radial.sqrMagnitude < .0001f ? Vector2.up : radial.normalized;
                        p.x = box.center.x + e.x * radial.x;
                        p.y = box.center.y + e.y * radial.y;
                        hit = t.TransformPoint(p);
                    }
                }
            }
            var surface = CachedGripSurface(gear, SafeInstanceId(gear)).Surface;
            var step = Mathf.Min(Mathf.Abs(t.lossyScale.x), Mathf.Min(Mathf.Abs(t.lossyScale.y), Mathf.Abs(t.lossyScale.z)));
            if (surface != null && step > .0001f &&
                surface.Nearest(NV(t.InverseTransformPoint(hit)), .085f / step, out var point))
                return t.TransformPoint(UV(point));
        }
        catch
        {
            // Unity can retire a renderer as the item changes state.
        }
        return hit;
    }

    // Work in the calibrated anatomical frame. Only the hand's across direction
    // changes sign. Every item transform remains a proper rotation.
    private static bool ApplyLooseGrip(PhysicalHandGrabState hand, UtilityGripBinding b,
        Vector3 p, Quaternion original)
    {
        if (!CanGripLooseSurface(b.Gear))
        {
            var style=ContactFor(b.Gear.name);
            if(style==ContactStyle.None)return false;
            FitContact(b,style,p,original,hand.Right,hand.PreviewScale);
            return true;
        }
        string id = b.Gear.name;
        var frame = Quaternion.LookRotation(b.Hand.NativePalmAlong, b.Hand.NativePalmNormal);
        float side = hand.Right ? 1f : -1f;
        void Palm(float y, float z, Vector3 channels)
        {
            b.HandPoint = b.Hand.NativePalmWrist + frame * new Vector3(0f, y, z);
            b.Channels = channels;
        }
        if(ContactFor(id)==ContactStyle.Fish && StockFishSource(id) is { MeshName:not null, Fillet:false } fish){
            HoldFish(b,fish,p,original,frame,hand.PreviewScale??b.Gear.transform.lossyScale);
            return true;
        }
        var axis = frame * new Vector3(side, .50f, .60f).normalized;
        var lifted = original * Vector3.up;
        if (Vector3.Dot(lifted, axis) < 0f) axis = -axis;

        // Continuous sliding on the solid part of the bottle. Keep the end
        // nearest the thumb and all rotation about the round body.
        if (id is "GEAR_Water500ml" or "GEAR_Water1000ml")
        {
            bool large = id == "GEAR_Water1000ml";
            b.ItemCentre = new Vector3(0f, Mathf.Clamp(p.y, large ? .058f : .045f, large ? .229f : .178f), 0f);
            b.HandRotation = Quaternion.FromToRotation(lifted, axis) * original;
            if (large) Palm(.105f, .068f, new Vector3(.12f, .21f, .23f));
            else Palm(.089f, .061f, new Vector3(.21f, .32f, .27f));
            return true;
        }

        // The can and the rolled paper are flat across one axis. Choose the
        // closest of their four proper rotations, then slide along their length.
        if (id is "GEAR_Accelerant" or "GEAR_NewsprintRoll")
        {
            bool paper = id == "GEAR_NewsprintRoll";
            var shaft = frame * (paper ? new Vector3(side, .58f, .46f) : new Vector3(side, .69f, .63f)).normalized;
            var depth = frame * new Vector3(0f, 1f, paper ? .50f : 1f);
            var flat = Vector3.ProjectOnPlane(depth, shaft).normalized;
            var rot = paper ? Quaternion.LookRotation(shaft, flat) : Quaternion.LookRotation(flat, shaft);
            var best = rot;
            void Prefer(Quaternion q)
            {
                if (Quaternion.Angle(original, q) < Quaternion.Angle(original, best)) best = q;
            }
            Prefer(rot * Quaternion.AngleAxis(180f, Vector3.right));
            Prefer(rot * Quaternion.AngleAxis(180f, Vector3.up));
            Prefer(rot * Quaternion.AngleAxis(180f, Vector3.forward));
            b.HandRotation = best;
            if (paper)
            {
                b.ItemCentre = new Vector3(0f, .033f, Mathf.Clamp(p.z, -.162f, .162f));
                // The tied middle is narrower than either flared end.
                float end = Mathf.Abs(b.ItemCentre.z) / .162f;
                float span = Mathf.Clamp(b.Hand.NativePalmLength - (hand.Right ? .0805f : .0784f), 0f, .003f);
                Palm(.083f + .007f * end + (b.Hand.IsBareHand ? -span : .009f),
                    .062f - .008f * end + (b.Hand.IsBareHand ? span : -.001f),
                    new Vector3(hand.Right ? .16f - .02f * end : .17f, .28f, .32f + .07f * end));
            }
            else
            {
                b.ItemCentre = new Vector3(0f, Mathf.Clamp(p.y, .055f, .160f), 0f);
                Palm(.092f, .061f, new Vector3(hand.Right ? .23f : .25f, .36f, .25f));
            }
            return true;
        }

        var cup = CupSource(id);
        if (cup.MeshName != null)
        {
            float radius = cup.Size.z * .5f;
            // Keep the existing handle reference when actually touching the loop.
            if (p.x < -radius * .94f && Mathf.Abs(p.z) < .031f) return true;
            if (p.y < .018f && new Vector2(p.x, p.z).sqrMagnitude < radius * radius * .7f)
            {
                b.ItemCentre = new Vector3(p.x * .45f, 0f, p.z * .45f);
                b.HandRotation = Quaternion.FromToRotation(original * Vector3.up, b.Hand.NativePalmNormal) * original;
                Palm(.069f, .086f, new Vector3(.025f, .035f, .28f));
                return true;
            }
            // Slide around the wall, keeping the touched side against the palm.
            // The handle never swaps to the near side from the far side.
            var radial = new Vector3(p.x, 0f, p.z);
            if (radial.sqrMagnitude < .0001f) radial = Vector3.right;
            b.ItemCentre = new Vector3(0f, Mathf.Clamp(p.y, .041f, cup.Size.y - .034f), 0f);
            var turn = Quaternion.FromToRotation(lifted, axis) * original;
            var facing = Vector3.ProjectOnPlane(-b.Hand.NativePalmNormal, axis);
            b.HandRotation = Quaternion.AngleAxis(Vector3.SignedAngle(turn * radial, facing, axis), axis) * turn;
            Palm(.052f + radius, .067f, new Vector3(.095f, .18f, .23f));
            return true;
        }

        // Cloth and rolled bedding have no unique handle. Retain the local
        // surface point and approach, even on the opposite face or an end.
        b.ItemCentre = p;
        b.HandRotation = original;
        // BindStockCarryGrip already fitted the pinch point and channels
        // for this hand model. Only replace the contact on the rolled bag.
        if (IsPackedStockBedroll(b.Gear)) return true;
        Palm(.070f, .108f, new Vector3(.19f, .31f, .29f));
        if (TryGetActiveGearLocalVisualBounds(b.Gear, out var box))
        {
            // Support the contacted face. A fingertip approach needs more
            // distance from the wrist than the broad side of the palm.
            var e = box.extents;
            var d = box.center - p;
            var ext = Vector3.Scale(e,b.Gear.transform.lossyScale);
            float thickness = Mathf.Min(ext.x, Mathf.Min(ext.y, ext.z))*2f;
            float soft = Mathf.InverseLerp(.16f,.034f,thickness);
            if (b.Hand.SkinSource?.NeutralAsset is { } source &&
                TipPinchPose(System.IO.Path.GetFileName(source).ToLowerInvariant(),hand.Right) is { } pinch)
                b.Channels = Vector3.Lerp(new Vector3(.135f,.19f,.29f),pinch.Channels,soft);
            var inside = original * new Vector3(d.x / Mathf.Max(.0001f, e.x * e.x),
                d.y / Mathf.Max(.0001f, e.y * e.y), d.z / Mathf.Max(.0001f, e.z * e.z)).normalized;
            var local = Quaternion.Inverse(frame) * inside;
            // A broad face meets the pads on the near side of the palm.
            // At a thin seam, carry the contact toward thumb and index.
            float near = Mathf.Clamp01(.5f+local.y*.5f);
            var point = new Vector3(.032f*local.x, .041f+.034f*local.y, .094f+.053f*local.z);
            point=Vector3.Lerp(point,new Vector3(.003f,.070f,.110f),
                soft*near*Mathf.Clamp01(1f-Mathf.Abs(local.z)));
            // If a broad face runs back over the wrist, support its side on
            // the pads instead of allowing the load to engulf the palm.
            var reach=Quaternion.Inverse(frame)*(original*Vector3.Scale(d,b.Gear.transform.lossyScale));
            float back=Mathf.InverseLerp(.050f,.110f,-reach.z)*Mathf.InverseLerp(.55f,.80f,Mathf.Abs(local.x));
            point=Vector3.Lerp(point,new Vector3(Mathf.Sign(local.x)*.041f,.062f,.094f),back);
            // On deep folds the nearest seam can lie well above the broad palm.
            float fold=Mathf.InverseLerp(.15f,.18f,thickness)*Mathf.InverseLerp(.085f,.13f,reach.y);
            point=Vector3.Lerp(point,new Vector3(.001f,.071f,.107f),fold);
            b.HandPoint=b.Hand.NativePalmWrist+frame*point;
        }
        return true;
    }
}
