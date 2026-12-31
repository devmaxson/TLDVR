using Il2Cpp;
using HarmonyLib;
using Il2CppTLD.UI;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool journalObserverInstalled;
    private void InstallJournalPresentation()
    {
        if(journalObserverInstalled)return;
        journalObserverInstalled=true;
        try {
            _harmony.Patch(AccessTools.Method(typeof(Panel_Log),nameof(Panel_Log.Enable),new[]{typeof(bool)}),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(JournalVisibilityChanging)));
        } catch(Exception e){LoggerInstance.Warning("Journal handover unavailable: "+e.GetType().Name);}
#if !WINTERMUTE
        if(inspectJournalFrames){
            try{
                _harmony.Patch(AccessTools.Method(typeof(MiniTopNavButton),nameof(MiniTopNavButton.OnButtonClick),Type.EmptyTypes),
                    prefix:new HarmonyMethod(typeof(CoreMod),nameof(TraceTabStart)){priority=HarmonyLib.Priority.First},
                    postfix:new HarmonyMethod(typeof(CoreMod),nameof(TraceTabEnd)));
            }catch(Exception e){LoggerInstance.Warning("Optional tab trace unavailable: "+e.GetType().Name);}
        }
        if(viewOnly)return;
        try {
            _harmony.Patch(AccessTools.Method(typeof(MiniTopNavButton),nameof(MiniTopNavButton.OnButtonClick),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(QueueMapJournalClick)));
        } catch(Exception e){LoggerInstance.Warning("Journal pointer handover unavailable: "+e.GetType().Name);}
#else
        if(viewOnly)return;
#endif
        try {
            _harmony.Patch(AccessTools.Method(typeof(UIWidget),nameof(UIWidget.CheckLayer),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(MatchMenuWidgetLayer)));
        } catch(Exception e){LoggerInstance.Warning("Menu layer handover unavailable: "+e.GetType().Name);}
    }

#if !WINTERMUTE
    // The top strip is shared by several panels. Record the actual route even
    // if the native handler never returns. A deferred click is a separate step.
    private int tabTraceCount;
    private static void TraceTabStart(MiniTopNavButton __instance,out int __state)
    {
        __state=0;
        var c=Instance;
        if(c==null || !c.inspectJournalFrames || c.tabTraceCount>=24 || !c._sessionStarted ||
           !c._sessionFocused || c._titleActive || c._p5LoadingPresentationActive || c.afterLife)return;
        try{
            if(!__instance || __instance.m_IsCurrentView || !__instance.gameObject.activeInHierarchy)return;
            var source=__instance.m_PanelOwner;
            var target=__instance.m_TargetPanel?.Panel;
            if(!source || !target)return;
            __state=++c.tabTraceCount;
            c.FrameNote($"journal tab={__state} start frame={Time.frameCount} source={source.name} target={target.name} release={c.checkingRelease} classic={c.viewOnly} xr={JournalSubmission.Summary}");
            c.WatchJournal(true);
        }catch{ /* Diagnostics must never delay or veto navigation. */ }
    }

    private static void TraceTabEnd(int __state,bool __runOriginal)
    {
        if(__state==0)return;
        try{
            Instance?.FrameNote($"journal tab={__state} return frame={Time.frameCount} native={__runOriginal} xr={JournalSubmission.Summary}");
        }catch{ }
    }

#endif
    // Dynamic journal rows are instantiated after the initial hierarchy pass.
    // Let NGUI finish its own check against the actual owner without a scan.
    private static void MatchMenuWidgetLayer(UIWidget __instance)
    {
        var c=Instance;
        if(c==null || !c._sessionStarted || c.viewOnly || c._titleActive || !c._desktopUiCamera)return;
        try {
            var panel=__instance.panel;
            if(panel && panel.gameObject.layer==MenuCaptureLayer && __instance.gameObject.layer!=MenuCaptureLayer &&
               panel.transform.IsChildOf(c._desktopUiCamera.transform))
                __instance.gameObject.layer=MenuCaptureLayer;
        }catch { /* NGUI still runs its own layer check. */ }
    }

    private void RememberJournalWorld()
    {
        if(!_worldCamera){mapWorldId=0;return;}
        int id=_worldCamera.GetInstanceID();
        if(id!=mapWorldId)mapWorldId=0;
        if(_worldCamera.cullingMask==0 || _worldCamera.clearFlags==CameraClearFlags.Nothing)return;
        mapWorldId=id;
        mapWorldLayers=_worldCamera.cullingMask;
        mapWorldClear=_worldCamera.clearFlags;
    }

    private int journalGuardThrough=-1;
    private bool JournalOwnsWorld() => Time.frameCount<=journalGuardThrough && !afterLife && !viewOnly &&
        _worldCamera && mapWorldId!=0 && _worldCamera.GetInstanceID()==mapWorldId;

    private static void JournalVisibilityChanging(bool __0)
    {
        var c=Instance;
        if(c==null || !c._sessionStarted || !c._sessionFocused || c._titleActive ||
           c.afterLife || c._p5LoadingPresentationActive || !c._xrWorldCamera)return;
        c.JournalFocus(__0);
        c.WatchJournal(__0);
        c._nextCaptureCheck=0f;
        try {
            // Cover *both* routes and a quick Back before the next panel poll.
            // Save the live source before Enable can suppress its world mask.
            if(__0) c.RememberJournalWorld();
            else if(!c.mapSurfaceActive && Time.frameCount>c.journalGuardThrough)return;
            c._nextMenuStateCheckAt=0f;
            c.journalGuardThrough=Time.frameCount+8;
            c.mapReturnThrough=c.journalGuardThrough;
            c.SupportNote(__0?"journal entry":"journal exit");
        }catch { /* Never block the native panel callback. */ }
    }

#if !WINTERMUTE
    // A real release may arrive from the map's button while NGUI is still
    // processing that map. Move the transition outside of ProcessTouch.
    // The verified left-grip bridge already calls its buttons outside it.
    private MiniTopNavButton pendingMapClick;
    private int mapClickFrame;
    private static bool QueueMapJournalClick(MiniTopNavButton __instance)
    {
        var c=Instance;
        if(c==null || !c.checkingRelease || c.viewOnly || !c._sessionStarted || !c._sessionFocused ||
           c._titleActive || c._p5LoadingPresentationActive || c.afterLife || c._journalPending)return true;
        try {
            if(!__instance || !__instance.gameObject.activeInHierarchy || __instance.m_IsCurrentView ||
               !__instance.m_TargetPanel?.Panel?.TryCast<Panel_Log>() ||
               __instance.m_PanelOwner?.TryCast<Panel_Map>() is not {} map || !map ||
               !map.IsEnabled() || map!=InterfaceManager.GetPanel<Panel_Map>() ||
               !map.m_MiniTopNav || !__instance.CanShow())return true;
            c.pendingMapClick=__instance;
            c.mapClickFrame=Time.frameCount;
            return false;
        }catch{return true;}
    }

    private void DrainMapClick()
    {
        if(Time.frameCount==mapClickFrame)return;
        var button=pendingMapClick;
        pendingMapClick=null;
        if(!button || Time.frameCount-mapClickFrame>5 || !_sessionFocused || !_sessionStarted ||
           _p5LoadingPresentationActive || _titleActive || afterLife || _journalPending || _controllerMenuMouseDown)return;
        try {
            var map=InterfaceManager.GetPanel<Panel_Map>();
            if(!map || !map.IsEnabled() || map!=button.m_PanelOwner || !map.m_MiniTopNav ||
               !button.gameObject.activeInHierarchy || !button.CanShow() ||
               !button.m_TargetPanel?.Panel?.TryCast<Panel_Log>())return;
            SupportNote("journal: released map button");
            if(!BeginJournalTransition(button,map.m_MiniTopNav))button.OnButtonClick();
        }catch{_journalPending=false;_journalOwner=null;SupportNote("journal: map selection expired");}
    }

    // Do not open the journal inside the map teardown. Use the same
    // neutral inventory tab as normal next-tab navigation. Only commit
    // after a subsequent XR render and a fresh native input context.
    private bool _journalPending;
    private int _journalFromFrame, _journalTransitions;
    private Panel_Inventory _journalOwner;
    private bool BeginJournalTransition(MiniTopNavButton destination,MiniTopNav menu)
    {
        if(viewOnly || !_sessionFocused || !_sessionStarted || _titleActive || afterLife ||
           !destination.m_TargetPanel?.Panel?.TryCast<Panel_Log>())return false;
        var list=menu.m_ActiveElements;
        for(int i=0;i<list.Count;++i)
        {
            var button=list[i];
            if(!button || !button.gameObject.activeInHierarchy ||
               !button.m_TargetPanel?.Panel?.TryCast<Panel_Inventory>() || !button.CanShow())continue;
            _journalOwner=InterfaceManager.GetPanel<Panel_Inventory>();
            if(!_journalOwner)return false;
            _journalFromFrame=Time.frameCount;
            _journalPending=true;
            button.OnButtonClick();
            return true;
        }
        return false;
    }

    private void CompleteJournalTransition()
    {
        int age=Time.frameCount-_journalFromFrame;
        if(age<1)return;
        if(age>8 || !_sessionFocused || !_sessionStarted || _titleActive || afterLife ||
           !_journalOwner || !_journalOwner.IsEnabled() || _journalOwner!=InterfaceManager.GetPanel<Panel_Inventory>())
        { _journalPending=false;return; }
        if(!InputManager.HasContext(_journalOwner) || _p0BeforeRenderFrame<_journalFromFrame ||
           InterfaceManager.GetPanel<Panel_Map>()?.IsEnabled()==true)return;
        var nav=_journalOwner.m_MiniTopNav;
        if(!nav || !nav.gameObject.activeInHierarchy)return;
        var list=nav.m_ActiveElements;
        for(int i=0;list!=null && i<list.Count;++i){
            var button=list[i];
            if(!button || !button.gameObject.activeInHierarchy ||
                !button.m_TargetPanel?.Panel?.TryCast<Panel_Log>() || !button.CanShow())continue;
            _journalPending=false;
            _journalOwner=null;
            button.OnButtonClick();
            _journalTransitions++;
            mapReturnThrough=Time.frameCount+5;
            return;
        }
    }
#endif
}
