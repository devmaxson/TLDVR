using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Only the display and grasp are ours. TLD keeps the sole GearItem and
    // remains in its inspection until a real release or native PutBack.
    private Transform catchView;
    private Bounds catchBounds;
    private Vector3 catchCentre;
    private PhysicalHandGrabState iceHand;
    private GearItem catchGear;
    private int unsupportedPreview;
    private bool catchPending, catchPack, catchLost;
    private float catchAt, catchUntil;
    private Quaternion catchFacing;
    private Vector3 catchSeat;

    private static void InputManagerGetCatchPickupPostfix(ref bool __result)
    {
        var c=Instance;
        if(c?._sessionStarted==true && c.catchView!=null && c.IsIceCatch){
            var player=GameManager.GetPlayerManagerComponent();
            __result=c.catchPending && c._sessionFocused && player!=null && player.IsInspectModeActive()
                && c.catchGear!=null && player.GearItemBeingInspected()==c.catchGear
                && Time.unscaledTime<c.catchUntil;
            return;
        }
        InputManagerGetConfirmPressedPostfix(ref __result);
    }

    private void EndCatchView()
    {
        if (catchInfoStarted && _physicalItemInfoSource == PhysicalItemInfoSource.IceCatch) HidePhysicalItemInfo();
        catchInfoStarted = false;
        if(catchView!=null){
            catchView.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(catchView.gameObject);
            if(_inspectModeActive && _xrWorldCamera!=null)_xrWorldCamera.cullingMask|=1<<InspectGearLayer;
        }
        catchView=null;iceHand=null;catchGear=null;
        catchLeftWindow=catchRightWindow=0;
        catchPending=catchPack=catchLost=false;
    }

    private bool TouchCatch(bool right, out Vector3 sample)
    {
        sample=Vector3.zero;
        var visual=_motionHandVisuals.FirstOrDefault(h=>h.Right==right && IsGameObjectActive(h.HandObject));
        if(visual==null || visual.WorkingVertices==null)return false;
        var first=Vector3.zero;
        var total=Vector3.zero;
        int n=0;
        var span=0f;
        var toWorld=visual.HandObject.transform.localToWorldMatrix;
        var toFish=catchView.worldToLocalMatrix;
        var profile=HasRewardView?default:SectionsForFish(StockFishSource(catchGear.name).MeshName);
        var s=catchView.localScale;
        var margin=new Vector3(TrialStickTolerance/s.x,TrialStickTolerance/s.y,TrialStickTolerance/s.z);
        foreach(var index in visual.ContactVertexIndices){
            if((uint)index>=visual.WorkingVertices.Length)continue;
            var pt=toWorld.MultiplyPoint3x4(visual.WorkingVertices[index]);
            var local=toFish.MultiplyPoint3x4(pt);
            var section=HasRewardView?catchBounds:FishSection(profile,local.z);
            var d=local-section.center;
            var half=section.extents+margin;
            // Keep the grab off thin, detached fins and the empty bounds.
            if(Mathf.Abs(d.z)>half.z || d.x*d.x/(half.x*half.x)+d.y*d.y/(half.y*half.y)>1f)continue;
            total+=pt;
            if(n++==0)first=pt;
            span=Mathf.Max(span,(pt-first).sqrMagnitude);
        }
        if(n<PhysicalGrabMinimumContactSamples || span<PhysicalGrabMinimumContactSpan*PhysicalGrabMinimumContactSpan)return false;
        sample=total/n;
        return true;
    }

    private float catchLeftWindow,catchRightWindow;
    private void TryLiftCatch(bool right)
    {
        var button=right?_rightGripButton:_leftGripButton;
        ref var window=ref (right?ref catchRightWindow:ref catchLeftWindow);
        if(!button.Held || iceHand?.Right==right || !(right?_rightControllerTracked:_leftControllerTracked)){
            window=0;return;
        }
        if(button.PressedThisFrame)window=Time.unscaledTime+.36f;
        if(Time.unscaledTime>window)return;
        var physical=right?_rightPhysicalGrab:_leftPhysicalGrab;
        if(physical.HeldItem!=null || physical.NativeEquippedItem!=null)return;
        if(!TouchCatch(right,out var hit)){
            if(button.PressedThisFrame)LoggerInstance.Msg($"VR catch waiting for hand contact right={right}");
            return;
        }
        window=0;
        var h=new PhysicalHandGrabState(right){HeldItem=catchGear,PreviewScale=catchView.localScale};
        var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==right && IsGameObjectActive(v.HandObject));
        if(visual?.PoseRenderer==null || !visual.HasNativePalmFrame)return;
        var tracked=visual.PoseRenderer.transform;
        var inverse=Quaternion.Inverse(tracked.rotation);
        var original=inverse*catchView.rotation;
        var localHit=catchView.InverseTransformPoint(hit);
        // F8 overrides keep the same priority as on a physical pickup.
        if(GetGripCalibrationPose(catchGear,right,false)==null || !BindUtilityGrip(h,catchGear)){
            h.UtilityGrip=new UtilityGripBinding{Gear=catchGear,Hand=visual};
            SelectWorldHold(h,localHit,original);
        }
        if(GetGripCalibrationPose(catchGear,right,false)==null)RememberTouch(h,right?_rightControllerAnchor:_leftControllerAnchor,catchView);
        else h.UtilityGrip.Seating=new PickupBlend(Time.unscaledTime,.16f,localHit,inverse*(hit-tracked.position),original);
        iceHand=h;
        catchLost=false;
        PulseControllerHaptics(right,.18f,.035f);
        LoggerInstance.Msg($"VR catch grip {catchGear.name} right={right} nativeInventory={catchGear.m_InPlayerInventory}");
    }

    private void SeatCatch(GearItem gear,bool trade=false)
    {
        catchView=GearDisplay(gear,null,out catchBounds,out _,trade?null:StockFishSource(gear.name).MeshName);
        catchGear=gear;
        catchView.name=trade?"VR Trade reward":"VR Ice catch view";
        // ResetLocalScale uses this same prefab value on native inspection
        // exit. m_DefaultLocalScale can still be zero during inspection.
#if !WINTERMUTE
        var size=gear.GetDefaultLocalScale();
#else
        var size=gear.m_localScaleAtAwake;
#endif
        catchView.localScale=size.x>0 && size.y>0 && size.z>0?size:gear.transform.lossyScale;
        var eye=_xrWorldCamera.transform;
#if !WINTERMUTE
        Transform target=trade? InterfaceManager.GetPanel<Panel_ExchangeBox>()?.m_ExchangeBox?.transform : iceCatchOwner?.transform;
#else
        Transform target=iceCatchOwner?.transform;
#endif
        // Use the physical source even if the player turned away during the timer.
        var basePlayer=GameManager.GetPlayerTransform();
        var forward=Vector3.ProjectOnPlane(target!=null?target.position-eye.position:Vector3.zero,Vector3.up);
        if(forward.sqrMagnitude<.01f && target && basePlayer)
            forward=Vector3.ProjectOnPlane(target.position-basePlayer.position,Vector3.up);
        if(forward.sqrMagnitude<.01f)
            forward=basePlayer?Vector3.ProjectOnPlane(basePlayer.forward,Vector3.up):Vector3.forward;
        if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
        catchSeat=eye.position+forward.normalized*.47f-Vector3.up*.21f;
        catchFacing=Quaternion.LookRotation(forward,Vector3.up);
        catchAt=Time.unscaledTime;
        if(_sessionFocused){
            if(_leftControllerTracked)PulseControllerHaptics(false,.10f,.055f);
            if(_rightControllerTracked)PulseControllerHaptics(true,.10f,.055f);
        }
        LoggerInstance.Msg($"VR catch seat {gear.name} #{gear.GetInstanceID()} bounds={catchBounds.size} scale={catchView.localScale} inspect={gear.transform.lossyScale}");
    }

    private void MoveCatch(bool trade=false)
    {
        if(!trade)_xrWorldCamera.cullingMask&=~(1<<InspectGearLayer);
        if(catchPending){
            if(Time.unscaledTime<catchUntil)return;
            catchPending=false;iceHand=null;
            LoggerInstance.Warning("VR catch not accepted. Returning to inspection.");
        }
        if(iceHand==null){
            var q=trade?catchFacing:catchFacing*FishDisplayRotation(catchGear.name);
            var p=catchSeat-Vector3.up*Mathf.SmoothStep(.15f,0,(Time.unscaledTime-catchAt)/.32f);
            catchView.SetPositionAndRotation(p-q*Vector3.Scale(catchBounds.center,catchView.localScale),q);
        }
        if(_sessionFocused && !vrOpen && _calibrationHand==null && (trade || !IsGameObjectActive(_menuQuad))){
            TryLiftCatch(true);
            TryLiftCatch(false);
        }
        if(iceHand!=null){
            var right=iceHand.Right;
            var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
            if(anchor==null || !_sessionFocused || !(right?_rightControllerTracked:_leftControllerTracked)){
                catchLost=true;return;
            }
            if(!(right?_rightGripButton:_leftGripButton).Held){
                if(catchLost){iceHand=null;return;}
                catchPack=UpdateBackpackTarget(iceHand,anchor.position);
                catchPending=true;
                catchUntil=Time.unscaledTime+1.5f;
                LoggerInstance.Msg($"VR catch release backpack={catchPack}");
                return;
            }
            catchLost=false;
            UpdateBackpackTarget(iceHand,anchor.position);
            var p=anchor.position;
            var q=anchor.rotation;
            AlignUtilityGrip(iceHand,anchor,ref p,ref q);
            var cal=GetGripCalibrationPose(catchGear,right,false);
            if(cal!=null){p+=anchor.rotation*cal.Position;q*=Quaternion.Euler(cal.Euler);}
            catchView.SetPositionAndRotation(p,q);
        }
        catchCentre=catchView.TransformPoint(catchBounds.center);
    }

    private void FinishDelivery(bool trade)
    {
            catchPending=false; // never repeat Drop, even on a failed native drop
            if(!catchPack && catchView!=null && P5OwnsInventoryGear(catchGear) && !catchGear.m_CantDropItem){
                if(!trade)RestoreInspectGearRenderers();
                var pos=catchView.position;
                var rot=catchView.rotation;
                var loose=catchGear.Drop(1,playSound:false,stickToFeet:false,force:false);
                if(TryGetLiveGearItem(loose,out var live) && !live.m_InPlayerInventory){
                    live.gameObject.SetActive(true);
#if !WINTERMUTE
                    live.InitializeInteraction();
#endif
                    live.ToggleColliders(true);
                    NormalizeVrWorldGearScale(live);
                    NormalizeVrWorldGearColliders(live);
                    live.EnablePhysics();
                    live.transform.SetPositionAndRotation(pos,rot);
                    var body=live.GetComponent<Rigidbody>();
                    if(body!=null){
                        body.isKinematic=false;
                        body.detectCollisions=true;
                        body.useGravity=true;
                        body.constraints=RigidbodyConstraints.None;
                        body.position=pos;body.rotation=rot;
                        body.velocity=Vector3.zero;body.angularVelocity=Vector3.zero;
                        ApplyReleasedPhysicsProfile(live,body);
                        body.WakeUp();
                        RegisterReleasedGearGuard(live,body);
                    }
                    LoggerInstance.Msg($"VR catch world {live.name} #{live.GetInstanceID()} at {pos} scale={live.transform.lossyScale}");
                }
            }
    }

    private bool ProcessCatch()
    {
#if !WINTERMUTE
        if(ProcessReward())return false;
#endif
        if(catchPending && catchGear!=null && catchGear.m_InPlayerInventory){
            FinishDelivery(false);
            EndCatchView();
            return false;
        }
        var player=_inspectModeActive?GameManager.GetPlayerManagerComponent():null;
        if(player==null || !player.IsInspectModeActive() || _xrWorldCamera==null){
            if(catchView!=null)EndCatchView();
            return false;
        }
        if(player.m_IceFishingHole!=null)iceCatchOwner=player.m_IceFishingHole;
        var gear=IsIceCatch?player.GearItemBeingInspected():null;
        if(catchGear!=gear)EndCatchView();
        if(gear==null || gear.m_InPlayerInventory || StockFishSource(gear.name).MeshName==null)return false;
        if(catchView==null){
            if(gear.GetInstanceID()==unsupportedPreview)return false;
            try{SeatCatch(gear);}
            catch(Exception e){
                unsupportedPreview=gear.GetInstanceID();
                EndCatchView();
                LoggerInstance.Warning("Using native catch inspection for "+gear.name+": "+e.Message);
                return false;
            }
        }
        MoveCatch();
        return true;
    }
}
