using Il2Cpp;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class ReachHand
    {
        internal GearItem Item;
        internal Vector3 Start;
        internal Quaternion Rotation;
        internal float Duration;
        internal DistanceReach.Flight Flight;
        internal GameObject Marker;
        internal MeshRenderer Renderer;
        internal GameObject Target;
        internal float SelectedAt,PullStartPhase;
        internal ReachHand Fading;
        internal GameObject PreviousTarget;
        internal float PreviousPhase,FadeStarted;
        internal Vector3 MarkerLocal,PreviousLocal;
        internal Material Ink;
        internal int Tile=-1;
        internal bool Continuous;
    }

    private readonly ReachHand reachLeft=new(),reachRight=new();
    private ReachHand ReachFor(PhysicalHandGrabState hand)=>hand.Right?reachRight:reachLeft;
    private Il2CppStructArray<RaycastHit> reachHits;
    private Il2CppReferenceArray<Collider> aimHits;
    private const int RingFrames=32;
    private const int RingColumns=8;
    private const int RingPixels=96;
    private Texture2D ringAtlas;

    private bool reachFault;
    private readonly Dictionary<int,float> reachRetry=new();
    private static int ReachLayers=>Physics.DefaultRaycastLayers & ~((1<<MotionHandsLayer)|(1<<VrUiLayer));

    // A solid obstruction terminates the search. An overflow is ambiguous:
    // never select an object behind a wall or a closed drawer in that case.
    // The Milton hearth has a stand-off for the character capsule in front
    // of both visible vessels. Never suppress the body collision itself.
    private static bool VesselStandOff(Collider c)=>c && c.gameObject.layer==14 &&
        c.name=="COLLISION_PlayerOnly" && !c.GetComponent<Renderer>();

    private bool ReachRay(Vector3 origin,Vector3 direction,float range,out RaycastHit nearest,bool allowEmpty=false,bool vessel=false)
    {
        nearest=default;
        var hits=reachHits??=new Il2CppStructArray<RaycastHit>(24);
        int n=Physics.RaycastNonAlloc(new Ray(origin,direction),hits,range,ReachLayers,QueryTriggerInteraction.Ignore);
        if(n==hits.Length)return false;
        var player=GameManager.GetPlayerTransform();
        float best=range;
        for(int i=0;i<n;++i){
            var hit=hits[i];
            if(!hit.collider || hit.distance>=best || (player && hit.collider.transform.IsChildOf(player)))continue;
            if(vessel && VesselStandOff(hit.collider))continue;
            nearest=hit;
            best=hit.distance;
        }
        return nearest.collider || allowEmpty;
    }

    // A missed ray may still be close to a loose object. Rank genuine
    // surface hits and require a clear ray to each candidate before use.
    private GameObject AimForLooseItem(PhysicalHandGrabState hand,Transform anchor,Transform aim,
        Transform eye,out Vector3 point,out Vector3 markerPoint)
    {
        point=markerPoint=default;
        GameObject chosen=null;
        if(hand.TouchingItemId!=0)return null;
        var hits=aimHits??=new Il2CppReferenceArray<Collider>(96);
        var origin=aim.position;
        var direction=aim.forward;
        // The palm normal already mirrors left and right. Express the inward
        // hand axis in the active rig, independent of glove or finger curl.
        Vector3 inward=default;
        float slope=0f;
        foreach(var visual in _motionHandVisuals){
            if(visual.Right!=hand.Right || !visual.HasNativePalmFrame || !visual.PoseRenderer ||
               !visual.PoseRenderer.gameObject.activeInHierarchy)continue;
            var palm=visual.PoseRenderer.transform;
            var grip=palm.TransformDirection(.9396926f*visual.NativePalmAlong+.3420201f*visual.NativePalmNormal);
            float forward=Vector3.Dot(grip,direction);
            if(forward>.52f){
                var cross=grip-direction*forward;
                slope=Mathf.Min(.34f,cross.magnitude/forward);
                inward=cross.normalized;
            }
            break;
        }
        // Broad phase encloses the swept area. The narrow phase below tests
        // each candidate separately, including the hemispherical end caps.
        float extension=Mathf.Min(DistanceReach.MaxPalmShift,slope*DistanceReach.MaxAlong);
        var shift=inward*(extension*.5f);
        int count=Physics.OverlapCapsuleNonAlloc(origin+shift+direction*DistanceReach.MinAlong,
            origin+shift+direction*DistanceReach.MaxAlong,
            DistanceReach.Radius+extension*.5f,hits,ReachLayers,QueryTriggerInteraction.Ignore);
        if(count==hits.Length)return null;
        float score=float.PositiveInfinity,nearest=float.PositiveInfinity;
        var previous=ReachFor(hand).Target;
        for(int i=0;i<count;i++){
            var collider=hits[i];
            if(!collider)continue;
            var item=collider.GetComponentInParent<GearItem>();
            if(!item || item.gameObject==chosen || item.NonInteractive)continue;
            var delta=collider.bounds.center-origin;
            float along=Vector3.Dot(direction,delta);
            if(along<=0f || along>DistanceReach.Limit)continue;
            float distance=delta.magnitude;
            var side=delta-direction*along;
            float lateral=DistanceReach.Corridor(along,side.sqrMagnitude,Vector3.Dot(side,inward),slope);
            bool selected=previous==item.gameObject;
            if(!DistanceReach.Better(lateral,distance,score,nearest,selected))continue;
            if(!ReachRay(origin,delta.normalized,distance+.015f,out var surface,vessel:handTrial && item.m_CookingPotItem) ||
                surface.collider.GetComponentInParent<GearItem>()!=item ||
                !EligibleReachGear(hand,anchor,eye,surface,item,out var marker))continue;
            chosen=item.gameObject;
            point=surface.point;
            markerPoint=marker;
            score=DistanceReach.Score(lateral,distance,selected);
            nearest=distance;
        }
        return chosen;
    }

    private bool VisibleReachSurface(Transform anchor,Transform eye,RaycastHit hit,out RaycastHit visible,bool vessel=false)
    {
        visible=default;
        var sight=hit.point-eye.position;
        if(!DistanceReach.Eligible(Vector3.Distance(anchor.position,hit.point),sight.magnitude,
            DirectHandInteractionSurfaceDistance+vrPrefs.ReachExtra) ||
            Vector3.Dot(eye.forward,sight.normalized)<=0f)return false;
        return ReachRay(eye.position,sight.normalized,sight.magnitude+.025f,out visible,vessel:vessel);
    }

    private bool EligibleReachGear(PhysicalHandGrabState hand,Transform anchor,Transform eye,
        RaycastHit hit,GearItem gear,out Vector3 markerPoint)
    {
        markerPoint=default;
        if(!gear || hand.TouchingItemId!=0 || gear.NonInteractive ||
            IsGearOwnedByEitherVrHand(gear) || !VisibleReachSurface(anchor,eye,hit,out var visible,handTrial && gear.m_CookingPotItem) ||
            visible.collider.GetComponentInParent<GearItem>()!=gear)return false;
        var pull=hit.point-anchor.position;
        if(!ReachRay(anchor.position,pull.normalized,pull.magnitude,out var obstruction,allowEmpty:true,vessel:handTrial && gear.m_CookingPotItem) ||
            (obstruction.collider && obstruction.collider.GetComponentInParent<GearItem>()!=gear))return false;
        if(gear.m_InPlayerInventory || gear.m_CantDropItem || gear.IsAttachedToPlacePoint() ||
           !gear.AllowedInInventory() || IsInvalidLooseGearHoverTarget(gear.gameObject) ||
           IsDirectVrToolCandidate(gear) || ShouldAutoNativeEquipFromVrGrab(gear) ||
           (gear.m_CookingPotItem && !LooseVesselInReach(gear)) ||
           gear.m_ArrowItem || gear.m_GunItem || gear.m_BowItem ||
           gear.m_TorchItem || gear.m_FlareItem || gear.m_FlashlightItem || gear.m_KeroseneLampItem ||
           gear.m_StoneItem || gear.m_NoiseMakerItem || PrecisionRound(gear) ||
           DoorBetweenPlayerAndGear(gear) || !TryGetGearWorldVisualBounds(gear,out var bounds) ||
           bounds.size.sqrMagnitude>.75f*.75f)return false;
        // CanInteract is a cached native flag. At load the same active loose
        // item can have it clear until the first ordinary hover. Let the game
        // initialise it only after the two sight lines and ownership checks.
        if(!gear.CanInteract){
            var player=GameManager.GetPlayerTransform();
            if(!player || gear.transform.IsChildOf(player))return false;
            var now=Time.unscaledTime;
            var id=gear.GetInstanceID();
            if(reachRetry.TryGetValue(id,out var retry) && now<retry)return false;
            if(reachRetry.Count>=48)reachRetry.Clear();
            reachRetry[id]=now+.65f;
#if !WINTERMUTE
            gear.InitializeInteraction();
#endif
            if(!gear.CanInteract || gear.NonInteractive)return false;
        }
        if(!IsPhysicalGrabCandidate(gear,0))return false;
        // The pickup helper can extend below the visible model. Keep the
        // real contact for the grip and draw the cue on the visible face.
        var towardEye=(eye.position-bounds.center).normalized;
        markerPoint=bounds.center+towardEye*Vector3.Dot(bounds.extents,
            new Vector3(Mathf.Abs(towardEye.x),Mathf.Abs(towardEye.y),Mathf.Abs(towardEye.z)));
        return true;
    }

    private GameObject ReachTarget(PhysicalHandGrabState hand,Transform anchor,out Vector3 point,out Vector3 markerPoint,
        bool containerOnly=false)
    {
        point=markerPoint=default;
        if(!vrPrefs.DistanceGrab || viewOnly || !_sessionStarted || !_sessionFocused ||
            !_xrWorldCamera || !anchor || !IsFreeInteractionHand(hand) || hand.NativeReleasePending ||
            !(hand.Right?_rightControllerTracked:_leftControllerTracked) || _containerPreview!=null ||
            _titleActive || afterLife || _p5LoadingPresentationActive || _inspectModeActive ||
            _calibrationHand!=null || HandRadialOwnsOverlay || HasEncounterControl ||
            IsModalWorldInteractionUiActive())return null;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.IsActionInProgress || IsNativeSurvivalPlacement(pm))return null;
        var mode=pm.GetControlMode();
        Transform vehicle=null;
        if(mode==PlayerControlMode.InVehicle){
            var car=GameManager.GetPlayerInVehicle();
            if(!car || !car.IsInside() || car.IsTransitioning || !car.m_VehicleDoorUsed)return null;
            vehicle=car.m_VehicleDoorUsed.transform;
            while(vehicle && !vehicle.name.StartsWith("ENCAMPMENT_Car",System.StringComparison.OrdinalIgnoreCase))
                vehicle=vehicle.parent;
            if(!vehicle)return null;
        }else if(mode!=PlayerControlMode.Normal)return null;

        var aim=EditingAim(hand.Right);
        if(!aim || !ReachRay(aim.position,aim.forward,DistanceReach.Limit,out var hit,true))return null;
        var eye=_xrWorldCamera.transform;
        if(!hit.collider)
            return vehicle || containerOnly ? null : AimForLooseItem(hand,anchor,aim,eye,out point,out markerPoint);
        point=markerPoint=hit.point;
        var gear=vehicle || containerOnly?null:hit.collider.GetComponentInParent<GearItem>();
        if(gear)
            return EligibleReachGear(hand,anchor,eye,hit,gear,out markerPoint)?gear.gameObject:null;

        var box=hit.collider.GetComponentInParent<Container>();
        if(!box && !vehicle && !containerOnly)
            return AimForLooseItem(hand,anchor,aim,eye,out point,out markerPoint);
        if(!box || !VisibleReachSurface(anchor,eye,hit,out var visible))return null;
        if(vehicle && !box.transform.IsChildOf(vehicle))return null;
        if(visible.collider.GetComponentInParent<Container>()!=box || box.m_IsCorpse ||
#if !WINTERMUTE
           box.m_IsAnimating || box.IsLocked() || !IsLiveInteractionCandidate(box.gameObject) ||
#else
           box.m_OpenInProgress || box.m_SearchInProgress || box.IsLocked() || !IsLiveInteractionCandidate(box.gameObject) ||
#endif
           IsOwnedContainerInteractionTarget(box.gameObject) ||
           ResolveInteractionCandidateFromCollider(hit.collider,anchor)!=box.gameObject)return null;
        return box.gameObject;
    }

    private GameObject ReachContainer(PhysicalHandGrabState hand,Transform anchor,out float score)
    {
        score=float.PositiveInfinity;
        if(!vrPrefs.DistanceGrab)return null;
        try{
            var target=ReachTarget(hand,anchor,out var point,out _,containerOnly:true);
            if(!target)return null;
            score=Vector3.Distance(point,anchor.position);
            return target;
        }catch{return null;}
    }

    private GearItem TryDistanceGrab(PhysicalHandGrabState hand,Transform anchor)
    {
        if(!vrPrefs.DistanceGrab)return null;
        try{
            var target=ReachTarget(hand,anchor,out var point,out _);
            var gear=target?target.GetComponent<GearItem>():null;
            if(!gear)return null;
            var state=ReachFor(hand);
            state.Start=gear.transform.position;
            state.PullStartPhase=state.Target==target?Mathf.Clamp01((Time.unscaledTime-state.SelectedAt)*2f):0f;
            state.Rotation=gear.transform.rotation;
            state.Flight=default;
            state.Duration=-1f;
            hand.HoveredContact=point;
            state.Item=gear;
            return gear;
        }catch{return null;}
    }

    private bool PullingItem(PhysicalHandGrabState hand)
    {
        var state=ReachFor(hand);
        return state.Item && state.Item==hand.HeldItem;
    }

    private bool FollowDistanceGrab(PhysicalHandGrabState hand,ref Vector3 position,ref Quaternion rotation)
    {
        var state=ReachFor(hand);
        if(!state.Item || hand.HeldItem!=state.Item){state.Item=null;return false;}
        // The first follow already includes the receiving pose and calibration.
        if(state.Duration<0f){
            state.Duration=DistanceReach.Duration(Vector3.Distance(state.Start,position),
                Quaternion.Angle(state.Rotation,rotation));
            state.Flight.Start(Time.frameCount,state.Duration);
        }
        float blend=state.Flight.Tick(Time.frameCount,Time.unscaledDeltaTime);
        if(blend>=1f){
            state.Item=null;
            PulseControllerHaptics(hand.Right,.26f,.045f);
            return false;
        }
        position=Vector3.Lerp(state.Start,position,blend);
        rotation=Quaternion.Lerp(state.Rotation,rotation,blend);
        return true;
    }

    private void ClearReach()
    {
        reachLeft.Item=reachRight.Item=null;
        reachRetry.Clear();
        ClearReachMarkers();
    }

    private void ClearReachMarkers()
    {
        foreach(var state in new[]{reachLeft,reachRight}){
            state.Target=null;
            DestroyRing(state);
            if(state.Fading!=null)DestroyRing(state.Fading);
            state.Fading=null;
            state.PreviousTarget=null;
        }
        if(ringAtlas)Object.Destroy(ringAtlas);
        ringAtlas=null;
    }

    private static void DestroyRing(ReachHand ring)
    {
        if(ring.Marker)Object.Destroy(ring.Marker);
        if(ring.Ink)Object.Destroy(ring.Ink);
        ring.Ink=null;
        ring.Tile=-1;
        ring.Marker=null;
        ring.Renderer=null;
    }

    private void FadePreviousRing(ReachHand state,GameObject target,float now)
    {
        // During A -> B -> A, remember A before reusing its fading renderer
        // for B. A short reversal should not restart at a tiny point.
        float resume=target && target==state.PreviousTarget
            ?DistanceReach.Resume(state.PreviousPhase,now-state.FadeStarted):0f;
        var resumeLocal=state.PreviousLocal;
        if(state.Target && state.Target!=target && state.Marker && state.Marker.activeSelf){
            var old=state.Fading??=new ReachHand();
            if(!old.Marker)MakeReachMarker(old);
            state.PreviousTarget=state.Target;
            state.PreviousLocal=state.MarkerLocal;
            state.PreviousPhase=DistanceReach.Focus(0f,now-state.SelectedAt,true);
            state.FadeStarted=now;
        }
        var fade=state.Fading;
        if(fade==null || !fade.Marker)return;
        float phase=DistanceReach.Resume(state.PreviousPhase,now-state.FadeStarted);
        bool returning=state.PreviousTarget && state.PreviousTarget==target && phase>0f;
        if(resume>0f){
            state.Target=target;
            state.SelectedAt=now-resume*.5f;
            state.MarkerLocal=resumeLocal;
        }
        bool show=state.PreviousTarget && !returning && phase>0f;
        if(show){
            var eye=_xrWorldCamera.transform;
            var point=state.PreviousTarget.transform.TransformPoint(state.PreviousLocal);
            fade.Marker.transform.SetPositionAndRotation(point+(eye.position-point).normalized*.009f,eye.rotation);
            float size=Mathf.Clamp(Vector3.Distance(eye.position,point)*.082f,.044f,.105f);
            fade.Marker.transform.localScale=Vector3.one*(size*DistanceReach.RingSize(phase));
            PaintRing(fade,phase,Mathf.Min(1f,phase*3f));
        }
        if(fade.Marker.activeSelf!=show)fade.Marker.SetActive(show);
        if(!show)state.PreviousTarget=null;
    }

    private void ShowReach(PhysicalHandGrabState hand,Transform anchor,GameObject near)
    {
        var state=ReachFor(hand);
        Vector3 point=default;
        bool showMarker=vrPrefs.DistanceGrab && vrPrefs.ShowInteractionDot && _sessionFocused &&
            !hand.CarryingPack && (satchel==null || !anchor || FindPocket(satchel,anchor.position)<0) &&
            _xrWorldCamera && !_menuWasOpen && (hand.Right?_rightControllerTracked:_leftControllerTracked);
        bool pulling=showMarker && PullingItem(hand) && state.Duration>0f;
        // A bunk's volume extends over adjacent loot. Bed is a Trigger action.
        // Match the Grip path here while keeping every physical pickup and
        // both line-of-sight checks in ReachTarget authoritative.
        if(showMarker && near && hand.TouchingItemId==0 && near.GetComponentInParent<Bed>() &&
           !near.GetComponentInParent<GearItem>())near=null;
        // Containers have their own native interaction text and hold indicator.
        var target=pulling?state.Item.gameObject:
            (near || !showMarker?null:ReachTarget(hand,anchor,out _,out point));
        float now=Time.unscaledTime;
        if(showMarker && !hand.HeldItem && !near && !IsModalWorldInteractionUiActive())
            FadePreviousRing(state,target,now);
        else{
            state.PreviousTarget=null;
            if(state.Fading?.Marker && state.Fading.Marker.activeSelf)state.Fading.Marker.SetActive(false);
        }
        if(!target || target.GetComponent<Container>() ||
            (pulling && state.PullStartPhase==0f)){
            if(state.Marker && state.Marker.activeSelf)state.Marker.SetActive(false);
            state.Target=null;
            return;
        }
        if(!state.Marker)MakeReachMarker(state);
        if(target!=state.Target){
            state.Target=target;
            state.SelectedAt=now;
            if(pulling)state.MarkerLocal=Vector3.zero;
        }
        if(pulling)point=target.transform.TransformPoint(state.MarkerLocal);
        else state.MarkerLocal=target.transform.InverseTransformPoint(point);

        float travel=pulling?state.Flight.Phase:0f;
        float phase=pulling?DistanceReach.PullPhase(state.PullStartPhase,travel):Mathf.Clamp01((now-state.SelectedAt)*2f);
        float alpha=pulling?DistanceReach.PullOpacity(travel):DistanceReach.Blend(now-state.SelectedAt,.06f);
        PaintRing(state,phase,alpha);
        var eye=_xrWorldCamera.transform;
        float size=Mathf.Clamp(Vector3.Distance(eye.position,point)*.082f,.044f,.105f);
        size*=DistanceReach.RingSize(pulling?state.PullStartPhase:phase);
        if(pulling)size*=1f+.17f*DistanceReach.Blend(travel,.6f);
        var t=state.Marker.transform;
        t.SetPositionAndRotation(point+(eye.position-point).normalized*.009f,eye.rotation);
        t.localScale=Vector3.one*size;
        if(!state.Marker.activeSelf)state.Marker.SetActive(true);
    }

    private static void PaintRing(ReachHand state,float phase,float alpha)
    {
        if(state.Continuous){
            state.Ink.SetVector("_Surface",new Vector4(DistanceReach.RingWidth(phase),
                .46f*DistanceReach.RingGap(phase),alpha,0f));
            return;
        }
        int tile=Mathf.RoundToInt(phase*(RingFrames-1));
        if(tile!=state.Tile){
            state.Tile=tile;
            state.Ink.mainTextureOffset=new Vector2((tile%RingColumns)/(float)RingColumns,(tile/RingColumns)/(float)(RingFrames/RingColumns));
        }
        state.Ink.color=new Color(1f,1f,1f,alpha);
    }

    private void DrawReach()
    {
        if(reachFault)return;
        if(!vrPrefs.DistanceGrab && !reachLeft.Marker && !reachRight.Marker)return;
        try{
            ShowReach(_leftPhysicalGrab,_leftControllerAnchor,_leftHandInteractionTarget);
            ShowReach(_rightPhysicalGrab,_rightControllerAnchor,_rightHandInteractionTarget);
            if(reachLeft.Target && reachLeft.Target==reachRight.Target)reachLeft.Marker.SetActive(false);
            HideSharedFade(reachLeft,reachRight,true);
            HideSharedFade(reachRight,reachLeft,false);
        }catch(Exception e){
            reachFault=true;
            ClearReachMarkers();
            LoggerInstance.Warning("Optional distance marker unavailable: "+e.Message);
        }
    }

    private static void HideSharedFade(ReachHand state,ReachHand other,bool preferOther)
    {
        if(state.PreviousTarget && (state.PreviousTarget==other.Target ||
            (other.Item && state.PreviousTarget==other.Item.gameObject) ||
            (preferOther && state.PreviousTarget==other.PreviousTarget))){
            state.PreviousTarget=null;
            state.Fading.Marker.SetActive(false);
        }
    }

    private static Texture2D CreateRingAtlas()
    {
        int width=RingPixels*RingColumns;
        int height=RingPixels*(RingFrames/RingColumns);
        var pixels=new Color32[width*height];
        // Cache the stroke masks once. The two hands may run at different phases.
        for(int y=0;y<RingPixels;y++)for(int x=0;x<RingPixels;x++){
            float a=x-47.5f,b=y-47.5f;
            float radius=Mathf.Sqrt(a*a+b*b);
            if(radius>42f)continue;
            float segment=Mathf.Abs(Mathf.Cos(4f*Mathf.Atan2(b,a)));
            for(int i=0;i<RingFrames;i++){
                float phase=i/(float)(RingFrames-1);
                float inner=38f*(1f-DistanceReach.RingWidth(phase));
                float cut=.46f*DistanceReach.RingGap(phase);
                float stroke=Mathf.Min(38f-radius,radius-inner);
                float arc=cut>0f?(segment-cut)*8f:8f;
                float edge=Mathf.Min(stroke,arc);
                float rim=Mathf.Clamp01(edge+.5f);
                float shade=Mathf.Clamp01(edge+2.35f);
                int ix=x+RingPixels*(i%RingColumns);
                int iy=y+RingPixels*(i/RingColumns);
                pixels[iy*width+ix]=new Color32((byte)(11+225*rim),(byte)(20+226*rim),
                    (byte)(29+226*rim),(byte)(shade*(215f+34f*rim)));
            }
        }
        var texture=new Texture2D(width,height,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        return texture;
    }

    private void MakeReachMarker(ReachHand state)
    {
        var shader=TitleRoom.PresentationShader;
        state.Continuous=shader && shader.isSupported;
        if(state.Continuous){
            state.Ink=new Material(shader){renderQueue=3100};
            state.Ink.SetFloat("_Kind",30);
            state.Ink.SetFloat("_Src",5);
            state.Ink.SetFloat("_Dst",10);
            state.Ink.SetFloat("_Write",0);
            state.Ink.SetFloat("_Faces",0);
        }else{
            shader=Shader.Find("Unlit/Transparent")??Shader.Find("UI/Default");
            if(!shader)throw new InvalidOperationException("No transparent shader");
            if(!ringAtlas)ringAtlas=CreateRingAtlas();
            state.Ink=new Material(shader){mainTexture=ringAtlas,renderQueue=3100};
            state.Ink.mainTextureScale=new Vector2(1f/RingColumns,RingColumns/(float)RingFrames);
        }
        var obj=state.Marker=GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name="TLDVR-DistanceTarget";
        obj.layer=VrUiLayer;
        var collider=obj.GetComponent<Collider>();
        if(collider){collider.enabled=false;Object.Destroy(collider);}
        state.Renderer=obj.GetComponent<MeshRenderer>();
        state.Renderer.sharedMaterial=state.Ink;
    }
}
