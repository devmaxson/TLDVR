using Il2Cpp;
#if WINTERMUTE
using ItemLiquidVolume=System.Single;
using WaterMeasure=TLDVR.Core.WintermuteLitres;
#else
using Il2CppTLD.IntBackedUnit;
using WaterMeasure=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
#endif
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
    private static Quaternion ReadingAngle(Transform eye)
    {
        var angles=eye.eulerAngles;
        float pitch=Mathf.Clamp(Mathf.DeltaAngle(0,angles.x),0,31f);
        return Quaternion.Euler(pitch,angles.y,0);
    }

    private void PrepareFirePage(bool open,bool refresh){
        if(!open || anchoredFire){firePage=null;return;}
        if(!refresh)return;
        var active=_vrMenuPanels.FirstOrDefault(x=>x.Panel && x.IsOpen &&
            (x.Panel.name is "Panel_FeedFire" or "Panel_FireStart" or "Panel_CookWater" or "Panel_Cooking"))?.Panel;
        if(active!=firePage && active){
            SetLayerRecursively(active,MenuCaptureLayer);
            // The picker is attached to the hearth. The next full page needs
            // a new world anchor even if the native UI never closed in between.
            if(_menuQuad && _xrWorldCamera){
                var eye=_xrWorldCamera.transform;
                // Sample once. A player looking down at embers should see
                // the options without the screen following head movement.
                var facing=ReadingAngle(eye);
                // Render in front of the hearth and its flame particles.
                // Preserve angular size, including the distance preference.
                float distance=ConfigureVrOverlay();
                var host=active.name switch {
                    "Panel_FeedFire"=>InterfaceManager.GetPanel<Panel_FeedFire>()?.m_FireplaceInteraction,
                    "Panel_FireStart"=>InterfaceManager.GetPanel<Panel_FireStart>()?.m_FireplaceInteraction,
                    "Panel_Cooking"=>InterfaceManager.GetPanel<Panel_Cooking>()?.m_CookingPotInteractedWith?.GetFireBeingUsed()?.GetComponentInParent<FireplaceInteraction>(),
#if !WINTERMUTE
                    "Panel_CookWater"=>InterfaceManager.GetPanel<Panel_CookWater>()?.m_CookingPotInteractedWith?.GetFireBeingUsed()?.GetComponentInParent<FireplaceInteraction>(),
#endif
                    _=>null
                };
                // Keep all four pages in front of the flame and the stove.

                float depth=FirePageDepth(host,eye.position,facing,distance);

                _menuQuad.transform.localScale*=depth/distance;
                _menuQuad.transform.SetPositionAndRotation(
                    eye.position+facing*Vector3.forward*depth,facing);
                ResetMenuPointerSmoothing();
            }
        }
        firePage=active;
    }

    // Sample the nearby stove once, including the chimney. A fixed depth
    // can intersect its mesh when the player leans over the cooktop.
    private static float FirePageDepth(FireplaceInteraction host,Vector3 eye,Quaternion facing,float distance)
    {
        float depth=Mathf.Min(distance,.64f);
#if !WINTERMUTE
        if(!host || !host.Fire || host.Fire.m_Campfire)return depth;
#else
        if(!host || host.m_Campfire)return depth;
#endif
        try{
            var forward=facing*Vector3.forward;
            var axis=new Vector3(Mathf.Abs(forward.x),Mathf.Abs(forward.y),Mathf.Abs(forward.z));
            foreach(var part in host.GetComponentsInChildren<Renderer>(false)){
                if(!part || !part.enabled || part is ParticleSystemRenderer)continue;
                var bounds=part.bounds;
                if(bounds.SqrDistance(eye)>.90f*.90f)continue;
                float centre=Vector3.Dot(bounds.center-eye,forward);
                float half=Vector3.Dot(bounds.extents,axis);
                if(centre+half<=0)continue;
                depth=Mathf.Min(depth,Mathf.Max(.26f,centre-half-.065f));
            }
        }catch{ /* The standard depth remains usable on a missing renderer. */ }
        return depth;
    }

    private GearItem fireTorch;
    private bool HoldTorchAtFire(PhysicalHandGrabState hand,bool tracked,MotionButtonState grip){
        try{
            if(!tracked || !grip.Held || _inspectModeActive || hand.NativeReleasePending ||
               hand.HeldItem || !hand.NativeEquippedItem || !hand.NativeEquippedItem.m_TorchItem ||
               GameManager.GetPlayerManagerComponent()?.m_ItemInHands!=hand.NativeEquippedItem)return false;
            bool live=FireViewActive;
            // Keep the same latched owner while the last page closes and
            // the menu poll still reports UI. A different page ends custody.
            foreach(var entry in _vrMenuPanels){
                if(!entry.IsOpen || !entry.Panel)continue;
                if(entry.Panel.name is "Panel_FireStart" or "Panel_FeedFire")continue;
                if(entry.Panel.name=="Panel_ActionPicker" &&
                   (live || !InterfaceManager.GetPanel<Panel_ActionPicker>().IsEnabled()))continue;
                fireTorch=null;
                return false;
            }
            if(live)fireTorch=hand.NativeEquippedItem;
            return fireTorch==hand.NativeEquippedItem;
        }catch{return false;}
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
#if !WINTERMUTE
            var entries=__instance.m_ActionPickerItemDataList;
            if(entries==null || __0<0 || __0>=entries.Count)return;
            string key=entries[__0].m_LocID;
            if(key==Panel_ActionPicker.LOCID_FEEDFIRE || key==Panel_ActionPicker.LOCID_STARTFIRE){
#else
            // Use the authored fire callback on this picker. The legacy
            // assembly does not export the Survival localisation constants.
            var entries=__instance.m_ActionPickerItemDataList;
            if(entries==null || __0<0 || __0>=entries.Count)return;
            if(__instance.m_FireplaceInteractedWith){
#endif
                c.CaptureFireHeading();
                c.vrFireSelection=true;
                c.vrFireSelectionUntil=Time.unscaledTime+1.5f;
            }
        }catch{} // Native selection remains available during scene teardown.
    }
#if !WINTERMUTE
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
#else
    private static void BeginVrFeedFire(GameObject __0,ref float __1,out bool __state)
    {
        var c=Instance;
        __state=c?.vrFireSelection??false;
        try{
            if(c==null || !c._sessionStarted || c.viewOnly || c._titleActive || !WintermuteFire.Resolve(__0))return;
            c.CaptureFireHeading();
            c.vrFireSelection=true;
            c.vrFireSelectionUntil=Time.unscaledTime+1.5f;
            __1=0f;
        }catch{}
    }
#endif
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
    private Mesh pickerOutline;
    private Vector2 pickerSize;
    private Rect rowBacking;
    private void FireContrast(Panel_ActionPicker picker){
        if(!_menuBackdrop)return;
        if(Time.frameCount<=layoutAfter){
            var box=new Rect(-.222f,-.084f,.444f,.168f);
            rowBacking=box;
            var bg=picker.m_SpriteBG;
            if(bg && _desktopUiCamera){
                var corners=bg.worldCorners;
                var a=_desktopUiCamera.WorldToViewportPoint(corners[0]);
                var b=_desktopUiCamera.WorldToViewportPoint(corners[2]);
                float width=Mathf.Abs(b.x-a.x),height=Mathf.Abs(b.y-a.y);
                if(width>.065f && width<.82f && height>.035f && height<.45f){
                    float w=Mathf.Clamp(width+.024f,.207f,.82f),h=Mathf.Clamp(height+.027f,.134f,.32f);
                    box=new Rect((b.x+a.x-w-1)*.5f,(b.y+a.y-h-1)*.5f,w,h);
                    // The click area includes a safety margin. Keep the visible
                    // backing closer to the native art, including short rows.
                    rowBacking=new Rect((a.x+b.x-width-1)*.5f,(a.y+b.y-height-1)*.5f,width,height);
                }
            }
            rowArea=box;
        }
        // TLD already supplies the picker artwork, separators and glow.
        if(_menuBackdropMaterial){
            // Contrast only behind the actual row, preserving transparent borders.
            var tr=_menuBackdrop.transform;
            tr.localPosition=new Vector3(rowArea.center.x,rowArea.center.y,.004f);
            tr.localScale=new Vector3(rowBacking.width,rowBacking.height,1);
            var scale=_menuQuad.transform.localScale;
            var size=new Vector2(scale.x*rowBacking.width,scale.y*rowBacking.height);
            if(size.x>.001f && size.y>.001f && (!pickerOutline || size!=pickerSize)){
                if(!pickerOutline)pickerOutline=new Mesh{name="TLDVR picker backing"};
                BuildPanelOutline(pickerOutline,size.x,size.y,Mathf.Min(.012f,size.y*.09f));
                pickerSize=size;
            }
            if(pickerOutline && _menuBackdrop.GetComponent<MeshFilter>() is { } back && back.sharedMesh!=pickerOutline)
                back.sharedMesh=pickerOutline;
            _menuBackdropMaterial.color=new Color(0,0,0,.40f);
            // Do not stack a second dark surface on top of TLD's own row.
            var art=picker.m_SpriteBG;
            _menuBackdrop.SetActive(!art || !art.isActiveAndEnabled || art.alpha<.05f);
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
            if(floatingPanel)_menuBackdrop.GetComponent<MeshFilter>().sharedMesh=floatingPanel;
            if(_menuBackdropMaterial)_menuBackdropMaterial.color=backingTint;
            _menuBackdrop.SetActive(wasBacking);
        }
    }

    private void PresentFirePicker(bool open,bool refresh){
        if(!_menuQuad || !_xrWorldCamera)return;
        var q=_menuQuad.transform;
        var chooser=open ? InterfaceManager.GetPanel<Panel_ActionPicker>():null;
        // A picker can still be enabled while its full-size successor opens.
        // Release the small object's pose and mask before laying out that page.
        bool full=chooser && chooser.IsEnabled() && _vrMenuPanels.Any(x=>x.Panel && x.IsOpen &&
            (x.Panel.name is "Panel_FeedFire" or "Panel_FireStart" or "Panel_CookWater" or "Panel_Cooking"));
        var obj=!full && chooser && chooser.IsEnabled()?chooser.GetObjectInteractedWith():null;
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
#if !WINTERMUTE
            else if(chooser.m_FireplaceInteractedWith?.Fire)at=chooser.m_FireplaceInteractedWith.Fire.transform.position;
#else
            else if(chooser.m_FireplaceInteractedWith)at=chooser.m_FireplaceInteractedWith.transform.position;
#endif
            var toward=Vector3.ProjectOnPlane(eye-at,Vector3.up).normalized;
            var p=at+Vector3.up*.29f+toward*.115f;
            var hearth=chooser.m_FireplaceInteractedWith;
#if !WINTERMUTE
            if(!chooser.m_CookingSlotInteractedWith && hearth && hearth.Fire && !obj.GetComponentInParent<CookingPotItem>()){
#else
            if(!chooser.m_CookingSlotInteractedWith && hearth && !obj.GetComponentInParent<CookingPotItem>()){
#endif
#if !WINTERMUTE
                if(hearth.Fire.m_Campfire){
#else
                if(hearth.m_Campfire){
#endif
                // Keep at least 40 cm horizontal space between player and buttons
                // where possible, including a seated player leaning over the ring.
                float horizontal=Vector3.ProjectOnPlane(eye-at,Vector3.up).magnitude;
                float inward=Mathf.Clamp(horizontal-.335f,.215f,.455f);
                p=at+toward*inward+Vector3.up*.26f;
            }
                else if(FireDoor(hearth) is {Pivot: not null} g){
#if !WINTERMUTE
                    var top=hearth.m_CookingSlots?.FirstOrDefault(s=>s && s.m_GearPlacePoint);
#else
                var top=WintermuteFire.Owner(hearth).GetComponentsInChildren<CookingSlot>(false)
                    .FirstOrDefault(s=>s && s.m_GearPlacePoint && s.m_FireplaceHost==hearth);
#endif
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

    // A rotating collider can displace the player before the native open
    // animation runs. Ignore only the moving leaf and the player capsule.
    // Keep the stove, its slots, held objects and the rest of the world solid.
    private CharacterController gratePlayer;
    private Collider grateLeaf;
    private void ProtectGratePlayer(Grate g)
    {
        if(grateLeaf || !g.Door || !g.Door.enabled || g.Door.isTrigger)return;
        try{
            var body=PlayerManager.GetPlayerController();
            if(!body || !body.enabled || Physics.GetIgnoreCollision(body,g.Door))return;
            Physics.IgnoreCollision(body,g.Door,true);
            gratePlayer=body;
            grateLeaf=g.Door;
        }catch{ /* Keep the native collision if the pair is unavailable. */ }
    }

    private void RestoreGratePlayer(bool force=false)
    {
        if(!grateLeaf || !gratePlayer){grateLeaf=null;gratePlayer=null;return;}
        try{
            if(!force){
                if(heldGrate?.Door==grateLeaf || settlingGrate?.Door==grateLeaf)return;
                // A physics query can miss the ignored pair. Compare the
                // actual bounds, including the controller's contact margin.
                var clearance=gratePlayer.bounds;
                clearance.Expand(2f*(gratePlayer.skinWidth+.02f));
                if(clearance.Intersects(grateLeaf.bounds))return;
            }
            Physics.IgnoreCollision(gratePlayer,grateLeaf,false);
        }catch{
            try{Physics.IgnoreCollision(gratePlayer,grateLeaf,false);}catch{}
        }
        gratePlayer=null;
        grateLeaf=null;
    }

    // The hand update can be skipped entirely when a panel takes ownership,
    // tracking drops or a hand starts another interaction. Settle the grate
    // independently and keep checking clearance until the pair is solid again.
    private void AdvanceGrate()
    {
        if(heldGrate!=null){
            bool right=grateHand==_rightPhysicalGrab;
            bool tracked=right?_rightControllerTracked:_leftControllerTracked;
            var grip=right?_rightGripButton:_leftGripButton;
            if(!tracked || !grip.Held || !_sessionFocused || _inspectModeActive ||
               !_leftControllerAnchor || !_rightControllerAnchor || HasEncounterControl ||
               IsModalWorldInteractionUiActive())FinishGrate();
        }
        TickGrateSettle();
        if(grateLeaf)RestoreGratePlayer();
    }

    private void CancelGrate()
    {
        try{
            var g=heldGrate??settlingGrate;
            var leaf=drivenLeaf?drivenLeaf:settlingLeaf;
            bool wasOpen=heldGrate!=null?grateWasOpen:settleWasOpen;
            if(g!=null && g.Stove && leaf && g.Stove.m_Open==wasOpen &&
               g.Stove.m_ObjectAnim && !g.Stove.m_ObjectAnim.IsAnimating())
                leaf.localRotation=heldGrate!=null?grateStart:settlingNativeStart;
        }catch{ /* The stove may already have left the scene. */ }
        heldGrate=settlingGrate=null;
        drivenLeaf=settlingLeaf=null;
        grateHand=null;
        grateTripped=false;
        RestoreGratePlayer(true);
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
#if !WINTERMUTE
            var host=g.Stove.GetComponent<FireplaceInteraction>();
#else
            var host=g.Stove.GetFire();
#endif
#if !WINTERMUTE
            if(!host || !host.Fire || !host.Fire.IsBurning() || !TrialBare ||
#else
            if(!host || !host.IsBurning() || !TrialBare ||
#endif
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
            ProtectGratePlayer(g);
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
#if !WINTERMUTE
        if(!host || host.Fire.m_Campfire)return null;
#else
        if(!host || host.m_Campfire)return null;
#endif
        if(grate!=null && grate.Stove && grate.Stove.gameObject==host.gameObject)return grate;
#if !WINTERMUTE
        var stove=host.GetComponent<WoodStove>();
#else
        var stove=WintermuteFire.Owner(host).GetComponent<WoodStove>();
#endif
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
#if !WINTERMUTE
        entry.Depth=Mathf.Clamp(Vector3.Dot(host.Fire.transform.position-center,entry.Normal)+.16f,.20f,.52f);
#else
        entry.Depth=Mathf.Clamp(Vector3.Dot(host.transform.position-center,entry.Normal)+.16f,.20f,.52f);
#endif
        return grate=entry;
    }

    private bool TouchGrate(PhysicalHandGrabState hand,Vector3 p){
        int n=NearHearth(p,.105f);
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit || !hit.name.Contains("Door",StringComparison.OrdinalIgnoreCase))continue;
#if !WINTERMUTE
            var host=hit.GetComponentInParent<FireplaceInteraction>();
#else
            var host=WintermuteFire.Resolve(hit.gameObject);
#endif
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
#if !WINTERMUTE
            var host=hit.GetComponentInParent<FireplaceInteraction>();
#else
            var host=WintermuteFire.Resolve(hit.gameObject);
#endif
#if !WINTERMUTE
            if(!host || !host.isActiveAndEnabled || !host.Fire)continue;
#else
            if(!host || !host.isActiveAndEnabled)continue;
#endif
            if(coldTinder){
#if !WINTERMUTE
                if(host.Fire.IsBurning() || host.Fire.IsEmbers() || Fire.IsStartingFireUIInProgress() ||
#else
                if(host.IsBurning() || host.IsEmbers() || Fire.IsStartingFireUIInProgress() ||
#endif
#if !WINTERMUTE
                    !host.Fire.isActiveAndEnabled || host.Fire.m_IsPerpetual)continue;
#else
                    !host.isActiveAndEnabled || host.m_IsPerpetual)continue;
#endif
#if !WINTERMUTE
            }else if(ignition?!host.Fire.IsBurning():!host.Fire.CanFeedFire())continue;
#else
            }else if(ignition?!host.IsBurning():!host.CanFeedFire())continue;
#endif
#if !WINTERMUTE
            var flame=host.Fire.transform.position;
#else
            var flame=host.transform.position;
#endif
            var diff=p-flame;
            float d=diff.sqrMagnitude;
#if !WINTERMUTE
            if(host.Fire.m_Campfire){
#else
            if(host.m_Campfire){
#endif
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
            var player=GameManager.GetPlayerManagerComponent();
            if(!player || !(place.m_AllowAllCookingItems ? player.CanPlaceCookingItemOnPoint(gear) : place.IsAllowedGearItem(gear)))continue;
            // Temperature gates cooking. An empty vessel may occupy the
            // native place point before ignition, just as in the picker.
            if(!slot.CanCookingSlotBeUsed()){
                var pot=gear.m_CookingPotItem;
                if(!pot || pot.IsDummyPot() || pot.IsCookingSomething() || pot.m_GearItemBeingCooked ||
                    pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero ||
                    pot.m_LitersSnowBeingMelted>WaterMeasure.Zero ||
                    player.GetGearPlacePoint(slot.gameObject,place.transform.position)!=place)continue;
            }
            if(handTrial && OccupiedBurner(slot,gear))continue;
            best=place;min=offset.sqrMagnitude;
        }
        return best;
    }

    private bool TryFillSkillet(PhysicalHandGrabState hand,GearItem meat,Vector3 from,GearPlacePoint empty){
        // The native cooking action removes its ingredient from inventory.
        // Never feed it a stack, a recipe or a can which still needs opening.
        if(meat.m_StackableItem?.m_Units>1)return false;
        int n=NearHearth(from,.26f);
        CookingPotItem target=null;
        float nearest=empty?Vector3.ProjectOnPlane(from-empty.transform.position,Vector3.up).sqrMagnitude:float.PositiveInfinity;
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var slot=hit.GetComponentInParent<CookingSlot>();
            var pot=slot?.m_GearPlacePoint?.GetPlacedGear()?.m_CookingPotItem ??
                hit.GetComponentInParent<CookingPotItem>();
            if(!pot || !pot.m_CanCookMeat || !pot.IsAttachedToGearPlacePoint() ||
                !pot.AttachedFireIsBurning() || pot.IsDummyPot() || !pot.CanCookItem(meat) ||
                pot.m_IsBeingInspected || pot.IsBeingPlaced() || pot.IsCookingSomething() ||
                pot.m_GearItemBeingCooked || pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero ||
                pot.m_LitersSnowBeingMelted>WaterMeasure.Zero)continue;
            var delta=from-pot.transform.position;
            if(delta.y<-.05f || delta.y>.205f || delta.x*delta.x+delta.z*delta.z>.16f*.16f)continue;
            float ds=delta.x*delta.x+delta.z*delta.z;
            if(ds<nearest){nearest=ds;target=pot;}
        }
        if(!target || !CommitHeldItemToInventory(hand,meat,hand.Right?_rightControllerAnchor:_leftControllerAnchor,false))return false;
        if(meat && meat.m_InPlayerInventory && !target.IsCookingSomething() && target.CanCookItem(meat)){
            target.StartCooking(meat);
            LoggerInstance.Msg($"VR cooked in vessel {target.name} attached={target.m_GearItemBeingCooked==meat}");
        }
        return true;
    }

    private sealed class SnowCarry {
        internal GearItem vessel;
        internal GameObject view;
        internal float next;
        internal readonly WaterTrail flow=new();
        internal SnowStroke stroke;
        internal VesselTip tip;
        internal float ground,radius,baseY,nextScrape,rearm;
        internal int loads,pours;
#if !WINTERMUTE
        internal bool identityChecked;
#endif
        internal WaterMeasure amount=WaterMeasure.Zero;
        internal GearPlacePoint seat;
        internal void AddSnow(CookingPotItem pot){
#if WINTERMUTE
            amount=pot.m_WaterCapacity;
#else
            var panel=InterfaceManager.GetPanel<Panel_CookWater>();
            var step=panel?panel.GetDeltaLiters():WaterMeasure.HalfLiter;
            if(step<=WaterMeasure.Zero)step=WaterMeasure.HalfLiter;
            amount=WaterMeasure.Min(pot.m_WaterCapacity,amount+step);
#endif
            loads++;
        }
        internal void ShowLevel(CookingPotItem pot){
#if !WINTERMUTE
            var tr=view.transform;
            float fraction=Mathf.Clamp01(amount/pot.m_WaterCapacity);
            var source=pot.m_GrubMeshFilter.transform;
            var scale=source.localScale;
            tr.localScale=new Vector3(scale.x,scale.y*fraction,scale.z);
            tr.localPosition=source.localPosition+source.localRotation*Vector3.up*
                (pot.m_SnowMesh.bounds.min.y*scale.y*(1-fraction));
#endif
        }
        internal Vector3 opening;
        internal bool Rim(GearItem gear,out Vector3 center,out Vector3 edge)
        {
            var tr=gear.transform;
            center=edge=default;
            if(radius==0){
                if(!TryGetActiveGearLocalVisualBounds(gear,out var bounds))return false;
                opening=bounds.center;
                opening.y=bounds.max.y;
                baseY=bounds.min.y;
                // The smaller horizontal half-width excludes the side handles.
                radius=Mathf.Min(bounds.extents.x,bounds.extents.z);
                if(!(radius>=.015f && radius<=.25f)){radius=0;return false;}
            }
            if(radius<0)return false;
            center=tr.TransformPoint(opening);
            var low=Vector3.ProjectOnPlane(Vector3.down,tr.up).normalized;
            edge=center+low*radius*Mathf.Abs(tr.lossyScale.x);
            return true;
        }
        internal void Empty(bool release=true){
            if(view){view.SetActive(false);UnityEngine.Object.Destroy(view);}
            view=null;ground=0;tip=default;stroke=default;amount=WaterMeasure.Zero;
            if(release){vessel=null;radius=0;next=rearm=nextScrape=0;loads=pours=0;}
            else{rearm=Time.unscaledTime+.15f;pours++;}
        }
    }
    private readonly SnowCarry[] scoops={new(),new()};
    private static bool CanScoop(CookingPotItem pot) => pot && pot.m_SnowMesh && pot.m_GrubMeshFilter &&
        !pot.IsDummyPot() && !pot.m_IsBeingInspected && !pot.IsBeingPlaced() &&
        !pot.IsCookingSomething() && !pot.m_GearItemBeingCooked &&
        pot.m_WaterCapacity>WaterMeasure.Zero &&
        !(pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero) &&
        !(pot.m_LitersSnowBeingMelted>WaterMeasure.Zero);
    // Collect the water through the game's own cooking transaction before
    // normal pickup can merge the empty container into an inventory stack.
    private bool CollectWaterForStorage(GearItem gear)
    {
        var pot = gear.m_CookingPotItem;
        if (!pot || pot.m_GearItemBeingCooked || pot.IsDummyPot()
            || pot.m_LitersWaterBeingBoiled <= WaterMeasure.Zero) return true;
        var state = pot.GetCookingState();
        if (pot == mouthWaterPot || mouthVessel == gear || pot.IsAttachedToGearPlacePoint()
            || pot.GetFireBeingUsed() || pot.m_LitersSnowBeingMelted > WaterMeasure.Zero
            || state == CookingPotItem.CookingState.Ruined)
            return false;
        var inventory = GameManager.GetInventoryComponent();
        if (!inventory) return false;
        ItemLiquidVolume Water() =>
            (inventory.GetPotableWaterSupply()?.m_WaterSupply?.m_VolumeInLiters ?? WaterMeasure.Zero)
            + (inventory.GetNonPotableWaterSupply()?.m_WaterSupply?.m_VolumeInLiters ?? WaterMeasure.Zero);
        var before = Water();
        var amount = pot.m_LitersWaterBeingBoiled;
        try { pot.PickUpCookedItem(); }
        finally
        {
            // Even on an interrupted pickup, return only the uncredited portion.
            var credit = P5TransferredWater(before, Water(), amount);
            if (pot && !gear.m_InPlayerInventory)
            {
                pot.m_LitersWaterBeingBoiled = amount - credit;
                if (credit < amount)
                {
                    pot.SetCookingState(state);
                    pot.SetUpGrubMesh();
                    pot.UpdateVisuals();
                }
            }
#if WINTERMUTE
            LoggerInstance.Msg($"VR water stow {amount:F3}L credited={credit:F3}L");
#else
            LoggerInstance.Msg($"VR water stow {amount.ToQuantity(1f):F3}L credited={credit.ToQuantity(1f):F3}L");
#endif
        }
        return !pot || pot.m_LitersWaterBeingBoiled <= WaterMeasure.Zero;
    }

    private void SnowMotion(PhysicalHandGrabState hand,SnowCarry scoop){
        var gear=hand.HeldItem;
        if(!gear || scoop.vessel!=gear){
            if(scoop.view || scoop.vessel!=null || gear)scoop.Empty();
            scoop.vessel=gear;
        }
        float now=Time.unscaledTime;
        if(!gear || now<scoop.next || now<scoop.rearm)return;
        scoop.next=now+.045f;
        var pot=gear.m_CookingPotItem;
        if(!pot)return;
        var head=_xrWorldCamera?.transform;
        var grip=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!head || !grip || !(hand.Right?_rightControllerTracked:_leftControllerTracked) ||
           !SharedTrackedGameplay() || hand.BackpackZoneActive || HasEncounterControl ||
           pot==mouthWaterPot || mouthVessel==gear || pot.IsAttachedToGearPlacePoint() || pot.GetFireBeingUsed()){
            scoop.stroke=default;scoop.tip=default;
            return;
        }
        var p=gear.transform.position;
        var handOffset=grip.position-head.position;
        float up=gear.transform.up.y;
        bool filled=pot.GetCookingState()==CookingPotItem.CookingState.Ready &&
            pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero;
        if(scoop.view || filled){
            bool more=scoop.view && !filled && scoop.amount<pot.m_WaterCapacity;
            if(!more)scoop.stroke=default;
            if(scoop.view && !CanScoop(pot)){scoop.Empty();return;}
            // The backpack is head-relative. Also protect the rear of the
            // tracked torso while looking over a shoulder. Read the cached
            // heading without ticking body movement from the vessel update.
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(forward.sqrMagnitude<.001f)forward=Vector3.ProjectOnPlane(head.up,Vector3.up);
            forward.Normalize();
            var torso=forward;
            if(trialHeadingFrame>=Time.frameCount-1 && trialHeadingSpace==_p5AppSpaceGeneration &&
               _p0LateWorldBaseFrame>=Time.frameCount-1)
                torso=_p0LateWorldBaseRotation*Quaternion.Euler(0,trialTorsoYaw,0)*Vector3.forward;
            bool clear=forward.sqrMagnitude>.9f &&
                VesselTip.ClearOfBack(Vector3.Dot(handOffset,forward),Vector3.Dot(handOffset,torso)) &&
                (!TryGetP5MouthPosition(out var mouth) || (mouth-p).sqrMagnitude>.28f*.28f);
            if(!scoop.tip.Advance(clear,new System.Numerics.Vector3(handOffset.x,handOffset.y,handOffset.z),up,now)){
                if(more)CollectSnow(hand,scoop,gear,pot,up,handOffset,now);
                return;
            }
            bool snowPour=scoop.view!=null;
            if(snowPour){
                scoop.Empty(false);
                try{GameAudioManager.PlaySound(3103465456u,gear.gameObject);}catch{}
            }else{
#if WINTERMUTE
                LoggerInstance.Msg($"VR vessel pour {gear.name} volume={pot.m_LitersWaterBeingBoiled:F3}L");
#else
                LoggerInstance.Msg($"VR vessel pour {gear.name} volume={pot.m_LitersWaterBeingBoiled.ToQuantity(1f):F3}L");
#endif
                pot.m_LitersWaterBeingBoiled=WaterMeasure.Zero;
                pot.SetUpGrubMesh();pot.UpdateVisuals();
                try{GameAudioManager.PlaySound(3031581790u,gear.gameObject);}catch{}
            }
            // Only confirmed pours reach this point. Stowing and drinking never emit.
            scoop.flow.powder=snowPour;
            try{
                if(scoop.Rim(gear,out var center,out var edge))
                    scoop.flow.Begin(center+(edge-center)*.91f,gear.transform.up);
            }catch(System.Exception e){LoggerInstance.Warning($"Vessel trail start {e.GetType().Name}");scoop.flow.Clear();}
            PulseControllerHaptics(hand.Right,.20f,.03f);
            return;
        }
        scoop.tip=default;
        CollectSnow(hand,scoop,gear,pot,up,handOffset,now);
    }
    private void CollectSnow(PhysicalHandGrabState hand,SnowCarry scoop,GearItem gear,CookingPotItem pot,float up,Vector3 handOffset,float now){
        if(!CanScoop(pot)){scoop.stroke=default;return;}
        if(!scoop.Rim(gear,out var rim,out var lip)){scoop.stroke=default;return;}
        var axis=gear.transform.up;
        bool snow=false;
        float upperLip=float.PositiveInfinity;
        if(up>=-.76f &&
            Physics.Raycast(lip+Vector3.up*.36f,Vector3.down,out var hit,.41f,P5DecalMask,QueryTriggerInteraction.Ignore) &&
            hit.normal.y>=.55f && Utils.GetMaterialTagForObjectAtPosition(hit.collider.gameObject,hit.point)=="Snow"){
            snow=true;
            scoop.ground=hit.point.y;
            float radius=scoop.radius*Mathf.Abs(gear.transform.lossyScale.x);
            upperLip=Vector3.Dot(rim-hit.point,hit.normal)+radius*Vector3.ProjectOnPlane(hit.normal,axis).magnitude;
        }
        bool collected=scoop.stroke.Advance(snow,new System.Numerics.Vector3(rim.x,0,rim.z),
            new System.Numerics.Vector3(handOffset.x,0,handOffset.z),lip.y-scoop.ground,up,now,
            new System.Numerics.Vector3(axis.x,0,axis.z),upperLip);
        if(scoop.stroke.PlayScrape && now>=scoop.nextScrape){
            scoop.nextScrape=now+.65f;
            try{GameAudioManager.PlaySound(3103465456u,gear.gameObject);}catch{} // PLAY_PUTINPOTSNOW
        }
        if(!collected)return;
        if(pot.m_MeltSnowMaterialsList==null || pot.m_MeltSnowMaterialsList.Length==0)return;
        // A held preview adds no liquid, inventory item or time. TLD owns melting on placement.
        scoop.AddSnow(pot);
        PracticeCompleted(8);
        if(scoop.view)scoop.ShowLevel(pot);
        else ShowSnowMesh(pot,scoop);
        PulseControllerHaptics(hand.Right,scoop.amount>=pot.m_WaterCapacity?.43f:.26f,.04f);
#if !WINTERMUTE
        // Feedback is optional. Losing a label cannot throw away the snow.
        ShowSnowVolume(hand.Right,scoop.amount,pot.m_WaterCapacity);
#endif
    }

#if !WINTERMUTE
    private readonly P5HudNotice[] recentSnow=new P5HudNotice[2];
    private void ShowSnowVolume(bool right,WaterMeasure amount,WaterMeasure capacity)
    {
        try {
            int side=right?1:0;
            if(recentSnow[side]!=null)_p5Notices.Remove(recentSnow[side]);
            bool de=Localization.Language=="German";
            var culture=de?System.Globalization.CultureInfo.GetCultureInfo("de-DE"):System.Globalization.CultureInfo.InvariantCulture;
            string Litres(WaterMeasure v)=>v.ToQuantity(1f).ToString("0.##",culture);
            string label=(de?"Schnee   ":"Snow   ")+Litres(amount)+" / "+Litres(capacity)+" L";
            recentSnow[side]=new P5HudNotice{Text=label,Scoop=true,Born=Time.unscaledTime,Duration=1.65f,StartAlpha=1f,Priority=2,Repeats=1};
            EnqueueP5Notice(recentSnow[side]);
        } catch { }
    }
#endif
    private static void ShowSnowMesh(CookingPotItem pot,SnowCarry scoop){
        var node=scoop.view=new GameObject("Held snow");
        node.layer=pot.m_GrubMeshFilter.gameObject.layer;
        var source=pot.m_GrubMeshFilter.transform;
        node.transform.SetParent(source.parent,false);
        node.transform.localPosition=source.localPosition;
        node.transform.localRotation=source.localRotation;
        node.transform.localScale=source.localScale;
        node.AddComponent<MeshFilter>().sharedMesh=pot.m_SnowMesh;
        node.AddComponent<MeshRenderer>().sharedMaterials=pot.m_MeltSnowMaterialsList;
        scoop.ShowLevel(pot);
    }
    private void HeldSnow(){
        CheckSnow();
        SnowMotion(_leftPhysicalGrab,scoops[0]);
        SnowMotion(_rightPhysicalGrab,scoops[1]);
        foreach(var scoop in scoops)if(scoop.flow.active){
            try{scoop.flow.Draw();}catch(System.Exception e){LoggerInstance.Warning($"Vessel stream {e.GetType().Name}");scoop.flow.Clear();}
        }
    }
    private void ClearSnow(){foreach(var s in coldSnow)s.Empty();coldSnow.Clear();foreach(var scoop in scoops){scoop.Empty();scoop.flow.Clear();}}

    // A short sequence of water streaks. No physics objects or persistent update loop.
    private sealed class WaterTrail
    {
        private GameObject root;
        private Material material;
        private readonly LineRenderer[] drops=new LineRenderer[16];
        private Vector3 origin,velocity,side;
        private float start,floor;
        internal bool active;

        internal bool powder;
        internal int visible;
        internal void Begin(Vector3 point,Vector3 direction)
        {
            Clear();
            var snow=powder;
            visible=0;
            var shader=Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
            if(!shader)return;
            origin=point;
            velocity=direction*.52f;
            side=Vector3.Cross(direction,Vector3.up).normalized;
            if(side.sqrMagnitude<.01f)side=Vector3.right;
            floor=Physics.Raycast(origin,Vector3.down,out var hit,2f,P5DecalMask,QueryTriggerInteraction.Ignore)
                ? hit.point.y+.005f : origin.y-2f;
            start=Time.unscaledTime;
            root=new GameObject(snow?"Snow":"Water");
            material=new Material(shader){mainTexture=Texture2D.whiteTexture,color=snow ? new Color(.92f,.97f,1f,1f) : new Color(.65f,.91f,1f,.8f)};
            for(int i=0;i<drops.Length;i++){
                var node=new GameObject("Drop"){layer=MotionHandsLayer};
                node.transform.SetParent(root.transform,false);
                var line=drops[i]=node.AddComponent<LineRenderer>();
                line.enabled=false;
                line.sharedMaterial=material;
                line.useWorldSpace=true;
                line.positionCount=2;
                line.startWidth=snow ? .014f+.005f*(i%4) : i%3==0?.006f:.012f;
                line.endWidth=line.startWidth*.55f;
                line.startColor=line.endColor=snow && i%3==0 ? new Color(.62f,.78f,.88f) : Color.white;
            }
            active=true;
        }

        internal void Draw()
        {
            float age=Time.unscaledTime-start;
            if(!root || age<0 || age>(powder?1.38f:1.04f)){Clear();return;}
            for(int i=0;i<drops.Length;i++){
                float t=age-i*(powder?.049f:.027f);
                var line=drops[i];
                float tail=Mathf.Max(0,t-(powder?.009f:i%3==0?.014f:.039f));
                var speed=velocity+side*((i%3-1)*(powder?.22f:.067f));
                var a=origin+speed*tail+Vector3.down*(4.905f*tail*tail);
                line.enabled=t>0 && a.y>floor;
                if(!line.enabled)continue;
                var b=origin+speed*t+Vector3.down*(4.905f*t*t);
                if(b.y<floor)b=Vector3.Lerp(a,b,(a.y-floor)/(a.y-b.y));
                line.SetPosition(0,a);
                line.SetPosition(1,b);visible++;
            }
        }

        internal void Clear()
        {
            active=false;
            if(root)UnityEngine.Object.Destroy(root);
            if(material)UnityEngine.Object.Destroy(material);
            root=null;material=null;
            System.Array.Clear(drops,0,drops.Length);
        }
    }
    private bool FireRelease(PhysicalHandGrabState hand){
        var gear=hand.HeldItem;
        if(!gear || (!gear.m_FuelSourceItem && !gear.m_CookingPotItem && !gear.m_Cookable) || gear.m_InPlayerInventory || gear.m_CantDropItem || hand.DirectToolActive || gear.IsLitLightsource())return false;
        var from=gear.transform.position;
        var bottom=from;
        if(gear.m_CookingPotItem && TryGetGearWorldVisualBounds(gear,out var vesselBounds))
            bottom=new Vector3(vesselBounds.center.x,vesselBounds.min.y,vesselBounds.center.z);
        var place=EmptyBurner(gear,bottom);
        if(!place && bottom!=from)place=EmptyBurner(gear,from);
        if(gear.m_Cookable && gear.m_FoodItem && gear.m_FoodItem.m_IsRawMeat &&
            TryFillSkillet(hand,gear,from,place))return true;
        if(place){
            ReleasePhysicalGrab(hand,false);
            if(!gear || gear.m_InPlayerInventory || place.GetPlacedGear())return true;
            RemoveReleasedGearGuard(gear.GetInstanceID(),true);
            gear.DisablePhysics();
            gear.transform.SetPositionAndRotation(place.transform.position,place.transform.rotation);
            place.ItemPlaced(null,gear);
            if(place.GetPlacedGear()!=gear){
                gear.EnablePhysics();
                return true;
            }
            var held=scoops[hand.Right?1:0];
            var pot=gear.m_CookingPotItem;
            if(pot)PracticeCompleted(3);
            if(handTrial && held.vessel==gear && held.view && place.GetPlacedGear()==gear){
                LeaveSnow(held,place);
                CheckSnow();
            }else if(held.vessel==gear && held.view && place.GetPlacedGear()==gear && CanScoop(pot) && pot.AttachedFireIsBurning()){
                var amount=held.amount;
                int loads=held.loads;
                held.Empty();
                if(amount>WaterMeasure.Zero)pot.StartMeltingSnow(amount);
                LoggerInstance.Msg($"VR snow scoop on {gear.name} strokes={loads} amount={amount}");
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
#if !WINTERMUTE
                var host=hit?hit.GetComponentInParent<FireplaceInteraction>():null;
#else
            var host=hit?WintermuteFire.Resolve(hit.gameObject):null;
#endif
#if !WINTERMUTE
                if(!host || !host.Fire || FireDoor(host) is not {} opening || !opening.Clear)continue;
#else
                if(!host || FireDoor(host) is not {} opening || !opening.Clear)continue;
#endif
                var inside=opening.Centre+opening.Normal*Mathf.Min(.10f,opening.Depth*.5f);
                if(!opening.Inside(bounds.ClosestPoint(inside)))continue;
#if !WINTERMUTE
                bool fuel=host.Fire.CanFeedFire() && host.Fire.StartedByPlayer();
#else
                bool fuel=host.CanFeedFire() && host.StartedByPlayer();
#endif
#if !WINTERMUTE
                bool tinder=gear.m_FuelSourceItem.m_IsTinder && !host.Fire.IsBurning() && !host.Fire.IsEmbers();
#else
                bool tinder=gear.m_FuelSourceItem.m_IsTinder && !host.IsBurning() && !host.IsEmbers();
#endif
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
#if !WINTERMUTE
            !Panel_FireStart.FilterItemTinder(gear) || gear.m_ResearchItem)return;
#else
            !start.FilterItemTinder(gear) || gear.m_ResearchItem)return;
#endif
        // Move only the loose, accepted tinder. No fuel, roll or consumption
        // is performed here. Cancel leaves it in the native inventory.
        int id=gear.GetInstanceID();
        var key=gear.name;
        if(!pm.ProcessPickupItemInteraction(gear,false,true,true))return;
        RemoveReleasedGearGuard(id,true);
        tinderType=key;tinderSource=host;tinderLimit=Time.unscaledTime+1.25f;
#if !WINTERMUTE
        host.AttemptToStartFire(0,null);
#else
        pm.PlayerAttemptToStartFire(WintermuteFire.Owner(host),0f);
#endif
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
#if !WINTERMUTE
                        var stove=hit?hit.GetComponentInParent<FireplaceInteraction>():null;
#else
            var stove=hit?WintermuteFire.Resolve(hit.gameObject):null;
#endif
#if !WINTERMUTE
                        if(!stove || !stove.Fire || !stove.Fire.CanFeedFire() || FireDoor(stove) is not {} opening || !opening.Clear)continue;
#else
                        if(!stove || !stove.CanFeedFire() || FireDoor(stove) is not {} opening || !opening.Clear)continue;
#endif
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
#if !WINTERMUTE
        if(!feed || feed.IsEnabled() || !host.Fire.StartedByPlayer() || host.Fire.FireShouldBlowOutFromWind() || feed.m_ResearchItemToBurn)return;
#else
        if(!feed || feed.IsEnabled() || !host.StartedByPlayer() || host.FireShouldBlowOutFromWind() || feed.m_ResearchItemToBurn)return;
#endif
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
#if !WINTERMUTE
        feed.m_OnDoneFeedingFire=null;
#endif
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

    private void LiftPlateFood(PhysicalHandGrabState hand, Transform anchor, CookingPotItem pot, Vector3 palm)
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
#if !WINTERMUTE
        loose.InitializeInteraction();
#endif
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
        // Select the nearest eligible plate rather than the physics query's
        // arbitrary order. A bare steak stays with the game's invisible holder.
        int first=-1;
        float score=float.PositiveInfinity;
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var slot=hit.GetComponentInParent<CookingSlot>();
            var placed=slot?.m_GearPlacePoint?.GetPlacedGear();
            if(!slot || !slot.isActiveAndEnabled || !placed || !placed.m_CookingPotItem ||
               placed.m_InPlayerInventory || IsGearOwnedByEitherVrHand(placed) ||
               #if !WINTERMUTE
               !BurnerBounds(slot,placed,out var shape))continue;
#else
               !TryGetGearWorldVisualBounds(placed,out var shape))continue;
#endif
            float gap=shape.SqrDistance(palm);
            if(gap>.074f*.074f)continue;
            float rank=gap+.0225f*(shape.center-palm).sqrMagnitude;
            if(rank<score){first=i;score=rank;}
            if(!handTrial)break;
        }
        if(first<0)return false;
        {
            var slot=hearthHits[first].GetComponentInParent<CookingSlot>();
            var place=slot?.m_GearPlacePoint;
            if(!place || !slot.isActiveAndEnabled)return false;
            var gear=place.GetPlacedGear();
            if(!gear || !gear.m_CookingPotItem || gear.m_InPlayerInventory || IsGearOwnedByEitherVrHand(gear))return false;
#if !WINTERMUTE
            if(!BurnerBounds(slot,gear,out var bounds) || bounds.SqrDistance(palm)>.074f*.074f)return false;
#else
            if(!TryGetGearWorldVisualBounds(gear,out var bounds) || bounds.SqrDistance(palm)>.042f*.042f)return false;
#endif
            if(handTrial && TryLiftUpperVessel(hand,anchor,palm,gear,n))return true;
            var pot=gear.m_CookingPotItem;
            if(pot.IsBeingPlaced() || pot.m_IsBeingInspected || place.GetPlacedGear()!=gear)return true;
            bool ready=pot.GetCookingState()==CookingPotItem.CookingState.Ready;
            if(pot.IsDummyPot()){
                // A bare steak sits in a native invisible holder. Never put that
                // holder into a hand, never create a second steak.
                bool canTake=ready;
#if !WINTERMUTE
                if(handTrial && !viewOnly){
                    if(mealPress==Time.frameCount || _inspectModeActive)return true;
                    // Independent food on a plate. Leave the inspection on
                    // trigger and use the game's own Take path for Grip.
                    var food=pot.m_GearItemBeingCooked;
                    if(!food || !food.m_FoodItem || food.m_CantDropItem || food.m_InPlayerInventory ||
                       IsGearOwnedByEitherVrHand(food))return true;
                    canTake|=pot.IsCookingSomething() && pot.CanPickupItemWhileCooking();
                    if(canTake)mealPress=Time.frameCount;
                }else if(!ready && pot.IsCookingSomething() && mealPress!=Time.frameCount){
                    mealPress=Time.frameCount;
                    pot.PerformInteraction();
                }
#endif
                if(canTake && pot.m_GearItemBeingCooked)LiftPlateFood(hand,anchor,pot,palm);
                return true;
            }
            // Let TLD own unfinished recipes and the decision to discard them.
            // A ready vessel stays the very same object, quantities included.
            if(!ready && (pot.IsCookingSomething() || pot.m_GearItemBeingCooked ||
                pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero ||
                pot.m_LitersSnowBeingMelted>WaterMeasure.Zero))return true;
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
    }

    private bool TryLiftUpperVessel(PhysicalHandGrabState hand, Transform anchor, Vector3 palm,GearItem lower,int count)
    {
        if(lower.m_CookingPotItem.IsDummyPot())return false;
        GearItem best=null;
        Vector3 contact=default;
        float distance=.052f*.052f;
        for(int i=0;i<count;i++){
            var hit=hearthHits[i];if(!hit)continue;
            var top=hit.GetComponentInParent<GearItem>();
            if(!top || top==lower || top==best || !top.m_CookingPotItem || top.IsAttachedToPlacePoint() ||
               top.m_CookingPotItem.IsAttachedToGearPlacePoint() || top.m_InPlayerInventory ||
               top.IsInsideContainer() || top.m_LockedInContainer || top.m_CantDropItem ||
               top.IsDummy() || top.m_CookingPotItem.IsDummyPot() || top.m_CookingPotItem.m_IsBeingInspected ||
               top.m_CookingPotItem.IsCookingSomething() || IsGearOwnedByEitherVrHand(top))continue;
            var d=top.transform.position-lower.transform.position;
            if(d.y<.003f || d.y>.27f || d.x*d.x+d.z*d.z>.115f*.115f ||
               anchor.position.y<top.transform.position.y+.01f ||
               !TryGetGearWorldVisualBounds(top,out var bounds))continue;
            float score=bounds.SqrDistance(palm)+.12f*bounds.SqrDistance(anchor.position);
            if(score>distance || bounds.SqrDistance(anchor.position)>.075f*.075f)continue;
            best=top;contact=bounds.ClosestPoint(palm);distance=score;
        }
        if(!best || best.NonInteractive || !best.AllowedInInventory() || LongReachBlocked(anchor.position,best.transform))return false;
#if !WINTERMUTE
        if(!best.CanInteract)best.InitializeInteraction();
#endif
        if(!best.CanInteract)return true;
        BeginPhysicalGrabAt(hand,anchor,best,false,true,contact);
        return true;
    }

    private bool TryEmberGrip(PhysicalHandGrabState hand,Transform anchor,MotionButtonState grip){
        if(KeepDoorGrip(hand,anchor,grip))return true;
        if(pulling==null && !grip.PressedThisFrame)return false;
        if(pulling!=null && Time.unscaledTime>pullUntil)pulling=null;
        if(pulling!=null && pulling!=hand)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!grip.Held || HandOwnsItem(hand) || !pm || pm.m_ItemInHands || pm.GetControlMode()!=PlayerControlMode.Normal ||
            pm.IsActionInProgress || IsModalWorldInteractionUiActive() || !anchor){pulling=null;return false;}
        if(pulling==null){
            #if !WINTERMUTE
            if(LiftStunned(hand,anchor,pm))return true;
#endif
            if(TryLiftCookware(hand,anchor) || TouchGrate(hand,anchor.position))return true;
            torchSource=AtFlame(ReceivingPalm(hand)??anchor.position,.14f,true)??AtFlame(anchor.position,.14f,true);
#if !WINTERMUTE
            if(!torchSource || !torchSource.Fire.CanTakeTorch())return false;
#else
            if(!torchSource || !torchSource.CanTakeTorch())return false;
#endif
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
#if !WINTERMUTE
        if(!torchSource || !torchSource.Fire || FireDoor(torchSource)?.Clear==false || !torchSource.Fire.CanTakeTorch() || Time.unscaledTime>pullUntil){
#else
        if(!torchSource || FireDoor(torchSource)?.Clear==false || !torchSource.CanTakeTorch() || Time.unscaledTime>pullUntil){
#endif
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
        CancelGrate();
        tinderType=null;tinderSource=null;
        ClearSnow();
        foreach(var f in flights)f.Item=null;
        pulling=litOwner=null;torchSource=null;grate=null;
    }
}
