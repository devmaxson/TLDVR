using Il2Cpp;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One world release remains one item. Watch its real flight only briefly.
    private sealed class FuelFlight {
        public GearItem Item;
        public float Until;
        public Vector3 From;
    }
    private readonly FuelFlight[] flights={new(),new()};
    private Il2CppReferenceArray<Collider> hearthHits;
    private FireplaceInteraction torchSource;
    private PhysicalHandGrabState pulling,litOwner;
    private float pullUntil,equipUntil;
    private Vector3 pullFrom;
    private GameObject firePickerSource;
    private Vector3 panelAt,panelSize,fireMenuAt;
    private Quaternion panelFacing,fireMenuFacing;
    private float fireWidth;
    private bool anchoredFire,wasBacking;
    private Transform firePage;
    private void PrepareFirePage(bool open,bool refresh){
        if(!open || anchoredFire){firePage=null;return;}
        if(!refresh)return;
        var active=_vrMenuPanels.FirstOrDefault(x=>x.Panel && x.IsOpen &&
            (x.Panel.name is "Panel_FeedFire" or "Panel_FireStart" or "Panel_CookWater" or "Panel_Cooking"))?.Panel;
        if(active!=firePage && active)SetLayerRecursively(active,MenuCaptureLayer);
        firePage=active;
    }

    private static bool KeepFireView(){
        var vr=Instance;
        return vr==null || !vr._sessionStarted || !vr._xrWorldCamera || vr._titleActive;
    }

    private bool vrFireSelection,vrEmberFallbackFault;
    private float vrFireSelectionUntil;
    private bool FireViewActive {
        get {
            if(!_sessionStarted || viewOnly || _titleActive)return false;
            if(Time.unscaledTime<vrFireSelectionUntil)return true;
            if(!_menuWasOpen && !IsGameObjectActive(_menuQuad))return false;
            // Presentation caches may outlive a closed native panel. Never
            // make a cached Transform or nested hook state own player yaw.
            try{
                var picker=InterfaceManager.GetPanel<Panel_ActionPicker>();
                var feed=InterfaceManager.GetPanel<Panel_FeedFire>();
                var start=InterfaceManager.GetPanel<Panel_FireStart>();
                return (picker && picker.IsEnabled() && picker.m_FireplaceInteractedWith) ||
                    (feed && feed.IsEnabled()) || (start && start.IsEnabled());
            }catch{return false;}
        }
    }
    private static bool KeepVrFireCamera() => Instance==null || !Instance.FireViewActive;
    private Transform fireYawParent;
    private vp_FPSCamera fireYawCamera,fireLastNormalCamera;
    private bool firePreviouslyLocked,fireLastNormalLocked;
    private float fireLastUnlockedAt=-100f;
    private float fireParentHeading,fireYaw,fireTargetYaw,fireCurrentYaw;
    private void CaptureFireHeading(){
        // Campfires use a detached pan-camera route as well as native look-at.
        // Capture the player-owned tracking base before either native path runs.
        var fps=GameManager.GetVpFPSCamera();
        if(!fps || !fps.transform.parent)return;
        if(fireYawCamera==fps && fireYawParent && FireViewActive)return;
        fireYawCamera=fps;fireYawParent=fps.transform.parent;
        firePreviouslyLocked=fireLastNormalCamera==fps
            ? fireLastNormalLocked && Time.unscaledTime-fireLastUnlockedAt>5f
            : fps.IsRotationLimitLocked();
        fireParentHeading=fireYawParent.eulerAngles.y;
        fireYaw=fps.m_Yaw;fireTargetYaw=fps.m_TargetYaw;fireCurrentYaw=fps.m_CurrentYaw;
    }
    private static void BeforeNativeFeedPopup(){
        var c=Instance;
        if(c==null || !c._sessionStarted || c.viewOnly || c._titleActive)return;
        try{c.CaptureFireHeading();c.vrFireSelectionUntil=Time.unscaledTime+1.5f;}catch{}
    }
    private void HoldFireHeading(vp_FPSCamera fps,ref float outputYaw){
        try{
        if(!fps || fps!=fireYawCamera){
            fireYawParent=null;fireYawCamera=null;
        }
        if(!FireViewActive || !fireYawCamera){
            var pm=GameManager.GetPlayerManagerComponent();
            bool normal=pm && pm.GetControlMode()==PlayerControlMode.Normal &&
                !_menuWasOpen && !IsGameObjectActive(_menuQuad) && !_inspectModeActive &&
                !HasEncounterControl && !AtVrRadio && !MealInWorld && !WorkingInWorld;
            if(normal && fps){
                // Native feed UI may leave a camera limit behind after its
                // pan closes. Restore only a lock acquired during this fire
                // context, and only after returning to ordinary gameplay.
                if(fireYawCamera==fps){
                    if(fps.m_PanViewCamera?.IsDetached()==true)return;
                    if(!firePreviouslyLocked && fps.IsRotationLimitLocked()){
                        fps.UnlockRotationLimit();
                        LoggerInstance.Msg("VR fire view released native rotation lock");
                    }
                    fireYawParent=null;fireYawCamera=null;
                    vrFireSelection=false;vrFireSelectionUntil=0;
                }
                if(fireLastNormalCamera!=fps)fireLastUnlockedAt=-100f;
                fireLastNormalCamera=fps;fireLastNormalLocked=fps.IsRotationLimitLocked();
                if(!fireLastNormalLocked)fireLastUnlockedAt=Time.unscaledTime;
            }
            return;
        }
            if(fireYawParent && fps.transform.parent==fireYawParent){
                var rotation=fireYawParent.eulerAngles;
                if(Mathf.Abs(Mathf.DeltaAngle(rotation.y,fireParentHeading))>.05f)
                    fireYawParent.rotation=Quaternion.Euler(rotation.x,fireParentHeading,rotation.z);
                fps.m_Yaw=fireYaw;
                fps.m_TargetYaw=fireTargetYaw;
                fps.m_CurrentYaw=fireCurrentYaw;
            }
            outputYaw=fireParentHeading;
            _vrComfortStableBaseYaw=fireParentHeading;
        }catch{fireYawParent=null;fireYawCamera=null;}
    }
    private Transform fireLegend;
    private readonly List<P5HudWidgetLease> fireLegendWidgets=new();
    private void KeepFirePickerLegend(Panel_ActionPicker picker)
    {
        var owner=picker?.m_ButtonLegendContainer?.m_ButtonLegendParent?.transform;
        if(owner!=fireLegend){
            foreach(var lease in fireLegendWidgets)if(lease.Widget)lease.Widget.enabled=lease.Enabled;
            fireLegendWidgets.Clear();fireLegend=owner;
            if(owner)foreach(var widget in owner.GetComponentsInChildren<UIWidget>(true))
                if(widget)fireLegendWidgets.Add(new P5HudWidgetLease{Widget=widget,Enabled=widget.enabled});
        }
        foreach(var lease in fireLegendWidgets)if(lease.Widget)lease.Widget.enabled=false;
    }
    private static void BeginVrFirePickerSelection(Panel_ActionPicker __instance,int __0,out bool __state)
    {
        var c=Instance;__state=c?.vrFireSelection??false;
        try{
            if(c==null || !c._sessionStarted || c.viewOnly || !__instance.m_FireplaceInteractedWith)return;
            var entries=__instance.m_ActionPickerItemDataList;
            if(entries==null || __0<0 || __0>=entries.Count)return;
            string key=entries[__0].m_LocID;
            if(key==Panel_ActionPicker.LOCID_FEEDFIRE || key==Panel_ActionPicker.LOCID_STARTFIRE){
                c.CaptureFireHeading();
                c.vrFireSelection=true;
                c.vrFireSelectionUntil=Time.unscaledTime+1.5f;
            }
        }catch{} // Native selection remains available during scene teardown.
    }
    private static void BeginVrFeedFire(FireplaceInteraction __instance,ref float __0,out bool __state)
    {
        var c=Instance;__state=c?.vrFireSelection??false;
        try{
            if(c==null || !c._sessionStarted || c.viewOnly || c._titleActive || !__instance.Fire)return;
            c.CaptureFireHeading();
            c.vrFireSelection=true;
            c.vrFireSelectionUntil=Time.unscaledTime+1.5f;
            __0=0f;
        }catch{}
    }
    private static void EnsureVrEmberFeedMenu(FireplaceInteraction __instance,Il2CppSystem.Action __1)
    {
        var c=Instance;
        if(c==null || !c.vrFireSelection || c.vrEmberFallbackFault)return;
        try{
            if(!__instance.Fire ||
               !__instance.Fire.StartedByPlayer() || !__instance.Fire.CanFeedFire() || __instance.Fire.FireShouldBlowOutFromWind())return;
            var feed=InterfaceManager.GetPanel<Panel_FeedFire>();
            if(!feed || feed.IsEnabled() || feed.m_EnablePending || feed.m_ResearchItemToBurn)return;
            feed.SetFireplaceInteraction(__instance);
            feed.m_OnDoneFeedingFire=__1;
            feed.Enable(true);
        }catch(Exception e){
            c.vrEmberFallbackFault=true;
            c.LoggerInstance.Warning("Optional VR feed fallback unavailable: "+e.Message);
        }
    }
    private static Exception EndVrFireSelection(bool __state,Exception __exception)
    {
        if(Instance!=null){
            try{
                if(Instance.vrFireSelection && GameManager.GetPlayerManagerComponent() is { } manager &&
                   manager.m_IsLookAtTargetForTimeActive)manager.StopLookAtTarget();
            }catch{}
            Instance.vrFireSelection=__state;
        }
        return __exception;
    }

    private Vector3 backingAt,backingSize;
    private Color backingTint;
    private int layoutAfter;
    private Rect rowArea;
    private void FireContrast(Panel_ActionPicker picker){
        if(!_menuBackdrop)return;
        if(Time.frameCount<=layoutAfter){
            var box=new Rect(-.222f,-.084f,.444f,.168f);
            var bg=picker.m_SpriteBG;
            if(bg && _desktopUiCamera){
                var corners=bg.worldCorners;
                var a=_desktopUiCamera.WorldToViewportPoint(corners[0]);
                var b=_desktopUiCamera.WorldToViewportPoint(corners[2]);
                float width=Mathf.Abs(b.x-a.x),height=Mathf.Abs(b.y-a.y);
                if(width>.065f && width<.82f && height>.035f && height<.45f){
                    float w=Mathf.Clamp(width+.024f,.207f,.82f),h=Mathf.Clamp(height+.027f,.134f,.32f);
                    box=new Rect((b.x+a.x-w-1)*.5f,(b.y+a.y-h-1)*.5f,w,h);
                }
            }
            rowArea=box;
        }
        // TLD already supplies the picker artwork, separators and glow.
        if(_menuBackdropMaterial){
            // Contrast only behind the actual row, preserving transparent borders.
            var tr=_menuBackdrop.transform;
            tr.localPosition=new Vector3(rowArea.center.x,rowArea.center.y,.004f);
            tr.localScale=new Vector3(rowArea.width,rowArea.height,1);
            _menuBackdropMaterial.color=new Color(.01f,.014f,.02f,.82f);
            _menuBackdrop.SetActive(true);
        }
    }

    private void ResetFirePicker(){
        KeepFirePickerLegend(null);
        if(!anchoredFire)return;
        anchoredFire=false;firePickerSource=null;
        if(_menuQuad){
            var q=_menuQuad.transform;
            q.SetPositionAndRotation(panelAt,panelFacing);q.localScale=panelSize;
        }
        if(_menuBackdrop){
            _menuBackdrop.transform.localPosition=backingAt;
            _menuBackdrop.transform.localScale=backingSize;
            if(_menuBackdropMaterial)_menuBackdropMaterial.color=backingTint;
            _menuBackdrop.SetActive(wasBacking);
        }
    }

    private void PresentFirePicker(bool open,bool refresh){
        if(!_menuQuad || !_xrWorldCamera)return;
        var q=_menuQuad.transform;
        var chooser=open ? InterfaceManager.GetPanel<Panel_ActionPicker>():null;
        var obj=chooser && chooser.IsEnabled()?chooser.GetObjectInteractedWith():null;
        if(!obj || (!chooser.m_FireplaceInteractedWith && !chooser.m_CookingSlotInteractedWith &&
            !obj.GetComponentInParent<CookingPotItem>())){
            ResetFirePicker();
            return;
        }
        KeepFirePickerLegend(chooser);
        if(!anchoredFire || obj!=firePickerSource){
            if(chooser.m_FireplaceInteractedWith)CaptureFireHeading();
            var eye=_xrWorldCamera.transform.position;
            var at=obj.transform.position;
            if(chooser.m_CookingSlotInteractedWith)at=chooser.m_CookingSlotInteractedWith.transform.position;
            else if(chooser.m_FireplaceInteractedWith?.Fire)at=chooser.m_FireplaceInteractedWith.Fire.transform.position;
            var toward=Vector3.ProjectOnPlane(eye-at,Vector3.up).normalized;
            var p=at+Vector3.up*.29f+toward*.115f;
            var hearth=chooser.m_FireplaceInteractedWith;
            if(!chooser.m_CookingSlotInteractedWith && hearth && hearth.Fire && !obj.GetComponentInParent<CookingPotItem>()){
                if(hearth.Fire.m_Campfire){
                // Keep at least 40 cm horizontal space between player and buttons
                // where possible, including a seated player leaning over the ring.
                float horizontal=Vector3.ProjectOnPlane(eye-at,Vector3.up).magnitude;
                float inward=Mathf.Clamp(horizontal-.335f,.215f,.455f);
                p=at+toward*inward+Vector3.up*.26f;
            }
                else if(FireDoor(hearth) is {Pivot: not null} g){
                    var top=hearth.m_CookingSlots?.FirstOrDefault(s=>s && s.m_GearPlacePoint);
                    float d=top ? top.transform.position.y-g.Centre.y : .44f;
                    p=g.Centre+Vector3.up*Mathf.Clamp(d*.68f,.12f,.35f)+toward*.065f;
                }
            }
            if((p-eye).sqrMagnitude<.25f)p=eye+(p-eye).normalized*.50f;
            if(!anchoredFire){
                panelAt=q.position;panelFacing=q.rotation;panelSize=q.localScale;
                wasBacking=_menuBackdrop && _menuBackdrop.activeSelf;
                if(_menuBackdrop){
                    backingAt=_menuBackdrop.transform.localPosition;
                    backingSize=_menuBackdrop.transform.localScale;
                    if(_menuBackdropMaterial)backingTint=_menuBackdropMaterial.color;
                }
            }
            layoutAfter=Time.frameCount+5;
            fireWidth=Mathf.Clamp((p-eye).magnitude*1.58f,.78f,2.52f);
            fireMenuFacing=Quaternion.LookRotation(p-eye,Vector3.up);
            fireMenuAt=p;firePickerSource=obj;anchoredFire=true;
        }

        q.localScale=panelSize*(fireWidth/Mathf.Max(.01f,panelSize.x));
        if(refresh)layoutAfter=Time.frameCount+1;
        FireContrast(chooser);
        // Keep the selectable row on the anchor, including off-centre native layouts.
        var offset=Vector3.Scale(q.localScale,new Vector3(rowArea.center.x,rowArea.center.y,0));
        q.SetPositionAndRotation(fireMenuAt-fireMenuFacing*offset,fireMenuFacing);
    }

    private int NearHearth(Vector3 p,float radius){
        hearthHits??=new(48);
        return Physics.OverlapSphereNonAlloc(p,radius,hearthHits,~(1<<MotionHandsLayer),QueryTriggerInteraction.Collide);
    }

    // A stove uses its own ObjectAnim, sounds and pending close flag.
    // Store the aperture in the stationary frame, never follow the swinging leaf.
    private sealed class Grate {
        public WoodStove Stove;
        public Collider Door;
        public Transform Pivot;
        public Vector3 Centre,Normal,Side;
        public float HalfWidth,HalfHeight,Depth;
        public bool Clear=>Stove && Door && Pivot && Stove.m_Open && !Stove.m_ClosePending &&
            Stove.m_ObjectAnim && !Stove.m_ObjectAnim.IsAnimating();
        public bool Inside(Vector3 p){
            var v=p-Centre;
            float depth=Vector3.Dot(v,Normal);
            return Clear && depth>=-.035f && depth<Depth && Mathf.Abs(v.y)<HalfHeight &&
                Mathf.Abs(Vector3.Dot(v,Side))<HalfWidth;
        }
    }
    private Grate grate,heldGrate;
    private PhysicalHandGrabState grateHand;
    private Vector3 grateGrabPoint,gratePull;
    private bool grateWasOpen,grateTripped;
    private Quaternion grateStart,grateEnd;
    private Transform drivenLeaf;
    private float grateFraction;
    private Grate settlingGrate;
    private Transform settlingLeaf;
    private Quaternion settlingTarget,settlingNativeStart;
    private bool settleCommit,settleWasOpen;
    private int grateSettleFrame=-1;

    private static bool ResolveGrateEndpoint(Grate g,bool open,out Transform leaf,out Quaternion endpoint)
    {
        leaf=null;endpoint=Quaternion.identity;
        var events=g.Stove.m_ObjectAnim.m_Events;
        if(events==null)return false;
        foreach(var tween in events){
            if(!tween || string.IsNullOrEmpty(tween.tweenName)
                || !tween.tweenName.Equals(open?"close":"open",StringComparison.OrdinalIgnoreCase))continue;
            var target=tween.transform;
            if(target!=g.Pivot && target!=g.Door.transform)continue;
            var values=tween.Values;
            if(values==null)continue;
            Quaternion rotation;
            if(tween.type.ToString()=="RotateBy" && tween.keys?.Any(k=>k=="amount")==true && tween.vector3s?.Length==1){
                // Native Potbelly Stove Hinge: +/-0.097 revolutions, local.
                rotation=target.localRotation*Quaternion.Euler(tween.vector3s[0]*360f);
            }else if(tween.type.ToString()=="RotateTo" && values.TryGetValue("rotation",out var value) && value!=null){
                rotation=Quaternion.Euler(value.Unbox<Vector3>());
                bool local=values.TryGetValue("islocal",out var flag) && flag!=null && flag.Unbox<bool>();
                if(!local && target.parent)rotation=Quaternion.Inverse(target.parent.rotation)*rotation;
            }else continue;
            leaf=target;endpoint=rotation;
            if(Quaternion.Angle(leaf.localRotation,endpoint)>2f)return true;
        }
        leaf=null;return false;
    }

    private void FinishGrate(){
        var g=heldGrate;
        heldGrate=null;grateHand=null;
        if(!grateTripped || g==null || !g.Stove)return;
        grateTripped=false;
        if(!drivenLeaf){
            if(grateFraction>=.5f){if(grateWasOpen)g.Stove.Close();else g.Stove.Open();}
            return;
        }
        settlingGrate=g;settlingLeaf=drivenLeaf;
        settleCommit=grateFraction>=.5f;settleWasOpen=grateWasOpen;
        settlingTarget=settleCommit?grateEnd:grateStart;
        settlingNativeStart=grateStart;
        drivenLeaf=null;
    }

    private void TickGrateSettle()
    {
        var g=settlingGrate;
        if(g==null || grateSettleFrame==Time.frameCount)return;
        grateSettleFrame=Time.frameCount;
        if(!g.Stove || !settlingLeaf || g.Stove.m_Open!=settleWasOpen || g.Stove.m_ObjectAnim.IsAnimating()){
            settlingGrate=null;settlingLeaf=null;return;
        }
        settlingLeaf.localRotation=Quaternion.RotateTowards(settlingLeaf.localRotation,settlingTarget,240f*Time.unscaledDeltaTime);
        if(Quaternion.Angle(settlingLeaf.localRotation,settlingTarget)>.1f)return;
        var leaf=settlingLeaf;
        leaf.localRotation=settlingTarget;
        settlingGrate=null;settlingLeaf=null;
        if(!settleCommit)return;
        // The native RotateBy is relative to the leaf's current transform.
        // Commit from its original seat within this update, and immediately
        // finish the real animation. Starting it at the preview endpoint
        // would apply the entire native angle twice.
        leaf.localRotation=settlingNativeStart;
        if(settleWasOpen)g.Stove.Close();else g.Stove.Open();
        g.Stove.m_ObjectAnim.GoToEndImmediate();
    }
    private uint hotSignal;
    private float nextHotGrip;
    private void GrateContactCue(Grate g, PhysicalHandGrabState hand){
        // A brief native pain sound, never an affliction or a forced subtitle.
        // Leave the actual damage rules to TLD. Do not speak over dialogue.
        try{
            var host=g.Stove.GetComponent<FireplaceInteraction>();
            if(!host || !host.Fire || !host.Fire.IsBurning() || !TrialBare ||
               AtVrRadio || Time.unscaledTime<nextHotGrip)return;
            var centre=g.Door.bounds.center;
            var p=grateGrabPoint-centre;
            if(Mathf.Abs(p.y)>g.HalfHeight || p.sqrMagnitude>.142f*.142f)return;
            nextHotGrip=Time.unscaledTime+14f;
            PulseControllerHaptics(hand.Right,.52f,.105f);
            var burns=GameManager.GetBurnsComponent();
            var voice=GameManager.GetPlayerVoiceComponent();
            if(burns && voice && !string.IsNullOrEmpty(burns.m_BurnSecondaryDamageVO))
                hotSignal=voice.Play(burns.m_BurnSecondaryDamageVO,Il2CppVoice.Priority.Critical,
                    PlayerVoice.Options.None,null);
        }catch { } // Optional feedback must never interfere with the door.
    }
    private bool KeepDoorGrip(PhysicalHandGrabState hand, Transform anchor, MotionButtonState grip){
        var g=heldGrate;
        if(g==null || grateHand!=hand)return false;
        if(!grip.Held || !anchor || !g.Stove || !g.Door || !g.Pivot || HandOwnsItem(hand)
            || !_sessionFocused || IsModalWorldInteractionUiActive() ||
            GameManager.GetPlayerManagerComponent()?.GetControlMode()!=PlayerControlMode.Normal){
            FinishGrate();
            return false;
        }
        var motion=Vector3.ProjectOnPlane(anchor.position-grateGrabPoint,Vector3.up);
        var travel=Vector3.Dot(motion,gratePull);
        if(Vector3.Distance(anchor.position,grateGrabPoint)>.52f ||
            (grateTripped && (anchor.position-g.Door.bounds.center).sqrMagnitude>.36f*.36f)){
            FinishGrate();return false;
        }
        if(!grateTripped){
            if(grateWasOpen!=g.Stove.m_Open || g.Stove.m_ClosePending || g.Stove.m_ObjectAnim.IsAnimating() ||
                travel<.021f || travel<motion.magnitude*.36f)return true;
            if(ResolveGrateEndpoint(g,grateWasOpen,out drivenLeaf,out grateEnd)){
                grateStart=drivenLeaf.localRotation;
                LoggerInstance.Msg($"VR grate driver {drivenLeaf.name} span={Quaternion.Angle(grateStart,grateEnd):F1}");
            }
            grateFraction=0;grateTripped=true;
            PulseControllerHaptics(hand.Right,.30f,.045f);
            GrateContactCue(g,hand);
        }
        var radius=Mathf.Clamp(g.HalfWidth*1.45f,.13f,.29f);
        float progress=Mathf.Clamp01(travel/radius);
        if(drivenLeaf){
            if(g.Stove.m_ObjectAnim.IsAnimating() || g.Stove.m_Open!=grateWasOpen){
                drivenLeaf=null;heldGrate=null;grateHand=null;grateTripped=false;return false;
            }
            var pivot=drivenLeaf.position;
            var from=Vector3.ProjectOnPlane(grateGrabPoint-pivot,Vector3.up);
            var to=Vector3.ProjectOnPlane(anchor.position-pivot,Vector3.up);
            if(from.sqrMagnitude>.001f && to.sqrMagnitude>.001f){
                var axis=drivenLeaf.parent?drivenLeaf.parent.up:Vector3.up;
                float angle=Vector3.SignedAngle(from,to,axis);
                var rotation=grateEnd*Quaternion.Inverse(grateStart);
                rotation.ToAngleAxis(out float span,out var localAxis);
                if(span>180f){span=360f-span;localAxis=-localAxis;}
                if(span>2f)progress=Mathf.Clamp01(angle*Mathf.Sign(Vector3.Dot(localAxis,Vector3.up))/span);
            }
            grateFraction=Mathf.Lerp(grateFraction,progress,1-Mathf.Exp(-38f*Time.unscaledDeltaTime));
            drivenLeaf.localRotation=Quaternion.Slerp(grateStart,grateEnd,grateFraction);
        }else{
            // Unknown authored tween: commit the normal game animation on release.
            grateFraction=progress;
        }
        return true;
    }
    private Grate FireDoor(FireplaceInteraction host){
        if(!host || host.Fire.m_Campfire)return null;
        if(grate!=null && grate.Stove && grate.Stove.gameObject==host.gameObject)return grate;
        var stove=host.GetComponent<WoodStove>();
        if(!stove)return null;
        var door=stove.GetComponentsInChildren<Collider>(true).FirstOrDefault(t=>t &&
            t.name.Contains("Door",StringComparison.OrdinalIgnoreCase));
        var entry=new Grate{Stove=stove,Door=door};
        if(!door || !stove.m_ObjectAnim)return grate=entry;
        var pivot=door.transform.parent;
        if(!pivot || pivot==stove.transform)return grate=entry;
        var center=door.bounds.center;
        // The serialized hinge at rest is aligned to the stove. A native
        // interaction might have opened it before the VR hand ever touched it.
        if(stove.m_Open || stove.m_ClosePending || stove.m_ObjectAnim.IsAnimating()){
            // Reconstruct the authored closed hinge angle from its native
            // close tween, including RotateBy on Potbelly Stove.
            entry.Pivot=pivot;
            if(ResolveGrateEndpoint(entry,false,out var leaf,out var seat) && leaf && leaf.parent)
                center=leaf.position+leaf.parent.rotation*seat*Quaternion.Inverse(leaf.rotation)*(center-leaf.position);
            else center=pivot.position+pivot.parent.rotation*Quaternion.Inverse(pivot.rotation)*(center-pivot.position);
        }
        entry.Pivot=pivot;entry.Centre=center;
        entry.Normal=Vector3.ProjectOnPlane(stove.transform.position-center,Vector3.up).normalized;
        entry.Side=Vector3.Cross(Vector3.up,entry.Normal);
        entry.HalfWidth=Mathf.Clamp(Mathf.Abs(Vector3.Dot(center-pivot.position,entry.Side)),.084f,.235f);
        entry.HalfHeight=Mathf.Clamp(door.bounds.extents.y,.075f,.22f);
        entry.Depth=Mathf.Clamp(Vector3.Dot(host.Fire.transform.position-center,entry.Normal)+.16f,.20f,.52f);
        return grate=entry;
    }

    private bool TouchGrate(PhysicalHandGrabState hand,Vector3 p){
        int n=NearHearth(p,.105f);
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit || !hit.name.Contains("Door",StringComparison.OrdinalIgnoreCase))continue;
            var host=hit.GetComponentInParent<FireplaceInteraction>();
            var g=FireDoor(host);
            if(g==null || !g.Pivot || g.Door!=hit || g.Inside(p) || g.Stove.m_ClosePending ||
               g.Stove.m_ObjectAnim.IsAnimating())continue;
            if(heldGrate!=null || settlingGrate!=null || (GetSupportedColliderClosestPoint(hit,p)-p).sqrMagnitude>.083f*.083f)continue;
            grateHand=hand;heldGrate=g;grateGrabPoint=p;
            grateTripped=false;drivenLeaf=null;grateFraction=0;grateWasOpen=g.Stove.m_Open;
            // Closed: pull towards yourself. Open: push the moving panel back to its seat.
            gratePull=grateWasOpen?Vector3.ProjectOnPlane(g.Centre-hit.bounds.center,Vector3.up).normalized:-g.Normal;
            PulseControllerHaptics(hand.Right,.26f,.04f);
            return true;
        }
        return false;
    }

    private FireplaceInteraction AtFlame(Vector3 p,float reach,bool pullingTorch=false,bool coldTinder=false,bool ignition=false){
        var count=NearHearth(p,Mathf.Max(.49f,reach+.34f));
        FireplaceInteraction best=null;
        float max=reach*reach;
        for(int i=0;i<count;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var host=hit.GetComponentInParent<FireplaceInteraction>();
            if(!host || !host.isActiveAndEnabled || !host.Fire)continue;
            if(coldTinder){
                if(host.Fire.IsBurning() || host.Fire.IsEmbers() || Fire.IsStartingFireUIInProgress() ||
                    !host.Fire.isActiveAndEnabled || host.Fire.m_IsPerpetual)continue;
            }else if(ignition?!host.Fire.IsBurning():!host.Fire.CanFeedFire())continue;
            var flame=host.Fire.transform.position;
            var diff=p-flame;
            float d=diff.sqrMagnitude;
            if(host.Fire.m_Campfire){
                if(diff.y<-.115f || diff.y>(pullingTorch?.415f:.43f))continue;
                float bed=pullingTorch?.245f:.24f;
                d=Mathf.Pow(Mathf.Max(0,Vector3.ProjectOnPlane(diff,Vector3.up).magnitude-bed),2);
            }else if(FireDoor(host) is {} grateHere){
                if(!grateHere.Inside(p))continue;
                d=0;
            }else if(hit.isTrigger || diff.y>.34f)continue;
            if(d<=max){best=host;max=d;}
        }
        return best;
    }

    private GearPlacePoint EmptyBurner(GearItem gear,Vector3 p){
        if(!gear.m_CookingPotItem && !gear.m_Cookable)return null;
        int n=NearHearth(p,.23f);
        GearPlacePoint best=null;
        float min=.23f*.23f;
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];
            var slot=hit?hit.GetComponentInParent<CookingSlot>():null;
            var place=slot?.m_GearPlacePoint;
            if(!slot || !slot.isActiveAndEnabled || !place || place.GetPlacedGear())continue;
            var offset=p-place.transform.position;
            if(offset.y<-.055f || offset.y>.205f || offset.sqrMagnitude>min ||
               Vector3.ProjectOnPlane(offset,Vector3.up).sqrMagnitude>.16f*.16f)continue;
            if(!slot.CanCookingSlotBeUsed() || !(place.m_AllowAllCookingItems ? GameManager.GetPlayerManagerComponent().CanPlaceCookingItemOnPoint(gear) : place.IsAllowedGearItem(gear)))continue;
            best=place;min=offset.sqrMagnitude;
        }
        return best;
    }

    private bool TryFillSkillet(PhysicalHandGrabState hand,GearItem meat,Vector3 from){
        // The native cooking action removes its ingredient from inventory.
        // Never feed it a stack, a recipe or a can which still needs opening.
        if(meat.m_StackableItem?.m_Units>1)return false;
        int n=NearHearth(from,.26f);
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var slot=hit.GetComponentInParent<CookingSlot>();
            var pot=slot?.m_GearPlacePoint?.GetPlacedGear()?.m_CookingPotItem ??
                hit.GetComponentInParent<CookingPotItem>();
            if(!pot || !pot.m_CanCookMeat || !pot.IsAttachedToGearPlacePoint() ||
                !pot.AttachedFireIsBurning() || pot.IsDummyPot() || !pot.CanCookItem(meat) ||
                pot.m_IsBeingInspected || pot.IsBeingPlaced() || pot.IsCookingSomething() ||
                pot.m_GearItemBeingCooked || pot.m_LitersWaterBeingBoiled>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero ||
                pot.m_LitersSnowBeingMelted>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero)continue;
            var delta=from-pot.transform.position;
            if(delta.y<-.05f || delta.y>.205f || delta.x*delta.x+delta.z*delta.z>.16f*.16f)continue;
            if(!CommitHeldItemToInventory(hand,meat,hand.Right?_rightControllerAnchor:_leftControllerAnchor,false))return false;
            if(meat && meat.m_InPlayerInventory && !pot.IsCookingSomething() && pot.CanCookItem(meat)){
                pot.StartCooking(meat);
                LoggerInstance.Msg($"VR cooked in vessel {pot.name} attached={pot.m_GearItemBeingCooked==meat}");
            }
            return true;
        }
        return false;
    }

    private sealed class SnowCarry {
        internal GearItem vessel;
        internal GameObject view;
        internal Vector3 last;
        internal float next, travel;
        internal float WaterUprightSince=-1f,WaterTiltSince=-1f;
        internal bool WaterPourArmed;
        internal void ResetWaterPour(){
            WaterUprightSince=WaterTiltSince=-1f;
            WaterPourArmed=false;
        }
        internal void Empty(){
            if(view){view.SetActive(false);UnityEngine.Object.Destroy(view);}
            view=null;vessel=null;travel=0;last=default;
            ResetWaterPour();
        }
    }
    private readonly SnowCarry[] scoops={new(),new()};
    private static bool CanScoop(CookingPotItem pot) => pot && pot.m_SnowMesh && pot.m_GrubMeshFilter &&
        !pot.IsDummyPot() && !pot.m_IsBeingInspected && !pot.IsBeingPlaced() &&
        !pot.IsCookingSomething() && !pot.m_GearItemBeingCooked &&
        pot.m_WaterCapacity>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero &&
        !(pot.m_LitersWaterBeingBoiled>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero) &&
        !(pot.m_LitersSnowBeingMelted>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero);
    private void SnowMotion(PhysicalHandGrabState hand,SnowCarry scoop){
        var gear=hand.HeldItem;
        if(scoop.vessel!=gear || !gear){
            if(scoop.view || scoop.vessel || scoop.travel>0)scoop.Empty();
            scoop.vessel=gear;
        }
        if(!gear || Time.unscaledTime<scoop.next)return;
        scoop.next=Time.unscaledTime+.045f;
        var pot=gear.m_CookingPotItem;
        if(!pot)return;
        if(scoop.view){
            if(gear.transform.up.y<.14f){
                scoop.Empty();
                try{GameAudioManager.PlaySound(3103465456u,gear.gameObject);}catch{}
            }else if(!CanScoop(pot))scoop.Empty();
            return;
        }
        if(pot!=mouthWaterPot && mouthVessel!=gear && !pot.IsAttachedToGearPlacePoint() &&
           !pot.GetFireBeingUsed() && pot.GetCookingState()==CookingPotItem.CookingState.Ready &&
           pot.m_LitersWaterBeingBoiled>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero){
            // Grabbing a pot can briefly change its authored grip rotation.
            // Admit a pour only after a stable upright hold followed by
            // sustained deliberate inversion, outside the mouth gesture.
            float now=Time.unscaledTime;
            float vertical=gear.transform.up.y;
            if(vertical>.35f){
                if(scoop.WaterUprightSince<0f)scoop.WaterUprightSince=now;
                if(now-scoop.WaterUprightSince>.25f)scoop.WaterPourArmed=true;
            }else scoop.WaterUprightSince=-1f;
            bool outsideMouth=!TryGetP5MouthPosition(out var mouth) ||
                (mouth-gear.transform.position).sqrMagnitude>.24f*.24f;
            if(scoop.WaterPourArmed && vertical<-.35f && outsideMouth){
                if(scoop.WaterTiltSince<0f)scoop.WaterTiltSince=now;
                if(now-scoop.WaterTiltSince>.28f){
                    LoggerInstance.Msg($"VR vessel pour {gear.name} volume={pot.m_LitersWaterBeingBoiled.ToQuantity(1f):F3}L");
                    pot.m_LitersWaterBeingBoiled=Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero;
                    pot.SetUpGrubMesh();pot.UpdateVisuals();
                    try{GameAudioManager.PlaySound(3031581790u,gear.gameObject);}catch{} // installed Play_PutInPotWater
                    scoop.ResetWaterPour();
                }
            }else scoop.WaterTiltSince=-1f;
            return;
        }
        scoop.ResetWaterPour();
        if(!CanScoop(pot))return;
        Vector3 p=gear.transform.position;
        if(!Physics.Raycast(p+Vector3.up*.13f,Vector3.down,out var hit,.19f,P5DecalMask,QueryTriggerInteraction.Ignore) ||
           hit.normal.y<.58f || Utils.GetMaterialTagForObjectAtPosition(hit.collider.gameObject,hit.point)!="Snow"){
            scoop.travel=0;return;
        }
        if(scoop.travel==0){scoop.last=p;scoop.travel=.001f;return;}
        var along=Vector3.ProjectOnPlane(p-scoop.last,hit.normal).magnitude;
        scoop.last=p;
        if(along>.18f){scoop.travel=0;return;}
        if(along>.003f)scoop.travel+=along;
        if(scoop.travel<.085f || gear.transform.up.y<.14f)return;
        if(pot.m_MeltSnowMaterialsList==null || pot.m_MeltSnowMaterialsList.Length==0)return;
        // A held preview adds no liquid, inventory item or time. TLD owns melting on placement.
        var node=scoop.view=new GameObject("Held snow");
        node.layer=pot.m_GrubMeshFilter.gameObject.layer;
        var source=pot.m_GrubMeshFilter.transform;
        node.transform.SetParent(source.parent,false);
        node.transform.localPosition=source.localPosition;
        node.transform.localRotation=source.localRotation;
        node.transform.localScale=source.localScale;
        node.AddComponent<MeshFilter>().sharedMesh=pot.m_SnowMesh;
        node.AddComponent<MeshRenderer>().sharedMaterials=pot.m_MeltSnowMaterialsList;
        try{GameAudioManager.PlaySound(3103465456u,gear.gameObject);}catch{} // Installed PLAY_PUTINPOTSNOW.
        PulseControllerHaptics(hand.Right,.26f,.03f);
    }
    private void HeldSnow(){
        SnowMotion(_leftPhysicalGrab,scoops[0]);
        SnowMotion(_rightPhysicalGrab,scoops[1]);
    }
    private void ClearSnow(){foreach(var scoop in scoops)scoop.Empty();}
    private bool FireRelease(PhysicalHandGrabState hand){
        var gear=hand.HeldItem;
        if(!gear || (!gear.m_FuelSourceItem && !gear.m_CookingPotItem && !gear.m_Cookable) || gear.m_InPlayerInventory || gear.m_CantDropItem || hand.DirectToolActive || gear.IsLitLightsource())return false;
        var from=gear.transform.position;
        if(gear.m_Cookable && gear.m_FoodItem && gear.m_FoodItem.m_IsRawMeat &&
            TryFillSkillet(hand,gear,from))return true;
        var place=EmptyBurner(gear,from);
        if(place){
            ReleasePhysicalGrab(hand,false);
            if(!gear || gear.m_InPlayerInventory || place.GetPlacedGear())return true;
            RemoveReleasedGearGuard(gear.GetInstanceID(),true);
            gear.DisablePhysics();
            gear.transform.SetPositionAndRotation(place.transform.position,place.transform.rotation);
            place.ItemPlaced(null,gear);
            var held=scoops[hand.Right?1:0];
            var pot=gear.m_CookingPotItem;
            if(held.vessel==gear && held.view && place.GetPlacedGear()==gear && CanScoop(pot) && pot.AttachedFireIsBurning()){
                held.Empty();
                pot.StartMeltingSnow(pot.m_WaterCapacity);
                LoggerInstance.Msg($"VR snow scoop on {gear.name} using native volume");
            }
            return true;
        }
        if(!gear.m_FuelSourceItem)return false;
        // Test the release pose before collision resolution pushes a log out
        // through a stove wall. Only a clear, native open grate is eligible.
        var pm=GameManager.GetPlayerManagerComponent();
        if(pm && !IsModalWorldInteractionUiActive() && TryGetGearWorldVisualBounds(gear,out var bounds)){
            int nearby=NearHearth(from,.65f);
            for(int i=0;i<nearby;i++){
                var hit=hearthHits[i];
                var host=hit?hit.GetComponentInParent<FireplaceInteraction>():null;
                if(!host || !host.Fire || FireDoor(host) is not {} opening || !opening.Clear)continue;
                var inside=opening.Centre+opening.Normal*Mathf.Min(.10f,opening.Depth*.5f);
                if(!opening.Inside(bounds.ClosestPoint(inside)))continue;
                bool fuel=host.Fire.CanFeedFire() && host.Fire.StartedByPlayer();
                bool tinder=gear.m_FuelSourceItem.m_IsTinder && !host.Fire.IsBurning() && !host.Fire.IsEmbers();
                if(!fuel && !tinder)continue;
                ReleasePhysicalGrab(hand,false);
                if(gear && !gear.m_InPlayerInventory){
                    if(fuel)FeedOne(pm,host,gear);
                    else ReadyTinder(pm,host,gear);
                }
                return true;
            }
        }
        var f=flights[hand.Right?1:0];
        f.From=from;f.Item=gear;f.Until=Time.unscaledTime+2.6f;
        return false;
    }

    private string tinderType;
    private FireplaceInteraction tinderSource;
    private float tinderLimit;
    private void ReadyTinder(PlayerManager pm,FireplaceInteraction host,GearItem gear){
        var start=InterfaceManager.GetPanel<Panel_FireStart>();
        var skill=GameManager.GetSkillFireStarting();
        if(!start || start.IsEnabled() || !skill || !skill.TinderRequired() || host.TooWindyToStart() ||
            !Panel_FireStart.FilterItemTinder(gear) || gear.m_ResearchItem)return;
        // Move only the loose, accepted tinder. No fuel, roll or consumption
        // is performed here. Cancel leaves it in the native inventory.
        int id=gear.GetInstanceID();
        var key=gear.name;
        if(!pm.ProcessPickupItemInteraction(gear,false,true,true))return;
        RemoveReleasedGearGuard(id,true);
        tinderType=key;tinderSource=host;tinderLimit=Time.unscaledTime+1.25f;
        host.AttemptToStartFire(0,null);
    }

    private void PreselectTinder(){
        if(tinderType==null)return;
        if(!tinderSource || tinderLimit<Time.unscaledTime){tinderType=null;tinderSource=null;return;}
        var p=InterfaceManager.GetPanel<Panel_FireStart>();
        if(!p || !p.IsEnabled() || p.m_FireplaceInteraction!=tinderSource || p.m_TinderList==null || p.m_TinderList.Count==0)return;
        var key=tinderType;tinderType=null;tinderSource=null;
        for(int i=0;i<p.m_TinderList.Count;i++){
            var item=p.m_TinderList[i];
            if(!item || item.name!=key || !item.m_FuelSourceItem)continue;
            p.m_SelectedTinderIndex=i;
            var tinder=p.GetSelectedTinder();
            if(tinder && p.m_SelectTinder)p.m_SelectTinder.SetGearItem(tinder);
            p.RefreshLabels();
            break;
        }
    }

    private void FuelTick(){
        PreselectTinder();
        foreach(var f in flights){
            var gear=f.Item;
            if(!gear)continue;
            if(f.Until<Time.unscaledTime || gear.m_InPlayerInventory || !gear.isActiveAndEnabled ||
               IsGearOwnedByEitherVrHand(gear) || !gear.m_FuelSourceItem || working!=null || IsModalWorldInteractionUiActive()){
                f.Item=null;continue;
            }
            var pm=GameManager.GetPlayerManagerComponent();
            if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || pm.m_ItemInHands)continue;
            var to=gear.transform.position;var delta=to-f.From;
            if(delta.sqrMagnitude>1.5f*1.5f){f.From=to;delta=Vector3.zero;}
            int steps=Mathf.Clamp(Mathf.CeilToInt(delta.magnitude/.105f),1,8);
            for(int i=0;i<=steps;i++){
                var part=f.From+delta*(i/(float)steps);
                bool tinder=gear.m_FuelSourceItem.m_IsTinder;
                var host=AtFlame(part,.115f);
                if(!host && TryGetGearWorldVisualBounds(gear,out var fuelBounds)){
                    // A long piece of wood can enter an open grate before its centre.
                    // Test the actual visual extent only against a nearby open stove.
                    var near=NearHearth(part,.55f);
                    for(int h=0;h<near;h++){
                        var hit=hearthHits[h];
                        var stove=hit?hit.GetComponentInParent<FireplaceInteraction>():null;
                        if(!stove || !stove.Fire || !stove.Fire.CanFeedFire() || FireDoor(stove) is not {} opening || !opening.Clear)continue;
                        var shifted=fuelBounds;shifted.center+=part-to;
                        var inside=opening.Centre+opening.Normal*Mathf.Min(.10f,opening.Depth*.5f);
                        if(opening.Inside(shifted.ClosestPoint(inside))){host=stove;break;}
                    }
                }
                if(!host && tinder){
                    // Tinder is useful *before* ignition. Require actual placement
                    // in the grate, never just a near pass beside a cold stove.
                    var cold=AtFlame(part,.035f,false,true);
                    if(!cold || FireDoor(cold)?.Inside(part)!=true)continue;
                    f.Item=null;ReadyTinder(pm,cold,gear);break;
                }
                if(!host)continue;
                f.Item=null;
                FeedOne(pm,host,gear);
                break;
            }
            f.From=to;
        }
    }

    private void FeedOne(PlayerManager pm,FireplaceInteraction host,GearItem gear){
        var feed=InterfaceManager.GetPanel<Panel_FeedFire>();
        if(!feed || feed.IsEnabled() || !host.Fire.StartedByPlayer() || host.Fire.FireShouldBlowOutFromWind() || feed.m_ResearchItemToBurn)return;
        feed.SetFireplaceInteraction(host);
        if(!feed.FilterItemFuelSource(gear.gameObject))return;
        var key=gear.name;var stack=gear.m_StackableItem!=null;
        var inventory=GameManager.GetInventoryComponent();
        int before=inventory.GetNumGearWithName(key);
        var releasedId=gear.GetInstanceID();
        if(!pm.ProcessPickupItemInteraction(gear,false,true,true))return;
        // The released item's text has no world owner after native pickup/merge.
        if(_physicalItemInfoGearId==releasedId)HidePhysicalItemInfo();
        if(_physicalItemInfoHeldSessionGearId==releasedId){
            _physicalItemInfoHeldSessionGear=null;
            _physicalItemInfoHeldSessionGearId=0;
        }
        if(_physicalItemInfoPendingReleaseGearId==releasedId)ClearPendingPhysicalItemInfoRelease();
        RemoveReleasedGearGuard(releasedId,true);
        if(inventory.GetNumGearWithName(key)<=before)return;
        feed.m_OnDoneFeedingFire=null;
        feed.Enable(true);
        var list=feed.m_FuelSourcesList;
        if(list==null || !feed.IsEnabled())return;
        GearItem candidate=null;
        for(int i=0;i<list.Count;i++){
            var item=list[i];
            if(!item)continue;
            if(item==gear || (stack && item.name==key && (!gear || !gear.m_InPlayerInventory))){
                candidate=item;feed.m_SelectedFuelSourceIndex=i;break;
            }
        }
        if(candidate && feed.GetSelectedFuelSource()==candidate)feed.OnFeedFire();
        if(feed.IsEnabled() && !feed.m_ResearchItemToBurn)feed.OnDone();
    }

    private void LiftReadyMeal(PhysicalHandGrabState hand, Transform anchor, CookingPotItem pot, Vector3 palm)
    {
        var inv=GameManager.GetInventoryComponent();
        if(!inv || hand.HeldItem || !pot.m_GearItemBeingCooked)return;
        // The native pickup may replace the raw item, merge stacks or award
        // by-products. Only a single unambiguous credited food can leave again.
        var before=new System.Collections.Generic.Dictionary<int,int>();
        foreach(var entry in inv.m_Items){
            var it=entry.m_GearItem;
            if(it && it.m_FoodItem)before[it.GetInstanceID()]=it.m_StackableItem?.m_Units??1;
        }
        pot.PickUpCookedItem();
        GearItem cooked=null;
        foreach(var entry in inv.m_Items){
            var it=entry.m_GearItem;
            if(!it || !it.m_FoodItem)continue;
            before.TryGetValue(it.GetInstanceID(),out int n);
            if((it.m_StackableItem?.m_Units??1)<=n)continue;
            if(cooked)return;
            cooked=it;
        }
        if(!cooked || cooked.m_CantDropItem || !P5OwnsInventoryGear(cooked))return;
        var loose=cooked.Drop(1,playSound:false,stickToFeet:false,force:false);
        if(!loose || loose.m_InPlayerInventory)return;
        loose.gameObject.SetActive(true);
        loose.InitializeInteraction();
        loose.ToggleColliders(true);
        NormalizeVrWorldGearScale(loose);
        NormalizeVrWorldGearColliders(loose);
        loose.transform.position=palm;
        try{BeginPhysicalGrabAt(hand,anchor,loose,false,true,palm);}
        finally{if(loose && !loose.m_InPlayerInventory && hand.HeldItem!=loose)loose.EnablePhysics();}
    }

    private bool TryLiftCookware(PhysicalHandGrabState hand, Transform anchor)
    {
        var palm=ReceivingPalm(hand)??anchor.position;
        int n=NearHearth(palm,.25f);
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var slot=hit.GetComponentInParent<CookingSlot>();
            var place=slot?.m_GearPlacePoint;
            if(!place || !slot.isActiveAndEnabled)continue;
            var gear=place.GetPlacedGear();
            if(!gear || !gear.m_CookingPotItem || gear.m_InPlayerInventory || IsGearOwnedByEitherVrHand(gear))continue;
            if(!TryGetGearWorldVisualBounds(gear,out var bounds) || bounds.SqrDistance(palm)>.042f*.042f)continue;
            var pot=gear.m_CookingPotItem;
            if(pot.IsBeingPlaced() || pot.m_IsBeingInspected || place.GetPlacedGear()!=gear)return true;
            bool ready=pot.GetCookingState()==CookingPotItem.CookingState.Ready;
            if(pot.IsDummyPot()){
                // A bare steak sits in a native invisible holder. Never put that
                // holder into a hand, never create a second steak.
                if(ready && pot.m_GearItemBeingCooked)
                    LiftReadyMeal(hand,anchor,pot,palm);
                return true;
            }
            // Let TLD own unfinished recipes and the decision to discard them.
            // A ready vessel stays the very same object, quantities included.
            if(!ready && (pot.IsCookingSomething() || pot.m_GearItemBeingCooked ||
                pot.m_LitersWaterBeingBoiled>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero ||
                pot.m_LitersSnowBeingMelted>Il2CppTLD.IntBackedUnit.ItemLiquidVolume.Zero))return true;
            // Keep the installed native cookware, not a second inventory unit.
            bool interactive=gear.CanInteract, disabled=gear.NonInteractive;
            var pos=gear.transform.position;var rot=gear.transform.rotation;
            place.ResetPlacedGear();
            try{
                gear.SetInteractive(true,false);
                BeginPhysicalGrabAt(hand,anchor,gear,false,true,bounds.ClosestPoint(palm));
            }finally{
                if(gear && hand.HeldItem!=gear && !place.GetPlacedGear() && !gear.m_InPlayerInventory) {
                    gear.DisablePhysics();
                    gear.transform.SetPositionAndRotation(pos,rot);
                    gear.SetInteractive(interactive,disabled);
                    place.ItemPlaced(null,gear);
                }
            }
            return true;
        }
        return false;
    }

    private bool TryEmberGrip(PhysicalHandGrabState hand,Transform anchor,MotionButtonState grip){
        TickGrateSettle();
        if(KeepDoorGrip(hand,anchor,grip))return true;
        if(pulling==null && !grip.PressedThisFrame)return false;
        if(pulling!=null && Time.unscaledTime>pullUntil)pulling=null;
        if(pulling!=null && pulling!=hand)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!grip.Held || HandOwnsItem(hand) || !pm || pm.m_ItemInHands || pm.GetControlMode()!=PlayerControlMode.Normal ||
            pm.IsActionInProgress || IsModalWorldInteractionUiActive() || !anchor){pulling=null;return false;}
        if(pulling==null){
            if(TryLiftCookware(hand,anchor) || TouchGrate(hand,anchor.position))return true;
            torchSource=AtFlame(ReceivingPalm(hand)??anchor.position,.14f,true)??AtFlame(anchor.position,.14f,true);
            if(!torchSource || !torchSource.Fire.CanTakeTorch())return false;
            var palm=ReceivingPalm(hand)??anchor.position;
            var nearby=NearHearth(palm,.105f);
            for(int i=0;i<nearby;i++){
                var near=hearthHits[i];if(!near)continue;
                var loose=near.GetComponentInParent<GearItem>();
                if(loose && !loose.m_InPlayerInventory && !loose.IsAttachedToPlacePoint() &&
                    !loose.IsInsideContainer() && loose.CanInteract && !loose.IsDummy() &&
                    TryGetGearWorldVisualBounds(loose,out var bounds) && bounds.SqrDistance(palm)<.065f*.065f)return false;
            }
            pulling=hand;pullFrom=anchor.position;pullUntil=Time.unscaledTime+2.6f;
            PulseControllerHaptics(hand.Right,.20f,.044f);
            return true;
        }
        if(!torchSource || !torchSource.Fire || FireDoor(torchSource)?.Clear==false || !torchSource.Fire.CanTakeTorch() || Time.unscaledTime>pullUntil){
            pulling=null;return false;
        }
        if((anchor.position-pullFrom).sqrMagnitude>=.16f*.16f && !AtFlame(anchor.position,.10f,true)){
            pulling=null;
            var feed=InterfaceManager.GetPanel<Panel_FeedFire>();
            if(feed && !feed.IsEnabled()){
                feed.SetFireplaceInteraction(torchSource);
                if(feed.CanTakeTorch()){
                    litOwner=hand;equipUntil=Time.unscaledTime+1.5f;
                    feed.OnTakeTorch();
                }
            }
        }
        return true;
    }

    private PhysicalHandGrabState TorchOwner(GearItem equipped){
        if(litOwner==null || Time.unscaledTime>equipUntil || !equipped || !equipped.IsLitTorch() || HandOwnsItem(litOwner))return null;
        var target=litOwner;litOwner=null;
        return target;
    }
    private void ForgetFire(){
        tinderType=null;tinderSource=null;
        ClearSnow();
        foreach(var f in flights)f.Item=null;
        pulling=litOwner=grateHand=null;torchSource=null;grate=heldGrate=null;
    }
}
