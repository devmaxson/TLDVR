using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5ClothingContact
    {
        public GearItem Gear;public float Since;public bool Inside;
        public int Frame=-1,PlayerId;public Vector3 Origin;public Quaternion OriginRotation;
    }
    private readonly P5ClothingContact _p5ClothingLeft=new(),_p5ClothingRight=new();
    private bool _p5ClothingFaultLogged;
    private void ResetP5ClothingContacts()
    {
        ResetP5HandGarmentRemoval();
        _p5ClothingLeft.Gear=null;_p5ClothingLeft.Inside=false;_p5ClothingLeft.Frame=-1;
        _p5ClothingRight.Gear=null;_p5ClothingRight.Inside=false;_p5ClothingRight.Frame=-1;
    }
    private bool P5ClothingReady(PlayerManager player)=>_sessionStarted&&_sessionFocused&&!_p5MenuFocusResetPending
        &&!_menuWasOpen&&!_inspectModeActive&&!IsGameObjectActive(_menuQuad)
        &&_calibrationHand==null&&!_p5WristCalibrationActive
        &&player!=null&&player.GetControlMode()==PlayerControlMode.Normal&&!player.IsActionInProgress;

    private bool TryP5ClothingZone(PhysicalHandGrabState hand,Transform anchor,out Vector3 target)
    {
        target=default;var clothing=hand?.HeldItem?.m_ClothingItem;
        if(clothing==null||anchor==null||clothing.IsWearing())return false;
        if(clothing.m_Region==ClothingRegion.Hands){
            var other=hand.Right?_leftPhysicalGrab:_rightPhysicalGrab;
            var opposite=hand.Right?_leftControllerAnchor:_rightControllerAnchor;
            if(opposite==null||HandOwnsItem(other)||!(hand.Right?_leftControllerTracked:_rightControllerTracked))return false;
            target=opposite.position;
            return (anchor.position-target).sqrMagnitude<=.13f*.13f;
        }
        if(clothing.m_Region==ClothingRegion.Head){
            var head=_xrWorldCamera?.transform;if(head==null)return false;
            // Crown above the tracked eyes in gravity space, never a face cone.
            target=head.position+Vector3.up*.15f;
            return anchor.position.y>=head.position.y+.065f&&(anchor.position-target).sqrMagnitude<=.15f*.15f;
        }
        if(!TryP5BodyFrame(out var origin,out var yaw,out var height))return false;
        if(clothing.m_Region==ClothingRegion.Chest){
            target=origin+yaw*new Vector3(0,height*.74f,.08f);
            return (anchor.position-target).sqrMagnitude<=.20f*.20f;
        }
        if(clothing.m_Region==ClothingRegion.Legs){
            target=origin+yaw*new Vector3(0,height*.50f,.06f);
            var local=Quaternion.Inverse(yaw)*(anchor.position-target);
            return Mathf.Abs(local.y)<=.23f&&new Vector2(local.x,local.z).sqrMagnitude<=.22f*.22f;
        }
        if(clothing.m_Region==ClothingRegion.Feet){
            // Native footwear is a PAIR, not two invented inventory garments.
            // Either inferred lower-leg/foot target equips that native pair.
            var left=origin+yaw*new Vector3(-.11f,.12f,.07f);
            var right=origin+yaw*new Vector3(.11f,.12f,.07f);
            target=(anchor.position-left).sqrMagnitude<(anchor.position-right).sqrMagnitude?left:right;
            return (anchor.position-target).sqrMagnitude<=.18f*.18f;
        }
        return false; // Native face/neck/accessories retain explicit Inventory.
    }
    private void UpdateP5PhysicalClothing()
    {
        if (TrialDressingEnabled) {
            try { UpdateTrialWear(); }
            catch (Exception e) { ResetTrialDressing(); P5HandGarmentRemovalFault(e); }
            return;
        }
        TickP5HandGarmentRemoval();
        var player=GameManager.GetPlayerManagerComponent();
        if(!P5ClothingReady(player)){ResetP5ClothingContacts();return;}
        for(int side=0;side<2;side++){
            bool right=side==1;
            var entry=right?_p5ClothingRight:_p5ClothingLeft;
            var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
            var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
            var gear=hand?.HeldItem;var grip=right?_rightGripButton:_leftGripButton;
            if(!(right?_rightControllerTracked:_leftControllerTracked)||gear==null||gear.m_ClothingItem==null
                ||!TryP5ClothingZone(hand,anchor,out _)){
                entry.Gear=null;entry.Inside=false;entry.Frame=-1;continue;
            }
            var playerId=SafeInstanceId(player);
            bool sameContact=entry.Inside&&entry.Gear==gear&&entry.Frame>=Time.frameCount-1
                &&entry.PlayerId==playerId&&Vector3.Distance(entry.Origin,_trackingOriginPosition)<.01f
                &&Quaternion.Angle(entry.OriginRotation,_trackingOriginRotation)<1f;
            // A real release must immediately follow tracked, held contact in
            // the same player/reference-space generation. Mode/focus gaps and
            // synthesized cleanup edges are not dressing intent.
            if(grip.ReleasedThisFrame){
                bool wear=sameContact&&Time.unscaledTime-entry.Since>=.12f;
                entry.Gear=null;entry.Inside=false;entry.Frame=-1;
                if(wear)WearP5PhysicalClothing(hand,anchor,gear,player);
                continue;
            }
            if(!grip.Held){entry.Gear=null;entry.Inside=false;entry.Frame=-1;continue;}
            if(!sameContact){
                entry.Gear=gear;entry.Since=Time.unscaledTime;entry.Inside=true;entry.PlayerId=playerId;
                entry.Origin=_trackingOriginPosition;entry.OriginRotation=_trackingOriginRotation;
                PulseControllerHaptics(right,.12f,.025f);
            }
            entry.Frame=Time.frameCount;
            // Proximity, Trigger, and continued Grip NEVER execute wear.
        }
    }
    private void WearP5PhysicalClothing(PhysicalHandGrabState hand,Transform anchor,GearItem gear,PlayerManager player,ClothingLayer? previous=null)
    {
        var id=SafeInstanceId(gear);var position=gear.transform.position;var rotation=gear.transform.rotation;
        try{
            // Reuse P3's qualified atomic native pickup boundary. Never set
            // inventory flags, clothing layers, warmth, or replacement state.
            PrepareHeldPhysicalItemForNativeStow(hand,gear,anchor);
            bool picked=player.ProcessPickupItemInteraction(gear,false,true,false);
            if(!P5OwnsInventoryGear(gear)){
                if(TryGetLiveGearItem(gear,out var live)&&!live.m_InPlayerInventory)
                    RestoreHeldPhysicalItemAfterNativeStowFailure(hand,live,anchor);
                return;
            }
            CompleteHeldPhysicalItemNativeStow(hand,gear,id);
            // Installed2.60 D0BC60->D0BCF0 dispatches clothing to CE5360 with
            // its automatic-layer sentinel. That path removes the old garment
            // before CE49F0 refuses a worn-out replacement. Honor the native
            // ruined state before dispatch so refusal preserves the worn layer.
            // Healthy garments still use native free-layer/replacement policy.
            // Its false Boolean also occurs on a successful clothing action.
            if(!gear.IsWornOut()&&!gear.m_ClothingItem.IsWearing()){
                if(previous.HasValue && player.GetClothingInSlot(gear.m_ClothingItem.m_Region,previous.Value)==null)
                    player.UseClothingItem(gear,previous.Value);
                else player.UseInventoryItem(gear,false);
            }
            bool worn=gear.m_ClothingItem.IsWearing()&&P5OwnsInventoryGear(gear);
            if(worn){
                PulseControllerHaptics(hand.Right,.35f,.06f);
                LoggerInstance.Msg($"P5-CLOTHING worn gear={id} right={hand.Right} region={gear.m_ClothingItem.m_Region} layer={gear.m_ClothingItem.GetEquippedLayer()} nativePickup={picked} nativeInventory=True layerWrites=False");
                return;
            }
            // Native refusal after a deliberate release leaves the exact
            // original item safely in native inventory. Do not manufacture a
            // replacement, silently Drop it, or attach it to an unheld Grip.
            LoggerInstance.Msg($"P5-CLOTHING native-refusal gear={id} right={hand.Right} remainingInventory={P5OwnsInventoryGear(gear)} quantityWrites=False");
        }catch(Exception e){
            if(P5OwnsInventoryGear(gear))CompleteHeldPhysicalItemNativeStow(hand,gear,id);
            else if(TryGetLiveGearItem(gear,out var live)&&!live.m_InPlayerInventory)
                RestoreHeldPhysicalItemAfterNativeStowFailure(hand,live,anchor);
            if(!_p5ClothingFaultLogged){_p5ClothingFaultLogged=true;LoggerInstance.Warning($"P5-CLOTHING native transaction fault; original ownership retained: {e.GetType().Name}: {e.Message}");}
        }
    }
}
