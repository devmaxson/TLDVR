using HarmonyLib;
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // A placed vessel and a loose pickup share the same GearItem class.
    // Only the hand that actually pressed can supply this target. Verify
    // both sides of the native placement before letting TLD handle it.
    private static bool IsMountedCookingTarget(GameObject target,GearItem gear)
    {
        if(!target || !gear)return false;
        try {
            var pot=gear.m_CookingPotItem;
            if(!pot || target.GetComponentInParent<GearItem>()!=gear ||
                gear.m_InPlayerInventory || gear.IsDummy() || pot.m_IsBeingInspected ||
                !pot.IsAttachedToGearPlacePoint())return false;
#if !WINTERMUTE
            var point=pot.GetGearPlacePoint();
#else
            var point=pot.m_GearPlacePointAttachedTo;
#endif
            return point && point.GetPlacedGear()==gear && pot.CanOpenCookingInterface();
        }catch(Exception){return false;}
    }

    private bool screenHooksInstalled;
    private CustomCameraPosition monitorView;
    private void InstallScreenBack()
    {
        if(screenHooksInstalled || viewOnly)return;
        screenHooksInstalled=true;
        try {
            _harmony.Patch(AccessTools.Method(typeof(AuroraScreenDisplay),"OnCameraPositionStateChange"),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(MonitorStateChanged)));
            _harmony.Patch(AccessTools.Method(typeof(CustomCameraPosition),"AnyButtonsOrKeysPressed",Type.EmptyTypes),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(MonitorBack)));
        }catch(Exception e){LoggerInstance.Warning("VR monitor input unavailable: "+e.Message);}
    }
    private static void MonitorStateChanged(AuroraScreenDisplay __instance,CustomCameraPosition.State __0)
    {
        var c=Instance;
        if(c==null || c.viewOnly || !__instance)return;
        try {
            var owner=__instance.m_InspectComponent;
            if(__0==CustomCameraPosition.State.Active)c.monitorView=owner;
            else if(c.monitorView==owner)c.monitorView=null;
        }catch(Exception){c.monitorView=null;}
    }
    // Preserve native transition, scroll and exit handling. Never force
    // camera transforms or player control flags on a B press.
    private static void MonitorBack(CustomCameraPosition __instance,ref bool __result)
    {
        var c=Instance;
        if(__result || c==null || c.viewOnly || !c._sessionStarted || !c._sessionFocused ||
            !c.monitorView || c.monitorView!=__instance || c._p5LoadingPresentationActive || c.vrOpen)return;
        try {
            if(__instance.m_State!=CustomCameraPosition.State.Active)return;
            c.SampleMotionControllerInput();
            if(!c._rightControllerTracked || !c._rightSecondaryButton.PressedThisFrame)return;
            __result=true;
            c.SupportNote("monitor: B accepted");
        }catch(Exception){ /* leave the native poll intact */ }
    }
}
