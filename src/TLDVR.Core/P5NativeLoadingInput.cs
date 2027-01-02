using HarmonyLib;
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private static Panel_Loading _p5NativeLoadingPoll;
    private int _p5LoadingInputFrame=-1,_p5LoadingInputEdges;
    private void InstallP5NativeLoadingInput()
    {
        _harmony.Patch(AccessTools.Method(typeof(Panel_Loading),"Update"),
            prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeLoadingEnter)),
            finalizer:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeLoadingExit)));
        _harmony.Patch(AccessTools.Method(typeof(InputManager),"AnyButtonsOrKeysPressed"),
            postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeLoadingAnyKey)));
#if !STORY
        try{InstallTrailGuide();}catch(Exception ex){LoggerInstance.Warning("Optional survival guide unavailable: "+ex.Message);}
#endif
    }
    private static void P5NativeLoadingEnter(Panel_Loading __instance,out Panel_Loading __state)
    {
        __state=_p5NativeLoadingPoll;_p5NativeLoadingPoll=__instance;
        if(Instance!=null)Instance._p5LoadingPanel=__instance;
    }
    private static Exception P5NativeLoadingExit(Exception __exception,Panel_Loading __state)
    {_p5NativeLoadingPoll=__state;return __exception;}
    private static void P5NativeLoadingAnyKey(ref bool __result)
    {
        var c=Instance;var panel=_p5NativeLoadingPoll;
        if(c==null||panel==null||!c._sessionStarted||!c._sessionFocused
            ||!panel.gameObject.activeInHierarchy||!panel.m_HoldScreenAfterLoad||panel.m_ContinueToGame
            ||panel.HasPendingSceneLoads||panel.m_ContinueLabel?.gameObject.activeInHierarchy!=true
            ||c._p5LoadingInputFrame==Time.frameCount)return;
        // While the invitation is visible only its selection can acknowledge
        // this loading poll. An unrelated button edge must not skip the guide.
        bool choosing=c.guideOwner==panel && c.guideOpening && c.guideRoot && c.guideRoot.activeInHierarchy;
        if(choosing || c.PractisingAtQuote)__result=false;
        if(__result)return;
        // Installed Panel_Loading.Update polls native Rewired AnyButtons only.
        // Supply an actual fresh XR selection edge at that exact poll; retain
        // native loading/quote conditions and its own Continue/fade/cleanup.
        c.SampleMotionControllerInput();
        bool right=c._rightControllerTracked&&c._rightTriggerPressedThisFrame;
        bool left=c._leftControllerTracked&&c._leftTriggerPressedThisFrame;
        if(choosing){
            if(c.guideSkip){
                __result=true;c._p5LoadingInputFrame=Time.frameCount;c._p5LoadingInputEdges++;
                c.LoggerInstance.Msg("Survival invitation declined through native loading input");
            }
            return;
        }
        if(c.guideContinue && c.PractisingAtQuote){
            c.guideContinue=false;
            __result=true;c._p5LoadingInputFrame=Time.frameCount;c._p5LoadingInputEdges++;
            c.LoggerInstance.Msg("Survival invitation acknowledged through native loading input");
            return;
        }
        if(c.PractisingAtQuote)return;
        if(!right&&!left)return;
        __result=true;c._p5LoadingInputFrame=Time.frameCount;c._p5LoadingInputEdges++;
        // The selection belongs to the native loading screen. Preserve Held
        // until real release, but do not reuse this edge to fire/interact.
        if(right)c._rightTriggerPressedThisFrame=false;
        if(left)c._leftTriggerPressedThisFrame=false;
        c.PulseControllerHaptics(right,.12f,.025f);
        c.LoggerInstance.Msg($"P5-NEWGAME native-loading-XR-select frame={Time.frameCount} right={right} left={left} nativeOriginalAnyButtons=False pendingScenes=False readyLabel=True nativeGameplayFlagsWritten=False");
    }
}
