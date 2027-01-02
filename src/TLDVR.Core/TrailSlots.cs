using UnityEngine;
using Il2Cpp;
using TLDVR.FullBodyTrial;
namespace TLDVR.Core;
public sealed partial class CoreMod {
    private bool packShoulder;
    private bool ReservePackShoulder=>handTrial && !viewOnly;
    private readonly P5WeaponSlot lampPocket=new(){Pocket=true,Name="CHEST_LIGHT"};
    private bool lampFault;
    private float lampRead, lampBuild;
    private static bool ChestLight(GearItem gear)=>gear && SafeGearName(gear,null) is "GEAR_Flashlight" or "GEAR_Flashlight_LongLasting";
    private bool HasFittedPocketGrip(GearItem gear,bool right){
        string key="chest-world:"+gear.name+(right?":right:":":left:");
        return _gripCalibrationPoses.ContainsKey(key+"forward") || _gripCalibrationPoses.ContainsKey(key+"alternate");
    }

    // Read the same four approved fits used for ordinary world pickup.
    // Interpolate the corrections too. Switching keys at the trigger edge
    // would otherwise jump by the entire wrist and barrel correction.
    private GripCalibrationPose LampCorrection(PhysicalHandGrabState hand,GearItem gear,GripCalibrationPose target){
        float t=hand.NativeAlternateGripBlend;
        if(!hand.DrawnFromLampPocket || !gear || hand.NativeEquippedItem!=gear ||
           !IsFlashlightGear(gear) || t==(hand.NativeAlternateGripTarget?1f:0f))return target;
        var other=GetGripCalibrationPose(gear,hand.Right,false,!hand.NativeAlternateGripTarget);
        var from=hand.NativeAlternateGripTarget?other:target;
        var to=hand.NativeAlternateGripTarget?target:other;
        if(from==null || to==null)return target;
        var value=hand.LampDuringTurn;
        value.Position=Vector3.Lerp(from.Position,to.Position,t);
        value.Euler=Quaternion.Slerp(Quaternion.Euler(from.Euler),Quaternion.Euler(to.Euler),t).eulerAngles;
        value.HandEuler=Quaternion.Slerp(Quaternion.Euler(from.HandEuler),Quaternion.Euler(to.HandEuler),t).eulerAngles;
        value.HandClosure=Mathf.Lerp(from.HandClosure,to.HandClosure,t);
        value.HandThumb=Mathf.Lerp(from.HandThumb,to.HandThumb,t);
        return value;
    }

    // The FPH model and the world prop have distinct pivots. Keep the approved
    // left/right aim, but make room for the cylinder in the current glove.
    // F8 poses (including either endpoint of a turn) always remain authoritative.
    private bool StockChestBeam(PhysicalHandGrabState hand){
        if(!hand.DrawnFromLampPocket || !hand.NativeEquippedItem || hand.NativeReleasePending ||
           !IsFlashlightGear(hand.NativeEquippedItem))return false;
        string forward=hand.Right?"flashlight:right:forward":"flashlight:left:forward";
        string alternate=hand.Right?"flashlight:right:alternate":"flashlight:left:alternate";
        // Older installations shipped the same four defaults as TSV rows.
        // Compare every component exactly, including the independent thumb.
        static bool Original(GripCalibrationPose value, string key){
            if(value==null || !DefaultGripCorrections.TryGetValue(key,out var old))return false;
            return ReferenceEquals(value,old) ||
                value.Position.Equals(old.Position) && value.Euler.Equals(old.Euler) &&
                value.HandEuler.Equals(old.HandEuler) && value.HandClosure==old.HandClosure &&
                value.HandThumb==old.HandThumb;
        }
        return Original(GetGripCalibrationPose(hand.NativeEquippedItem,hand.Right,false,false),forward)
            && Original(GetGripCalibrationPose(hand.NativeEquippedItem,hand.Right,false,true),alternate);
    }

    private void SeatNativeChestBeam(PhysicalHandGrabState hand, Transform controller,
        ref Quaternion rotation, ref Vector3 position){
        if(!hand.HasNativeDetachedLocalBounds || !StockChestBeam(hand))return;
        foreach(var palm in _motionHandVisuals){
            if(palm.Right!=hand.Right || !palm.HasNativePalmFrame || !palm.PoseRenderer ||
               !palm.HandObject || !palm.HandObject.activeInHierarchy)continue;
            var basis=palm.PoseRenderer.transform;
            var along=basis.TransformDirection(palm.NativePalmAlong);
            var across=basis.TransformDirection(palm.NativePalmAcross);
            var normal=basis.TransformDirection(palm.NativePalmNormal);
            // The TLD rig is curled even at the first key. Take the line
            // between thumb and fingers in that rig, measured from the wrist.
            float size=Mathf.Clamp(palm.NativePalmLength/.0795f,.94f,1.06f);
            var pivot=basis.TransformPoint(palm.NativePalmWrist)+size*
                (along*(hand.Right?.107f:.113f)+normal*((hand.Right?.058f:.056f)+(palm.IsBareHand?0:.003f)));
            if(!float.IsFinite(pivot.sqrMagnitude) || (pivot-controller.position).sqrMagnitude>.21f*.21f)return;
            var shaft=(across+along+normal*.18f).normalized;
            float turn=hand.NativeAlternateGripBlend;
            pivot+=normal*PocketTurn.Roll(turn);
            var spin=Quaternion.AngleAxis(180f*turn,Vector3.Cross(shaft,along+normal*.05f));
            var axis=spin*shaft;
            var centre=hand.NativeDetachedVisualCenter;
            // Keep the pivot on the wooden portion, clear of the head and tail ring.
            float length=Mathf.Abs(hand.NativeDetachedLocalBounds.size.z*hand.NativeWeaponTransform.lossyScale.z);
            if(length<.17f || length>.38f)return;
            var seat=centre-Vector3.forward*(length*.184f);
            rotation=Quaternion.FromToRotation(rotation*Vector3.forward,axis)*rotation;
            position=pivot-rotation*seat;
            return;
        }
    }

    private void ClearChestLight(){
        DestroyP5SlotModel(lampPocket);
        _leftPocketPalm=_rightPocketPalm=null;lampPocket.Gear=null;lampRead=lampBuild=0;packShoulder=false;lampFault=false;
    }
    private void HideChestLight(){
        lampFault=true;DestroyP5SlotModel(lampPocket);
    }
    private void UpdateChestLight(){
        if(lampFault || !handTrial || viewOnly)return;
        var slot=lampPocket;
        var pm=GameManager.GetPlayerManagerComponent();
        bool available=PackAvailable && pm && pm.GetControlMode()==PlayerControlMode.Normal &&
            !pm.IsActionInProgress && !satchelHeld() && !_p5WristCalibrationActive;
        bool satchelHeld()=>satchel!=null && satchel.Visible;
        if(!available || !TryP5BodyFrame(out var origin,out var rotation,out var height)){
            if(slot.Model)slot.Model.SetActive(false);
            return;
        }
        // Keep the fire kit free. Offset from the fitted cloth rather than face direction.
        slot.Position=origin+rotation*new Vector3(-.193f,.705f*height,.181f);
        if(Mounted(TrialRig.Mount.LeftChest,out var fabric)){
            slot.Position=fabric.Point+rotation*new Vector3(-.06f,-.175f,.042f);
            if(fabric.Region!=TrialRig.Mount.LeftChest)
                slot.Position=origin+rotation*new Vector3(-.193f,.705f*height,.181f);
        }
        if(Time.unscaledTime>=lampRead){
            lampRead=Time.unscaledTime+1;
            if(!P5OwnsInventoryGear(slot.Gear)){
                slot.Gear=null;
                var inv=GameManager.GetInventoryComponent();
                if(inv?.m_Items!=null)foreach(var entry in inv.m_Items){
                    var gear=entry?.m_GearItem;
                    if(ChestLight(gear) && gear.m_InPlayerInventory){slot.Gear=gear;break;}
                }
            }
        }
        if(slot.ModelGear!=slot.Gear)DestroyP5SlotModel(slot);
        bool show=slot.Gear && P5OwnsInventoryGear(slot.Gear) && pm.m_ItemInHands!=slot.Gear && !IsGearOwnedByEitherVrHand(slot.Gear);
        if(show && !slot.Model && !slot.ModelGear && Time.unscaledTime>=lampBuild){
            lampBuild=Time.unscaledTime+2;
            BuildP5SlotModel(slot);
        }
        if(!slot.Model)return;
        if(show){
            var rot=Quaternion.LookRotation(rotation*Vector3.down,rotation*Vector3.forward)*slot.ModelRotationBasis;
            slot.Model.transform.SetPositionAndRotation(slot.Position-rot*Vector3.Scale(slot.ModelBounds.center,slot.Model.transform.localScale),rot);
        }
        slot.Model.SetActive(show);
    }
    // The chest pocket hands over the world mesh. Fit its shaft to the
    // knuckle line after the visible wrist has taken its comfort pose.
    private sealed class PocketFit {
        public MotionHandVisual Palm;
        public GearItem Item;
        public Vector3 Local, Axis;
        public bool Ready;
    }
    private PocketFit _leftPocketPalm,_rightPocketPalm;
    private void SeatPocketLamp(PhysicalHandGrabState hand, Transform anchor, GripProfile profile,
        ref Vector3 position,ref Quaternion rotation){
        var fit=hand.Right?_rightPocketPalm:_leftPocketPalm;
        if(fit==null || fit.Item!=hand.HeldItem || fit.Palm?.PoseRenderer==null ||
           !fit.Palm.HandObject || !fit.Palm.HandObject.activeInHierarchy){
            fit=new PocketFit{Item=hand.HeldItem};
            foreach(var v in _motionHandVisuals){
                if(v.Right==hand.Right && v.HasNativePalmFrame && v.PoseRenderer && v.HandObject &&
                    v.HandObject.activeInHierarchy){fit.Palm=v;break;}
            }
            if(fit.Palm==null)return;
            if(hand.Right)_rightPocketPalm=fit;else _leftPocketPalm=fit;
            if(TryGetGearLocalVisualBounds(fit.Item,out var bounds)){
                ResolveGripGeometry(fit.Item,bounds,profile,out var axis,out _);
                var scale=fit.Item.transform.lossyScale;
                var point=bounds.center-axis*(GetBoundsExtent(bounds,axis)*profile.GripFromRear);
                fit.Local=Vector3.Scale(point,scale);
                fit.Axis=Vector3.Scale(axis,scale).normalized;
                fit.Ready=fit.Axis.sqrMagnitude>.9f && fit.Local.sqrMagnitude<.25f*.25f;
            }
        }
        if(!fit.Ready)return;
        var palm=fit.Palm;
        var basis=palm.PoseRenderer.transform;
        var along=basis.TransformDirection(palm.NativePalmAlong);
        var across=basis.TransformDirection(palm.NativePalmAcross);
        var normal=basis.TransformDirection(palm.NativePalmNormal);
        var target=basis.TransformPoint(palm.NativePalmWrist)+along*(palm.NativePalmLength*.828f)
            +normal*(palm.IsBareHand?.051f:.054f);
        if(!float.IsFinite(target.sqrMagnitude) || (target-anchor.position).sqrMagnitude>.19f*.19f)return;
        // The beam runs from pinky to index. Roll with the wrist throughout
        // the grip change, with no endpoint selection at ninety degrees.
        // The long arc through the wrist adds the wrist's comfort pitch
        // to the half-turn. Rotate towards the knuckles instead, mirrored
        // by the measured palm axes, so the two contributions cancel.
        var turn=Quaternion.AngleAxis(180f*hand.NativeAlternateGripBlend,Vector3.Cross(across,along));
        var authored=anchor.rotation*hand.RotationOffset;
        rotation=turn*Quaternion.FromToRotation(authored*fit.Axis,across)*authored;
        position=target-rotation*fit.Local;
    }

    private bool TryChestLight(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,MotionButtonState grip){
        if(!handTrial || viewOnly || lampFault || !anchor || !(grip.PressedThisFrame || grip.ReleasedThisFrame) ||
            !PackAvailable || satchel!=null || _p5SlotPendingHand!=null)return false;
        var slot=lampPocket;
        if((anchor.position-slot.Position).sqrMagnitude>.081f*.081f)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress)return false;
        var own=hand.HeldItem??hand.NativeEquippedItem;
        if(grip.ReleasedThisFrame && ChestLight(own)){
            if(hand.HeldItem){
                if(!TryStowPhysicalItemAtStorage(hand,anchor,true))return false;
            }else StowNativeEquippedGrab(hand);
            if(P5OwnsInventoryGear(own)){slot.Gear=own;PulseControllerHaptics(hand.Right,.15f,.03f);}
            return true;
        }
        var gear=slot.Gear;
        if(!grip.PressedThisFrame || !grip.Held || HandOwnsItem(hand) || hand.NativeReleasePending ||
            slot.Model?.activeInHierarchy!=true || !ChestLight(gear) || !P5OwnsInventoryGear(gear) ||
            gear.m_CantDropItem || IsGearOwnedByEitherVrHand(gear) || pm.m_ItemInHands==gear ||
            GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other?.HeldItem))return false;
        var item=gear.Drop(1,false,false,false);
        if(!item || item.m_InPlayerInventory)return false;
        try{
#if !WINTERMUTE
            item.InitializeInteraction();
#endif
            item.transform.position=anchor.position;
            BeginPhysicalGrab(hand,anchor,item,suppressItemInfoPresentation:true);
            // Enter the same pickup and FPS prop path as a light taken from
            // the world. The native slot is exclusive. Never displace the
            // opposite hand or abandon a personally fitted world prop.
            if(hand.HeldItem==item && !pm.m_ItemInHands && !other.NativeEquippedItem &&
               !HasFittedPocketGrip(item,hand.Right))
                TryActivateHeldPhysicalItem(hand,anchor,automatic:true);
            if(hand.NativeEquippedItem==item || hand.HeldItem==item){
                hand.PhysicalNativeGripPresentation=hand.HeldItem==item;
                hand.DrawnFromLampPocket=true;
                hand.PocketChange.Set(hand.NativeAlternateGripBlend);
            }
            hand.GripIntentUntil=0;
        }finally{
            if(item && !item.m_InPlayerInventory && !IsGearOwnedByEitherVrHand(item) && pm.m_ItemInHands!=item)
                pm.ProcessPickupItemInteraction(item,false,true,true);
        }
        return true;
    }
}