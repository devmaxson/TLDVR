using UnityEngine;
using Il2Cpp;
using TLDVR.FullBodyTrial;
namespace TLDVR.Core;
public sealed partial class CoreMod {
    private bool technicalStrap;
    private readonly P5WeaponSlot lampPocket=new(){Pocket=true,Name="CHEST_LIGHT"};
    private bool lampFault;
    private float lampRead, lampBuild;
    private static bool ChestLight(GearItem gear)=>gear && SafeGearName(gear,null) is "GEAR_Flashlight" or "GEAR_Flashlight_LongLasting";
    private void ClearChestLight(){
        DestroyP5SlotModel(lampPocket);
        lampPocket.Gear=null;lampRead=lampBuild=0;technicalStrap=false;lampFault=false;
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
            if(P5OwnsInventoryGear(own)){PracticeCompleted(10);slot.Gear=own;PulseControllerHaptics(hand.Right,.15f,.03f);}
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
            hand.GripIntentUntil=0;
        }finally{
            if(item && !item.m_InPlayerInventory && !IsGearOwnedByEitherVrHand(item) && pm.m_ItemInHands!=item)
                pm.ProcessPickupItemInteraction(item,false,true,true);
        }
        return true;
    }
}