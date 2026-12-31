#if !WINTERMUTE
using Il2Cpp;
using Il2CppTLD.Trader;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One authored skinned receiver. Never spawn a second inventory item.
    private sealed class Handset
    {
        public TraderRadio Station;
        public Transform Mic, Switch;
        public readonly Transform[] Links=new Transform[17];
        public readonly Vector3[] Rest=new Vector3[18];
        public readonly Quaternion[] Twist=new Quaternion[18];
        public Vector3 Home;
        public Quaternion Facing, SwitchRest;
        public float Length;
        public PhysicalHandGrabState Hand;
        public bool Moving,Exiting;
        public float AwaySince=-1f;
        public Vector3 PickupLocal,AnchorOffset;
        public Quaternion AnchorRotation;
        public float Picked;
        public void Dock()
        {
            Hand=null;
            if(Moving && Mic!=null){
                for(int i=0;i<17;i++)if(Links[i]!=null){
                    Links[i].localPosition=Rest[i];Links[i].localRotation=Twist[i];
                }
                Mic.localPosition=Rest[17];Mic.localRotation=Twist[17];
            }
            Moving=false;
        }
    }

    // With two valid hands the selected native IInteraction can still be
    // the other hand's target at the moment the trigger goes down. Forward
    // this single press only to the same radio and only while still held.
    private TraderRadio waitingSwitch;
    private bool switchRight;
    private float switchUntil;
    private bool RadioPressReady(GameObject target,bool right)
    {
        if(target!=null){
            waitingSwitch=null;
            var other=right?_leftHandInteractionTarget:_rightHandInteractionTarget;
            if(other==null || other==target)return true;
            var radio=target.GetComponentInParent<TraderRadio>();
            if(radio==null)return true;
            waitingSwitch=radio;
            switchRight=right;
            switchUntil=Time.unscaledTime+.25f;
        }
        var pending=waitingSwitch;
        if(!pending)return false;
        var held=switchRight?_rightWorldInteractionTriggerLatched:_leftWorldInteractionTriggerLatched;
        var hand=switchRight?_rightPhysicalGrab:_leftPhysicalGrab;
        var owner=switchRight?_rightHandInteractionTarget:_leftHandInteractionTarget;
        if(!held || !IsFreeInteractionHand(hand) || !_sessionFocused || !owner ||
            owner.GetComponentInParent<TraderRadio>()!=pending || Time.unscaledTime>switchUntil ||
            !pending.isActiveAndEnabled || _playerManager==null){
            waitingSwitch=null;
            return false;
        }
        var active=GameManager.GetPlayerManagerComponent()?.ActiveInteraction;
        if(active==null || active.Pointer!=pending.Pointer)return false;
        waitingSwitch=null;
        return true;
    }

    private Handset handset;
    private bool AtVrRadio => _sessionStarted && !_titleActive && talkStation && talkStation.isActiveAndEnabled && TraderRadio.s_IsOnRadio;
    private void LeaveHandset()
    {
        var old=handset;handset=null;
        if(old==null)return;
        old.Dock();
        if(old.Switch!=null)old.Switch.localRotation=old.SwitchRest;
    }
    private bool BindHandset(TraderRadio radio)
    {
        if(radio==null || !radio.isActiveAndEnabled)return false;
        if(handset!=null && handset.Station==radio && handset.Mic!=null)return true;
        LeaveHandset();
        var h=new Handset{Station=radio};
        var bones=radio.GetComponentsInChildren<Transform>(true);
        h.Mic=bones.FirstOrDefault(b=>b.name=="Survival_TraderRadio:HandMic");
        h.Switch=bones.FirstOrDefault(b=>b.name=="Survival_TraderRadio:PowerSwitch");
        if(h.Mic==null || h.Switch==null)return false;
        h.SwitchRest=h.Switch.localRotation;
        h.Home=radio.transform.InverseTransformPoint(h.Mic.position);
        h.Facing=Quaternion.Inverse(radio.transform.rotation)*h.Mic.rotation;
        var bone=h.Mic;
        for(int i=17;i>=0;i--){
            if(bone==null)return false;
            if(i<17){
                if(bone.name!=$"Survival_TraderRadio:Cord_{i+1:00}")return false;
                h.Links[i]=bone;
            }
            h.Rest[i]=bone.localPosition;h.Twist[i]=bone.localRotation;
            if(i>0)h.Length+=Vector3.Distance(bone.position,bone.parent.position);
            bone=bone.parent;
        }
        if(h.Length<.25f || h.Length>1.5f)return false;
        handset=h;
        return true;
    }

    private static bool PowerRadio(TraderRadio __instance,ref bool __result)
    {
        var vr=Instance;
        if(vr?._sessionStarted!=true || !vr._sessionFocused || vr._titleActive ||
            __instance==null || !__instance.CanContactTrader())return true;
        if(TraderRadio.s_IsOnRadio || vr.pendingRadioAction!=null){__result=false;return false;}
        try{
            if(!vr.BindHandset(__instance))return true;
            var h=vr.handset;
            // Let this exact switch press continue into the game's own transaction.
            // Neither holding the receiver nor lifting it again is a precondition.
            h.Exiting=false; h.AwaySince=-1;
            vr.talkStation=__instance;
            vr.PulseControllerHaptics(h.Hand!=vr._rightPhysicalGrab,.23f,.044f);
            vr.LoggerInstance.Msg("VR radio switch: native call, held="+(h.Hand!=null));
            return true;
        }catch(Exception e){vr.LeaveHandset();vr.LoggerInstance.Warning("Keeping native microphone: "+e.Message);return true;}
    }

    private void CupReceiver(MotionHandVisual visual,Transform controller,float curl){
        var h=handset;
        if(!h.Mic || visual?.HasNativePalmFrame!=true || !visual.PoseRenderer)return;
        // The controller drives both rotations. Close the hand round the
        // housing without pulling the microphone across the table.
        var face=controller.position+controller.rotation*h.AnchorOffset;
        var basis=controller.rotation*h.AnchorRotation;
        var palm=visual.PoseRenderer.transform.TransformPoint(visual.NativePalmWrist
            +visual.NativePalmAlong*visual.NativePalmLength+visual.NativePalmNormal*.035f);
        var q=Quaternion.Inverse(basis)*(palm-face);
        var pad=new Vector3(Mathf.Clamp(q.x,-.013f,.018f),Mathf.Clamp(q.y,-.002f,.006f),Mathf.Clamp(q.z,-.008f,.008f));
        visual.HandObject.transform.position+=basis*Vector3.ClampMagnitude(pad-q,.036f)*curl;
    }

    private bool UseHandset(PhysicalHandGrabState hand, Transform anchor, MotionButtonState grip)
    {
        if(handset?.Hand==hand)return true;
        if(!grip.PressedThisFrame || HandOwnsItem(hand) || !_sessionFocused)return false;
        try{
            if(handset==null){
                var nearby=_hoverTarget?.GetComponentInParent<TraderRadio>();
                if(nearby==null){
                    foreach(var hit in Physics.OverlapSphere(anchor.position,.39f,~0,QueryTriggerInteraction.Collide)){
                        nearby=hit.GetComponentInParent<TraderRadio>();if(nearby!=null)break;
                    }
                }
                if(!BindHandset(nearby))return false;
            }
            var h=handset;
            if(h.Mic==null || h.Hand!=null)return false;
            // Pick only at the case. The centre of the shell lies on HandMic,
            // not 36 mm towards the coil. Test the anatomical palm first.
            var palm=ReceivingPalm(hand);
            var local=Quaternion.Inverse(h.Mic.rotation)*((palm??anchor.position)-h.Mic.position);
            var face=new Vector3(Mathf.Clamp(local.x,-.039f,.046f),Mathf.Clamp(local.y,-.014f,.016f),Mathf.Clamp(local.z,-.024f,.024f));
            var reach=palm.HasValue?.052f:.079f;
            if((local-face).sqrMagnitude>reach*reach)return false;
            h.PickupLocal=h.Station.transform.InverseTransformPoint(h.Mic.position);
            // Preserve the receiver pose at the instant of contact, including re-grabs.
        var inverse=Quaternion.Inverse(anchor.rotation);
        h.AnchorOffset=inverse*(h.Mic.position-anchor.position);
        h.AnchorRotation=inverse*h.Mic.rotation;
        h.Hand=hand;h.Picked=Time.unscaledTime;
            hand.GripIntentUntil=0;
            ClearPhysicalGrabHover(hand);
            PulseControllerHaptics(hand.Right,.26f,.045f);
            LoggerInstance.Msg($"VR radio receiver right={hand.Right}, cable={h.Length:F3}");
            return true;
        }catch(Exception e){LeaveHandset();LoggerInstance.Warning("Receiver unavailable: "+e.Message);return false;}
    }

    // A deliberate release just above the desk can leave the actual
    // receiver there. Only probe on release, never pull a loose prop into
    // the radio rig, and don't suspend the receiver beyond a table edge.
    private static bool RestReceiver(Handset h)
    {
        var root=h.Station.transform;
        var home=root.TransformPoint(h.Home);
        var p=h.Mic.position;
        if(!h.Moving || Mathf.Abs(p.y-home.y)>.135f)return false;
        var q=root.rotation*h.Facing;
        p.y=home.y;
        if((home-p).sqrMagnitude<.075f*.075f || (h.Links[0].position-p).magnitude>h.Length*1.95f)return false;
        var center=p-q*Vector3.forward*.036f;
        bool Supported(Vector3 at,out float level)
        {
            level=0;
            if(!Physics.Raycast(at+Vector3.up*.085f, Vector3.down, out var hit,.19f,
               Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
               hit.normal.y<.96f || hit.rigidbody!=null ||
               hit.collider.GetComponentInParent<GearItem>()!=null ||
               hit.collider.GetComponentInParent<TraderRadio>()!=null)return false;
            level=hit.point.y;
            return true;
        }
        if(!Supported(center,out float desk) || desk>home.y+.012f)return false;
        for(int i=0;i<4;i++){
            var corner=center+q*new Vector3((i&1)==0?-.029f:.029f,0,(i&2)==0?-.055f:.055f);
            if(!Supported(corner,out float y) || Mathf.Abs(desk-y)>.009f)return false;
        }
        // Keep the authored clearance above the station's work surface.
        if(Supported(home-q*Vector3.forward*.036f,out float baseY))
            p.y=desk+Mathf.Clamp(home.y-baseY,.012f,.070f);
        else p.y=desk+.025f;
        h.Hand=null;
        PlaceReceiver(h,p,q);
        return true;
    }

    private void FollowHandset()
    {
        var h=handset;
        if(h==null)return;
        if(_titleActive || !_sessionStarted || !h.Station || !h.Station.isActiveAndEnabled || !h.Mic || !_xrWorldCamera){
            LeaveHandset();return;
        }
        bool active=AtVrRadio && talkStation==h.Station;
        if(h.Switch!=null)h.Switch.localRotation=h.SwitchRest*Quaternion.Euler(active?31:0,0,0);
        if(!_sessionFocused || Time.timeScale<=0 || GameManager.m_IsPaused || _menuWasOpen){h.AwaySince=-1;return;}
        if(Vector3.ProjectOnPlane(h.Station.transform.position-_xrWorldCamera.transform.position,Vector3.up).sqrMagnitude>2.65f*2.65f){
            if(!active){LeaveHandset();return;}
            if(h.AwaySince<0)h.AwaySince=Time.unscaledTime;
            if(!h.Exiting && pendingRadioAction==null && Time.unscaledTime-h.AwaySince>.42f){
                var state=h.Station.m_CurrentState;
                if(state==TraderRadio.RadioState.ShowingMain || state==TraderRadio.RadioState.ShowingConversations ||
                   state==TraderRadio.RadioState.ShowingCancel){
                    h.Exiting=true;
                    h.Dock();ClearRadioChoices();h.Station.ExitTraderDialogue();
                    LoggerInstance.Msg("VR radio left range: native hangup");
                }
            }
            return;
        }
        h.AwaySince=-1;
        if(h.Hand==null)return;
        bool right=h.Hand.Right;
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        if(!anchor || !(right?_rightControllerTracked:_leftControllerTracked) || HandOwnsItem(h.Hand)){
            h.Dock();return;
        }
        if(!(right?_rightGripButton:_leftGripButton).Held){
            if(!RestReceiver(h))h.Dock();
            return;
        }
        
        var root=h.Station.transform;
        var a=h.Links[0].position;
        var home=root.TransformPoint(h.Home);
        var mix=Mathf.SmoothStep(0f,1f,(Time.unscaledTime-h.Picked)/.10f);
        var q=anchor.rotation*h.AnchorRotation;
        var from=root.TransformPoint(h.PickupLocal);
        var p=anchor.position+anchor.rotation*h.AnchorOffset;
        // Original spiral cord uncoils. Beyond the safe extension, leave the
        // receiver on its cradle. Never pull the player or the tracked hand.
        var maxLength=h.Length*1.95f;
        if((p-a).magnitude>maxLength+.095f){h.Dock();PulseControllerHaptics(right,.26f,.05f);return;}
        p=a+Vector3.ClampMagnitude(p-a,maxLength);
        PlaceReceiver(h,p,q);
        }

    private static void PlaceReceiver(Handset h,Vector3 p,Quaternion q)
    {
        var root=h.Station.transform;
        var a=h.Links[0].position;
        var home=root.TransformPoint(h.Home);
        var sag=Mathf.Min(.145f,Mathf.Max(0,h.Length*1.35f-Vector3.Distance(a,p))*.4f);
        h.Moving=true;
        var prev=a;
        for(int i=0;i<17;i++){
            float u=(i+1)/17f;
            var next=Vector3.Lerp(a,p,u)+root.forward*(.105f*u*(1-u)*4);
            next.y=Mathf.Max(home.y-.002f,next.y-sag*4*u*(1-u));
            var bone=h.Links[i];
            var dir=next-prev;
            var basis=root.rotation*h.Facing;
            var rot=Quaternion.FromToRotation(basis*h.Rest[i+1],dir)*basis;
            bone.SetPositionAndRotation(prev,rot);
            prev=next;
        }
        h.Mic.SetPositionAndRotation(p,q);
    }
}
#endif
