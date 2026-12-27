using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5TransferredHold
    {
        public PhysicalHandGrabState Hand;
        public Transform Weapon;
        public GearItem Gear;
        public bool ForeEnd;
        public Vector3 Position,HandPosition,ContactLocal;
        public Quaternion Rotation,HandRotation;
    }
    private P5TransferredHold _p5TransferredHold;

    private bool HasP5SupportingOwner(PhysicalHandGrabState primary,PhysicalHandGrabState support)
    {
        var s=_p5RifleSupport;
        if(s?.Held==true&&s.Primary==primary&&s.SupportHand==support)RefreshP5SupportHandGeneration(s);
        return s?.Held==true&&s.Primary==primary&&s.SupportHand==support
            &&s.Visual==primary?.NativeWeaponTransform&&IsP5SupportedGunHand(primary)&&IsP5SupportPhysicalReachValid(s)
            &&support!=null&&!HandOwnsItem(support)
            &&(support.Right?_rightControllerTracked:_leftControllerTracked)
            &&(support.Right?_rightGripButton:_leftGripButton).Held;
    }
    private bool TryTransferP5SupportingWeapon(PhysicalHandGrabState giving,PhysicalHandGrabState receiving)
    {
        if(!HasP5SupportingOwner(giving,receiving))return false;
        var anchor=receiving.Right?_rightControllerAnchor:_leftControllerAnchor;
        var weapon=giving.NativeWeaponTransform;
        var visible=_p5RifleSupport.SecondaryHandRoot;
        if(anchor==null||visible==null)return false;
        var gear=giving.NativeEquippedItem;
        bool foreEnd=gear.m_GunItem.m_GunType==GunType.Rifle&&(_p5TransferredHold?.Hand!=giving||!_p5TransferredHold.ForeEnd);
        var hold=new P5TransferredHold{Hand=receiving,Weapon=weapon,Gear=gear,ForeEnd=foreEnd,
            Position=Quaternion.Inverse(anchor.rotation)*(weapon.position-anchor.position),
            Rotation=Quaternion.Inverse(anchor.rotation)*weapon.rotation,
            HandPosition=weapon.InverseTransformPoint(visible.position),ContactLocal=_p5RifleSupport.ContactLocal,
            HandRotation=Quaternion.Inverse(weapon.rotation)*visible.rotation};
        // Same native Gear/weapon, no Drop, inventory transaction, or re-equip.
        // Keep the remaining contact where it actually was, including a fore-end
        // grip; never teleport the rear pistol grip into the supporting palm.
        giving.MoveNativePresentationTo(receiving);
        receiving.NativeGripLatched=true;receiving.GripIntentUntil=0;
        _p5TransferredHold=hold;
        if(_p5ManualReload?.Gear==gear){_p5ManualReload.Primary=receiving;_p5ManualReload.Manipulator=null;}
        _p5RifleSupport=null;_p5RifleVisualId=0;
        _p5HandResponses.Clear();
        _physicalGrabCommitFrame=Time.frameCount;_physicalGrabCommitGearId=SafeInstanceId(gear);_physicalGrabCommitRight=receiving.Right;
        PulseControllerHaptics(receiving.Right,.25f,.045f);
        LoggerInstance.Msg($"P5-WEAPON support-handoff frame={Time.frameCount} gear={SafeInstanceId(gear)} toRight={receiving.Right} nativeDrop=False");
        return true;
    }
    private bool TryP5RestoreRearPrimary(P5RifleSupport support)
    {
        var front=support.Primary;var rear=support.SupportHand;var retained=_p5TransferredHold;
        if(retained?.Hand!=front||!retained.ForeEnd||front.NativeEquippedItem.m_GunItem.m_GunType!=GunType.Rifle)return false;
        var frontVisual=_motionHandVisuals.FirstOrDefault(v=>v.Right==front.Right&&v.HandObject?.activeInHierarchy==true)?.HandObject.transform;
        var frontAnchor=front.Right?_rightControllerAnchor:_leftControllerAnchor;
        var rearAnchor=rear.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(frontVisual==null||frontAnchor==null||rearAnchor==null)return false;
        var weapon=front.NativeWeaponTransform;var point=weapon.TransformPoint(retained.ContactLocal);
        var handPoint=frontVisual.InverseTransformPoint(point);var handRotation=Quaternion.Inverse(weapon.rotation)*frontVisual.rotation;
        if(!TryTransferP5SupportingWeapon(front,rear))return false;
        EnsureP5RifleGeneration(rear);
        var s=_p5RifleSupport;if(s==null)throw new InvalidOperationException("Native fore-end geometry unavailable after rear ownership restoration");
        // The original front Grip never released: preserve that same real
        // material contact as support. No second inventory owner or re-equip.
        s.SupportHand=front;s.Held=true;s.Blend=1;s.ContactLocal=retained.ContactLocal;
        s.AcquiredContactLocal=s.ContactLocal; s.LockedDistance=0;
        s.ContactVectorLocal=Quaternion.Inverse(weapon.rotation)*(frontAnchor.position-rearAnchor.position);
        s.SecondaryHandRoot=frontVisual;s.SecondaryHandContactLocal=handPoint;s.SecondaryHandInVisual=handRotation;
        s.ControllerContactLocal=Quaternion.Inverse(frontAnchor.rotation)*(point-frontAnchor.position);
        s.SecondaryHandInController=Quaternion.Inverse(frontAnchor.rotation)*frontVisual.rotation;
        s.PrimaryControllerContactLocal=Quaternion.Inverse(rearAnchor.rotation)*(point-rearAnchor.position);
        s.AcquiredPrimaryControllerContactLocal=s.PrimaryControllerContactLocal;
        s.SecondaryHandInPrimaryController=Quaternion.Inverse(rearAnchor.rotation)*frontVisual.rotation;
        LoggerInstance.Msg($"P5-WEAPON rear-grip-restored frame={Time.frameCount} rearRight={rear.Right} frontGripRetained=True nativeDrop=False");
        return true;
    }
    private void ApplyP5TransferredHold(PhysicalHandGrabState hand,Transform controller,ref Vector3 p,ref Quaternion q)
    {
        var hold=_p5TransferredHold;
        if(hold==null)return;
        if(hold.Hand?.NativeEquippedItem!=hold.Gear||hold.Hand.NativeReleasePending){_p5TransferredHold=null;return;}
        if(!IsP5SupportedGunHand(hold.Hand))return; // native reload may temporarily hide/rebind its same Gear
        if(hold.Hand.NativeWeaponTransform!=hold.Weapon)hold.Weapon=hold.Hand.NativeWeaponTransform;
        if(hold.Hand!=hand)return;
        p=controller.position+controller.rotation*hold.Position;q=controller.rotation*hold.Rotation;
    }
    private void ApplyP5TransferredHand()
    {
        var hold=_p5TransferredHold;
        if(hold==null||hold.Hand?.NativeWeaponTransform!=hold.Weapon||!IsP5SupportedGunHand(hold.Hand))return;
        var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hold.Hand.Right&&v.HandObject?.activeInHierarchy==true);
        visual?.HandObject.transform.SetPositionAndRotation(hold.Weapon.TransformPoint(hold.HandPosition),hold.Weapon.rotation*hold.HandRotation);
    }
    private MotionButtonState P5SmallTriggerState(bool right)=>new(){
        Held=right?_rightTriggerHeld:_leftTriggerHeld,
        PressedThisFrame=right?_rightTriggerPressedThisFrame:_leftTriggerPressedThisFrame,
        ReleasedThisFrame=right?_rightTriggerReleasedThisFrame:_leftTriggerReleasedThisFrame};
    private bool P5SmallMechanismOwnsTrigger(PhysicalHandGrabState hand,PhysicalHandGrabState other)
    {
        // Native Interact is queried before late physical ownership updates.
        // HUMAN repair run13 proved one free Trigger both reserved a cartridge
        // and opened the adjacent cabin exit. Claim the same exact geometric
        // small-part context at that input boundary, before either transaction.
        if(_woodMatch is { } pack && pack.Holder==other && pack.Picker==hand && pack.Box){
            var grip=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
            if(grip && ((grip.position-pack.Box.TransformPoint(pack.Mouth)).sqrMagnitude<.119f*.119f ||
                (grip.position-pack.Box.position).sqrMagnitude<.13f*.13f))return true;
        }
        if(P5PhysicalFlareOwnsTrigger(hand,other))return true;
        if(TrialClothingOwnsTrigger(hand))return true;
        if(_p5AmmoPouch?.ReservedHand==hand&&_p5AmmoPouch.ReservedRound!=null
            &&hand?.HeldItem==_p5AmmoPouch.ReservedRound)return true;
        if(hand==null||other==null||!IsP5SupportedGunHand(other)||HandOwnsItem(hand))return false;
        var support=_p5RifleSupport;
        if(support?.Held==true&&support.Primary==other&&support.SupportHand==hand)return true;
        var s=_p5ManualReload;
        if(s?.Primary==other&&s.Root==other.NativeWeaponTransform){
            if(s.ExtractorHand==hand)return true;
            if(s.Amount>=.96f&&s.ExtractorContact!=null&&TryP5MechanismContact(hand,s.ExtractorContact,out _))return true;
            if(s.Manipulator==hand)return true;
            if(TryP5MechanismContact(hand,s.Contact,out _))return true;
        }
        var p=_p5AmmoPouch;var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(p?.Primary!=other||anchor==null||GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,other.HeldItem)!=null)return false;
        if(p.BodyFrameValid&&p.Available<=0)return (anchor.position-p.BodyPosition).sqrMagnitude<.105f*.105f;
        return p.Preview?.activeInHierarchy==true&&p.Source?.m_InPlayerInventory==true
            &&TryP5FirearmSupportContact(hand,p.Contact,out _);
    }
    private MotionButtonState ResolveP5RoundHoldInput(PhysicalHandGrabState hand,MotionButtonState grip)
    {
        var pouch=_p5AmmoPouch;
        if(pouch?.TriggerHeld!=true)return grip;
        if(pouch.ReservedHand==null||pouch.ReservedRound==null){pouch.ReservedHand=null;pouch.ReservedRound=null;pouch.TriggerHeld=false;return grip;}
        if(pouch.ReservedHand!=hand)return grip;
        if(hand.HeldItem!=pouch.ReservedRound){pouch.TriggerHeld=false;return grip;}
        // Optional deliberate transfer into normal Grip holding, without a Drop
        // or another native inventory transaction. Trigger-only pinch remains
        // the default. Only a NEW Grip edge changes this exact held reservation.
        if(grip.PressedThisFrame){pouch.TriggerHeld=false;return grip;}
        return P5SmallTriggerState(hand.Right);
    }
}
