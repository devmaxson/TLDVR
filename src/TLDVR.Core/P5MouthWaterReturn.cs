using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.IntBackedUnit;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _p5WaterFactoryHookReady,_p5CapturingReturnedWater;
    private GearItem _p5ReturnedWater;
    private Panel_PickWater _p5WaterReturnPicker;
    private WaterSupply _p5MouthPooledWater;
    private ItemLiquidVolume _p5MouthBottleVolume,_p5MouthPoolAtStart;
    private void InstallP5MouthWaterReturn()
    {
        try{
            //2.60 DropWater(B71550) calls its own InstantiateWaterBottle
            // (B71160), returning the actual Gear before native Drop. The old
            // GearItem.InstantiateWater observer does not see that route.
            var method=typeof(Panel_PickWater).GetMethod("InstantiateWaterBottle",
                BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,
                null,new[]{typeof(ItemLiquidVolume),typeof(Il2CppTLD.Gear.LiquidType)},null);
            if(method==null||method.ReturnType!=typeof(GearItem))
                throw new MissingMethodException("Panel_PickWater.InstantiateWaterBottle(ItemLiquidVolume,LiquidType)");
            _harmony.Patch(method,
                postfix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5ObserveNativeReturnedWater),BindingFlags.Static|BindingFlags.NonPublic)));
            _p5WaterFactoryHookReady=true;
        }catch(Exception e){P5MouthFault(e);}
    }
    private static void P5ObserveNativeReturnedWater(Panel_PickWater __instance,GearItem __result)
    {
        var c=Instance;
        if(c?._p5CapturingReturnedWater==true&&c._p5WaterReturnPicker==__instance
            &&__result?.m_LiquidItem!=null){
            c._p5ReturnedWater=__result;
        }
    }
    private static ItemLiquidVolume P5TransferredWater(ItemLiquidVolume before, ItemLiquidVolume after,
        ItemLiquidVolume limit)
    {
        return after <= before ? ItemLiquidVolume.Zero : ItemLiquidVolume.Min(after - before, limit);
    }

    // TLD owns both pool accounting and creation of the returned world GearItem.
    private GearItem WithdrawP5WaterBottle(WaterSupply supply, ItemLiquidVolume volume)
    {
        var picker = InterfaceManager.GetPanel<Panel_PickWater>();
        if (picker == null || !_p5WaterFactoryHookReady || _p5CapturingReturnedWater)
            throw new InvalidOperationException("Native water return factory unavailable");
        _p5ReturnedWater = null;
        _p5WaterReturnPicker = picker;
        _p5CapturingReturnedWater = true;
        try {
            picker.DropWater(supply, volume, null);
            if (_p5ReturnedWater == null || _p5ReturnedWater.m_InPlayerInventory)
                throw new InvalidOperationException("Native withdrawal did not produce a world bottle");
            return _p5ReturnedWater;
        } finally {
            _p5CapturingReturnedWater = false;
            _p5WaterReturnPicker = null;
            _p5ReturnedWater = null;
        }
    }

    private void ReturnP5RemainingMouthWater(PhysicalHandGrabState hand)
    {
        var supply=_p5MouthPooledWater;
        _p5MouthPooledWater=null;
        if(supply==null)return;
        // Native drinking owns the consumed amount. Withdraw only the unused
        // portion of the original physical bottle from the actual pooled owner.
        var consumed=P5TransferredWater(supply.m_VolumeInLiters, _p5MouthPoolAtStart, _p5MouthBottleVolume);
        var remaining=_p5MouthBottleVolume-consumed;
        if(remaining<=ItemLiquidVolume.Zero)return;
        if(remaining>supply.m_VolumeInLiters)throw new InvalidOperationException("Remaining native bottle exceeds its real water owner");
        var bottle = WithdrawP5WaterBottle(supply, remaining);
        var anchor=hand?.Right==true?_rightControllerAnchor:_leftControllerAnchor;
        var pose=_p5MouthVisual?.NativeWeaponTransform;
        bool returnGrip=pose && anchor && _p5MouthHand==hand && _p5MouthCancelRequested && consumed<=ItemLiquidVolume.Zero;
        if(pose!=null)bottle.transform.SetPositionAndRotation(pose.position,pose.rotation);
        bottle.InitializeInteraction();
        ClearP5MouthWaterVisual();
        if(hand!=null&&anchor!=null&&!HandOwnsItem(hand)
            &&(hand.Right?_rightControllerTracked:_leftControllerTracked)
            &&(hand.Right?_rightGripButton.Held:_leftGripButton.Held))
            BeginPhysicalGrab(hand,anchor,bottle,suppressItemInfoPresentation:true);
        if(returnGrip && hand?.HeldItem==bottle){
            // Pickup merged the original bottle into the game's water supply.
            // Releasing the mouth gesture is not a new grip. Retain the exact
            // tracked frame after TLD returns the same unconsumed portion.
            var root=bottle.transform;
            root.SetPositionAndRotation(anchor.TransformPoint(_p5MouthVisualPosition),anchor.rotation*_p5MouthVisualRotation);
            RememberTouch(hand,anchor,root);
        }
        if(hand?.HeldItem!=bottle){
            // DropWater creates a native world wrapper without a loose-body
            // release. Moving that wrapper to the consumed visual's pose leaves
            // an unheld tracking/release remainder suspended at the mouth.
            // Reuse the established loose Gear physics boundary at that exact
            // pose; native collision/gravity determine its landing.
            var position=bottle.transform.position;var rotation=bottle.transform.rotation;
            bottle.ToggleColliders(true);
            NormalizeVrWorldGearScale(bottle);NormalizeVrWorldGearColliders(bottle);
            bottle.EnablePhysics();
            var body=bottle.GetComponent<Rigidbody>();
            if(body==null)throw new InvalidOperationException("Native returned water has no loose Rigidbody after EnablePhysics");
            body.position=position;body.rotation=rotation;
            body.isKinematic=false;body.useGravity=true;body.detectCollisions=true;
            body.constraints=RigidbodyConstraints.None;
            body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            ApplyReleasedPhysicsProfile(bottle,body);body.WakeUp();
            RegisterReleasedGearGuard(bottle,body);
        }
        // Keep the exact recovered Gear inside the existing own-progress
        // handoff until the generic menu poll observes the native panel closed.
        // Otherwise the enclosing UI cleanup immediately drops this real bottle
        // in the same frame as its successful native return (run269/05).
        if(_p5MouthHand==hand){
            _p5MouthGear=bottle;_p5MouthWater=false;
            if(hand?.HeldItem==bottle){
                // Native drinking can finish at full thirst with a physical
                // remainder still held at the mouth. Its factory creates a new
                // Gear identity, not a new controller gesture. Carry the same
                // one-attempt latch across that exact native handoff. The usual
                // measured mouth exit still rearms a deliberate later entry.
                var entry=hand.Right?_p5MouthRightEntry:_p5MouthLeftEntry;
                entry.GearId=SafeInstanceId(bottle);entry.Latched=true;
            }
        }
        LoggerInstance.Msg($"P5-MOUTH native-water-return gear={SafeInstanceId(bottle)} remaining={remaining.ToQuantity(1f):F6} consumed={consumed.ToQuantity(1f):F6} physicallyHeld={hand?.HeldItem==bottle} quantityWrites=False");
    }
}
