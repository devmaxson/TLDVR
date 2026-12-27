using Il2Cpp;
using HarmonyLib;
using Il2CppTLD.UI;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private void InstallJournalPresentation()
    {
        try {
            _harmony.Patch(AccessTools.Method(typeof(Panel_Log),nameof(Panel_Log.Enable),new[]{typeof(bool)}),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(JournalVisibilityChanging)));
        } catch(Exception e){LoggerInstance.Warning("Journal handover unavailable: "+e.GetType().Name);}
        try {
            _harmony.Patch(AccessTools.Method(typeof(UIWidget),nameof(UIWidget.CheckLayer),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(MatchMenuWidgetLayer)));
        } catch(Exception e){LoggerInstance.Warning("Menu layer handover unavailable: "+e.GetType().Name);}
    }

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
           c.afterLife || c.viewOnly || c._p5LoadingPresentationActive || !c._xrWorldCamera)return;
        try {
            // Cover *both* routes and a quick Back before the next panel poll.
            // Save the live source before Enable can suppress its world mask.
            if(__0) c.RememberJournalWorld();
            else if(!c.mapSurfaceActive && Time.frameCount>c.journalGuardThrough)return;
            c._nextMenuStateCheckAt=0f;
            c._nextCaptureCheck=0f;
            c.journalGuardThrough=Time.frameCount+8;
            c.mapReturnThrough=c.journalGuardThrough;
            c.SupportNote(__0?"journal entry":"journal exit");
        }catch { /* Never block the native panel callback. */ }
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
}
