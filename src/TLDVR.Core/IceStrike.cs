using Il2Cpp;
using UnityEngine;
using SceneManager=UnityEngine.SceneManagement.SceneManager;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Sample the blade after the final wrist placement. Only borrow the real
    // tool once a downward stroke has reached an existing frozen hole.
    private sealed class IceSwing {
        public GearItem Gear;
        public Transform Part;
        public Vector3 Edge, Last;
        public float At, Start, Top;
        public bool Armed;
    }
    private readonly IceSwing[] iceSwings={new(),new()};
    private sealed class IceHit(PhysicalHandGrabState hand,GearItem tool,IceFishingHole hole,int scene,int frame){
        public readonly PhysicalHandGrabState Hand=hand;
        public readonly GearItem Tool=tool;
        public readonly IceFishingHole Hole=hole;
        public readonly int Scene=scene, Frame=frame;
        public Transform View;
        public Vector3 EdgeLocal,Curl;
        public int Count,Required;
        public float Minutes, InitialFrozen, InitialGrace;
        public bool Started;
        public float LastHit,SampleAt,Top;
        public Vector3 Previous;
        public bool Ready,Waiting;
        public Panel_GenericProgressBar Clock;
        public IntPtr Handler;
        public bool Owns(Panel_GenericProgressBar bar) =>
            Clock && Clock==bar && Handler!=IntPtr.Zero && bar.m_handler?.Pointer==Handler;
        private uint sound;
        private bool failedSound;
        public void StrikeSound(bool initial=false){
            if(failedSound || !Owns(Clock))return;
            try{
                if(initial){
                    // Take over just the loop started by this tool's native UseTool.
                    sound=Clock.m_AudioID;
                    Clock.m_AudioID=0;
                    if(sound!=0)return;
                }
                StopSound();
                var cue=Tool?.m_IceFishingHoleClearItem?.m_BreakIceAudio;
                if(!string.IsNullOrEmpty(cue))sound=GameAudioManager.PlaySound(cue,GameManager.GetPlayerObject());
            }catch{failedSound=true;}
        }
        public void StopSound(){
            if(sound==0)return;
#if !WINTERMUTE
            try{GameAudioManager.StopPlayingID(ref sound,48);}
#else
            try{AkSoundEngine.StopPlayingID(sound,48);}
#endif
            catch{failedSound=true;}finally{sound=0;}
        }
        public void Close(bool playOut=false){
            if(!playOut)StopSound();
            if(View)UnityEngine.Object.Destroy(View.gameObject);
            View=null;
            if(Waiting && Owns(Clock))Clock.ResumeAcceleratedTimeOfDay();
            Waiting=false;
            Handler=IntPtr.Zero;
        }
    }
    private IceHit iceHit,iceBorrowed,iceTail;
    private float iceCooldown;
    private bool iceStrikeFault,iceStrokeHook;

    // Leave Update and its native cancel, fade, failure and completion paths
    // intact. Only the exact clock opened by this gesture can wait for a hit.
    private static bool AllowIceTick(Panel_GenericProgressBar __instance){
        var vr=Instance;
        var active=vr?.iceBorrowed;
        if(active==null || !active.View)return true;
        try{
            if(!active.Owns(__instance) || active.Required<2)return true;
            bool waiting=active.Count<active.Required &&
                __instance.m_ProgressBarElapsedSeconds >= __instance.m_ProgressBarDurationSeconds*active.Count/active.Required;
            if(waiting!=active.Waiting){
                if(waiting)__instance.PauseAcceleratedTimeOfDay();
                else __instance.ResumeAcceleratedTimeOfDay();
                active.Waiting=waiting;
            }
            return !waiting;
        }catch(Exception e){
            vr.LoggerInstance.Warning("Ice tool returned to normal timing: "+e.Message);
            vr.CancelIceHit();
            return true;
        }
    }

    private static void CaptureCancellingGestureIce(Panel_IceFishingHoleClear __instance,
        bool __0, out IceHit __state)
    {
        __state=null;
        if(__0)return;
        try{
            var owner=Instance?.iceBorrowed;
            if(owner!=null && owner.Started && owner.Hole &&
                owner.Scene==SceneManager.GetActiveScene().handle &&
                __instance.m_IceFishingHole==owner.Hole)__state=owner;
        }catch(Exception e){Instance?.LoggerInstance.Warning("VR ice cancellation snapshot: "+e.Message);}
    }

    private static void RestoreCancelledGestureIce(IceHit __state)
    {
        var owner=__state;
        if(owner==null || !owner.Hole || !owner.Started ||
            owner.Scene!=SceneManager.GetActiveScene().handle)return;
        // TLD deliberately applies partial progress on ordinary cancellation.
        // The extra physical gesture is transactional for the ice surface.
        // Native elapsed time and tool condition still belong to TLD.
        try{
            owner.Hole.SetNormalizedFrozen(owner.InitialFrozen);
            owner.Hole.m_MinutesBeforeFreezingStartsAfterClearing=owner.InitialGrace;
            owner.Started=false;
            Instance.LoggerInstance.Msg("VR ice gesture cancelled: restored "+owner.Hole.NormalizedFrozen);
        }catch(Exception e){Instance.LoggerInstance.Warning("VR ice restoration: "+e.Message);}
    }

    private void TrackIceStroke(IceHit b){
        if(Time.unscaledTime-b.LastHit>.55f || !_sessionFocused || Time.timeScale<=0)b.StopSound();
        if(!b.View || !b.Hole || !b.Owns(b.Clock) || !HoldsWoodChopGrip(b.Hand) ||
           Time.timeScale<=0 || b.Clock.IsPaused())return;
        var point=b.View.TransformPoint(b.EdgeLocal);
        var at=b.Hole.transform.position;
        var now=Time.unscaledTime;
        var prev=b.Previous;var dt=now-b.SampleAt;
        b.Previous=point;b.SampleAt=now;
        if(dt<=0)return;
        if(dt>.125f || (point-prev).sqrMagnitude>.38f*.38f)b.Ready=false;
        if(point.y>=at.y+.17f){b.Ready=true;b.Top=point.y;return;}
        if(!b.Ready || point.y>at.y+.072f)return;
        b.Ready=false;
        if(prev.y<at.y-.04f || now-b.LastHit<.25f || b.Top-point.y<.095f || prev.y-point.y<.48f*dt)return;
        var hit=Vector3.Lerp(prev,point,Mathf.InverseLerp(prev.y,point.y,at.y));
        if(Vector3.ProjectOnPlane(hit-at,Vector3.up).sqrMagnitude>.225f*.225f)return;
        // TLD may still be playing out the final time slice. Sound real contacts,
        // never credit more than the required amount of work.
        if(b.Count<b.Required)b.Count++;
        b.LastHit=now;b.StrikeSound();
        PulseControllerHaptics(b.Hand.Right,.44f,.052f);
    }
    private void CheckIceSwing(){
        if(iceTail!=null && (Time.unscaledTime-iceTail.LastHit>.56f || !_sessionFocused || Time.timeScale<=0)){
            iceTail.StopSound();iceTail=null;
        }
        if(!iceStrokeHook || iceStrikeFault || iceHit!=null)return;
        if(iceBorrowed!=null){TrackIceStroke(iceBorrowed);return;}
        if(Time.unscaledTime<iceCooldown)return;
        SenseIce(_leftPhysicalGrab);
        if(iceHit==null)SenseIce(_rightPhysicalGrab);
    }
    private static void BindIceEdge(IceSwing s,GearItem gear,Transform anchor){
        s.Gear=gear;s.Part=null;s.Armed=false;
        if(!gear || !anchor)return;
        switch(gear.name){
            case "GEAR_Hatchet":case "GEAR_HatchetImprovised":
                var blade=new WoodChopBlade();BindWoodChopBlade(blade,gear);
                s.Part=blade.Mesh;s.Edge=(blade.First+blade.Last)*.5f;break;
            case "GEAR_Knife":case "GEAR_KnifeImprovised":case "GEAR_SurvivalKnife":case "GEAR_CougarClawKnife":
                var knife=new KnifeBlade();BindKnifeBlade(knife,gear);
                s.Part=knife.Mesh;s.Edge=knife.Last;break;
            case "GEAR_Prybar":case "GEAR_Hammer":case "GEAR_Hacksaw":
                // Select the far end of the actual rigid tool, once on pickup.
                float far=0;
                foreach(var f in gear.GetComponentsInChildren<MeshFilter>(false)){
                    if(!f || !f.sharedMesh)continue;
                    var b=f.sharedMesh.bounds;var e=b.extents;
                    var axis=e.x>=e.y && e.x>=e.z?Vector3.right*e.x:e.y>=e.z?Vector3.up*e.y:Vector3.forward*e.z;
                    for(int i=-1;i<=1;i+=2){
                        var p=b.center+i*axis;float d=(f.transform.TransformPoint(p)-anchor.position).sqrMagnitude;
                        if(d>far){far=d;s.Part=f.transform;s.Edge=p;}
                    }
                }
                break;
        }
        s.At=-1;
    }
    private void SenseIce(PhysicalHandGrabState hand){
        var s=iceSwings[hand.Right?1:0];var gear=hand.HeldItem;
        if(!gear || !CanWoodChop(hand)){s.Gear=null;s.Part=null;return;}
        if(s.Gear!=gear)BindIceEdge(s,gear,hand.Right?_rightControllerAnchor:_leftControllerAnchor);
        if(!s.Part)return;
        var point=s.Part.TransformPoint(s.Edge);
        float now=Time.unscaledTime,dt=now-s.At;var prev=s.Last;
        s.Last=point;s.At=now;
        if(dt<=0)return;
        if(dt>.10f || now-s.Start>.48f || point.y>=s.Top || (point-prev).sqrMagnitude>.38f*.38f){
            s.Top=point.y;s.Start=now;s.Armed=true;return;
        }
        if(!s.Armed || s.Top-point.y<.095f || prev.y-point.y<.48f*dt)return;
        if(gear.name=="GEAR_Hacksaw")return;
#if !WINTERMUTE
        var holes=IceFishingHole.s_IceFishingHoles;
#else
        var holes=IceFishingHole.m_IceFishingHoles;
#endif
        if(holes==null)return;
        for(int i=0;i<holes.Count;i++){
            var h=holes[i];
#if !WINTERMUTE
            if(!h || !h.isActiveAndEnabled || h.IsFishingInProgress || h.m_FrozenPercent<=0 || h.m_ActiveTipup)continue;
#else
            if(!h || !h.isActiveAndEnabled || h.IsFishingInProgress() || h.GetNormalizedFrozen()<=0f)continue;
#endif
            var at=h.transform.position;
            if(s.Top<at.y+.17f || prev.y<at.y-.04f || point.y>at.y+.072f)continue;
            var hit=Vector3.Lerp(prev,point,Mathf.InverseLerp(prev.y,point.y,at.y));
            if(Vector3.ProjectOnPlane(hit-at,Vector3.up).sqrMagnitude>.225f*.225f)continue;
            iceHit=new(hand,gear,h,SceneManager.GetActiveScene().handle,Time.frameCount);s.Armed=false;break;
        }
    }
    private void CancelIceHit(){
        iceStrikeFault=true;
        var b=iceBorrowed;iceHit=iceBorrowed=null;b?.Close();
    }
    private Vector3 BorrowCurl(PhysicalHandGrabState hand){
        var v=_motionHandVisuals.Find(x=>x.Right==hand.Right && x.HandObject);
        return v==null ? hand.UtilityGrip?.Channels ?? new Vector3(.56f,.48f,.16f)
            : new Vector3(v.SmoothedGrip,v.SmoothedIndex,v.SmoothedThumb);
    }
    private void CommitIceSwing(){
        if(iceBorrowed==null && iceHit==null)return;
        var pm=GameManager.GetPlayerManagerComponent();
        var panel=InterfaceManager.GetPanel<Panel_IceFishingHoleClear>();
        var current=SceneManager.GetActiveScene().handle;
        if(iceBorrowed is {} b){
            if(b.View && (!panel || !pm || !panel.IsClearingIce() || !b.Owns(b.Clock) ||
                          !b.Tool || !b.Hole || !HoldsWoodChopGrip(b.Hand) || current!=b.Scene)){
#if !WINTERMUTE
                if(b.Hole && current==b.Scene)LoggerInstance.Msg($"VR ice end strikes={b.Count}/{b.Required} frozen={b.Hole.m_FrozenPercent} normalized={b.Hole.NormalizedFrozen} grace={b.Hole.m_MinutesBeforeFreezingStartsAfterClearing}");
#else
            if(b.Hole && current==b.Scene)LoggerInstance.Msg($"VR ice end strikes={b.Count}/{b.Required} normalized={b.Hole.NormalizedFrozen}");
#endif
            bool cancel=current==b.Scene && panel && panel.IsClearingIce() && b.Owns(b.Clock);
#if !WINTERMUTE
                bool tail=!cancel && current==b.Scene && b.Count==b.Required && b.Hole && b.Hole.m_FrozenPercent==0;
#else
            bool tail=!cancel && current==b.Scene && b.Count==b.Required && b.Hole && b.Hole.GetNormalizedFrozen()<=0f;
#endif
                if(tail){iceTail?.StopSound();iceTail=b;}
                b.Close(tail);
                if(cancel && b.Clock.CanUserCancelAction())b.Clock.MarkForCancel();
            }
            if(!pm || !panel || current!=b.Scene || !HoldsWoodChopGrip(b.Hand) || !b.Tool ||
               !b.Tool.m_InPlayerInventory || b.Tool.CurrentHP<=0f || b.Tool.m_CantDropItem ||
               HandOwnsItem(b.Hand) || IsGearOwnedByEitherVrHand(b.Tool)){iceBorrowed=null;return;}
            if(panel.IsEnabled() || panel.IsClearingIce() || pm.IsActionInProgress || IsModalWorldInteractionUiActive() ||
                pm.GetControlMode()!=PlayerControlMode.Normal)return;
            iceBorrowed=null;
            ReturnBorrowedTool(pm,b.Hand,b.Tool);
            return;
        }
        var a=iceHit;iceHit=null;
        if(!pm || !panel || current!=a.Scene || Time.frameCount-a.Frame>1 || !CanWoodChop(a.Hand) ||
           !a.Tool || a.Hand.HeldItem!=a.Tool || !(a.Tool.CurrentHP>0f) || !a.Hole || !a.Hole.isActiveAndEnabled ||
#if !WINTERMUTE
           a.Hole.m_ActiveTipup || a.Hole.IsFishingInProgress || a.Hole.m_FrozenPercent<=0 ||
#else
            a.Hole.IsFishingInProgress() || a.Hole.GetNormalizedFrozen()<=0f ||
#endif
           pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || IsModalWorldInteractionUiActive())return;
        var anchor=a.Hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        iceCooldown=Time.unscaledTime+.55f;
#if !WINTERMUTE
        panel.InitializeFilteredUsableTools();
        var names=panel.m_FilteredUsableTools;
        if(!anchor || names==null || !names.Contains(a.Tool.name))return;
#else
        if(!anchor || panel.m_UsableToolItems==null)return;
        var tools=panel.m_UsableToolItems;
        bool listed=false;
        for(int idx=0;idx<tools.Count;idx++)
        {
            var tool=tools[idx];
            if(tool && tool.name==a.Tool.name){listed=true;break;}
        }
        if(!listed)return;
#endif
        var swing=iceSwings[a.Hand.Right?1:0];
        if(!swing.Part)return;
        var item=a.Tool.transform;
        a.EdgeLocal=item.InverseTransformPoint(swing.Part.TransformPoint(swing.Edge));
        FollowHeldPhysicalItem(a.Hand,anchor);
        a.Curl=BorrowCurl(a.Hand);
        a.View=GearDisplay(a.Tool,null,out _,out _);
        a.View.SetPositionAndRotation(item.position,item.rotation);
        a.View.localScale=item.lossyScale;
        // The small tracking proxy is 55 mm across. Keep the tool in metres.
        a.View.SetParent(anchor,true);
        a.View.gameObject.SetActive(false);
        try{
            if(!a.Tool.m_InPlayerInventory && !CommitHeldItemToInventory(a.Hand,a.Tool,anchor,false))return;
        if(!a.Tool || !a.Tool.m_InPlayerInventory)return;
        iceBorrowed=a;
#if !WINTERMUTE
        a.Hole.PerformInteraction();
#else
            if(!pm.ProcessIceFishingHoleInteraction(a.Hole))return;
#endif
        if(!panel.IsEnabled() || panel.m_IceFishingHole!=a.Hole || panel.IsClearingIce())return;
        // A better-condition duplicate in the pack must not be used by accident.
        var choices=panel.m_AvailableTools;
        for(int i=0;choices!=null && i<choices.Count;i++){
            if(!choices[i] || choices[i].name!=a.Tool.name)continue;
#if !WINTERMUTE
            a.Minutes=a.Hole.NormalizedFrozen*a.Tool.m_IceFishingHoleClearItem.m_NumGameMinutesToClear*
                    (panel.m_IsBuildingHole?panel.m_BuildHoleMultiplier:1f);
#else
            a.Minutes=a.Hole.GetNormalizedFrozen()*a.Tool.m_IceFishingHoleClearItem.m_NumGameMinutesToClear;
#endif
                a.InitialFrozen=a.Hole.NormalizedFrozen;
                a.InitialGrace=a.Hole.m_MinutesBeforeFreezingStartsAfterClearing;
                a.Started=true;
                panel.UseTool(a.Tool);
            if(panel.IsClearingIce()){
                iceHole=a.Hole;
                var clock=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
                if(clock && clock.m_handler!=null && clock.m_ProgressBarDurationSeconds>0f){
                    a.Clock=clock;a.Handler=clock.m_handler.Pointer;
                    a.Count=1;a.LastHit=Time.unscaledTime;a.StrikeSound(true);
                    a.Required=Mathf.Max(2,Mathf.RoundToInt(clock.m_ProgressBarDurationSeconds/.72f));
                    a.View.gameObject.SetActive(true);
                    PulseControllerHaptics(a.Hand.Right,.44f,.052f);
                }
            }
            LoggerInstance.Msg($"VR ice stroke {a.Tool.name} right={a.Hand.Right} native={panel.IsClearingIce()} hits={a.Required}");
            break;
        }
        }finally{if(a.Clock==null)a.Close();}
    }
}
