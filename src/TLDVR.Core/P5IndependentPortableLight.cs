using HarmonyLib;
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private void InstallP5IndependentLightNativeOwner()
    {
        var method=AccessTools.Method(typeof(PlayerAnimation),"FirstPersonHandsEnabled",new[]{typeof(GearItem)});
        if(method==null)throw new MissingMethodException("Installed PlayerAnimation.FirstPersonHandsEnabled(GearItem)");
        _harmony.Patch(method,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5IndependentLightFirstPersonOwner)));
    }
    private static void P5IndependentLightFirstPersonOwner(GearItem __0,ref bool __result)
    {
        var c=Instance;
        if(!__result||c?._sessionStarted!=true||!IsP5IndependentPortableLight(__0)||__0.m_InPlayerInventory)return;
        try{
            bool WorldLamp(PhysicalHandGrabState lampHand,PhysicalHandGrabState gunHand)
                =>lampHand.HeldItem==__0&&lampHand.NativeEquippedItem==null&&lampHand.PhysicalNativeGripPresentation
                    &&gunHand.NativeVisualBound&&gunHand.NativeEquippedItem!=null
                    &&GameManager.GetPlayerManagerComponent()?.m_ItemInHands==gunHand.NativeEquippedItem;
            // Native HUMAN287/52: TurnOffDelayed(120BF50) receives true for
            // this actual world Lantern and starts the other item's flat hands
            // animation. It never arms the native world extinguish timer.
            // Report only this exact world's real presentation ownership. The
            // original Toggle/progress/TurnOffDelayed/Update/TurnOff retain all
            // timing, eligibility, cancellation, fuel, authored light and audio.
            // No synthetic callback, equipped-slot swap, state or effect write.
            if(WorldLamp(c._leftPhysicalGrab,c._rightPhysicalGrab)||WorldLamp(c._rightPhysicalGrab,c._leftPhysicalGrab))__result=false;
        }catch{/* Unknown ownership leaves the original native query unchanged. */}
    }
    private static bool IsP5IndependentPortableLight(GearItem gear)
        =>TryGetLiveGearItem(gear,out var live)&&(live.m_KeroseneLampItem!=null||live.m_FlashlightItem!=null);
    private bool TryP5YieldNativePortableLight(PhysicalHandGrabState utility,PhysicalHandGrabState gunHand)
    {
        var gear=utility?.NativeEquippedItem;
        var pm=GameManager.GetPlayerManagerComponent();
        var anchor=utility?.Right==true?_rightControllerAnchor:_leftControllerAnchor;
        if(utility==null||gunHand==null||utility==gunHand||gunHand.NativeEquippedItem!=null
            ||(gunHand.HeldItem!=null&&gunHand.HeldItem.m_GunItem==null)||anchor==null
            ||!IsP5IndependentPortableLight(gear)||!utility.NativeVisualBound||utility.NativeReleasePending
            ||!(utility.Right?_rightGripButton:_leftGripButton).Held
            ||!(utility.Right?_rightControllerTracked:_leftControllerTracked)
            ||pm?.m_ItemInHands!=gear||pm.GetControlMode()!=PlayerControlMode.Normal||pm.IsActionInProgress
            ||_menuWasOpen||_inspectModeActive||_calibrationHand!=null)return false;
        // Use the already qualified native Drop/light handoff and immediately
        // take its exact returned Gear into existing P3 physical ownership.
        // No clone, inventory counter write, fake native equipped slot or
        // intervening physics frame. Native lamp fuel/on/FX/audio is preserved
        // by that same normal release path before it returns the real Gear.
        var originalId=SafeInstanceId(gear);
        var dropped=ReleaseNativeEquippedGrabCore(utility,applyVelocity:false);
        if(!TryGetLiveGearItem(dropped,out dropped)||dropped.m_InPlayerInventory||pm.m_ItemInHands!=null)return false;
        BeginPhysicalGrab(utility,anchor,dropped,suppressItemInfoPresentation:true);
        if(utility.HeldItem!=dropped)return false;
        utility.PhysicalNativeGripPresentation=true;utility.GripIntentUntil=0;
        LoggerInstance.Msg($"P5-DUAL-UTILITY native-to-physical handRight={utility.Right} original={originalId} returned={SafeInstanceId(dropped)} gunHandRight={gunHand.Right} realNativeDrop=True inventoryWrites=False");
        return true;
    }
}
