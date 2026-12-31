using TLDVR.FullBodyTrial;
using UnityEngine;
using UnityEngine.XR;
using Object=UnityEngine.Object;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _swapTitleRoom,_turnNeutral,_lateHubFault,_hubBodyFault;
    private readonly VrTurn _turnHub=new();
    private TitleRoom _pendingRoom;
    private float _pendingSince;
    private void UpdateRoomSelection(){
        if(!_swapTitleRoom)return;
        _swapTitleRoom=false;
        _pendingRoom?.Dispose();
        _pendingRoom=new TitleRoom(TitleObject,msg=>LoggerInstance.Msg("VR-TITLE "+msg),VrRoom()==1,VrRoom()==2);
        _pendingRoom.WarmLight();_pendingSince=Time.realtimeSinceStartup;
    }
    private void UpdatePendingRoom(){
        var next=_pendingRoom;if(next==null)return;
        next.Animate(Time.realtimeSinceStartup);
        if(!next.Empty && (!next.Anchor || !next.Anchor.gameObject.activeSelf)){
            if(Time.realtimeSinceStartup-_pendingSince>20f){
                next.Dispose();_pendingRoom=null;LoggerInstance.Warning("VR-TITLE room switch timed out");
            }
            return;
        }
        StopTitleAudio();_titleAudioFault=false;
        var old=_art;_art=next;_pendingRoom=null;
        if(_rim)_rim.SetActive(!next.Empty);
        if(_titleEye)_titleEye.backgroundColor=next.Empty?Color.black:next.CaveSelected?new Color(.64f,.77f,.84f):new Color(.12f,.18f,.24f);
        if(old.Anchor){old.Anchor.gameObject.SetActive(false);Object.Destroy(old.Anchor.gameObject);}
        old.Dispose();
        LoggerInstance.Msg("VR-TITLE room switched "+VrRoom());
    }
    private void TurnInTitle(){
        if(!_titleAligned || !_sessionFocused || _titleOutside || _titleHit || _titleHeld || OptionUnderPointer ||
            !TryReadControllerPose(_rightControllerDeviceId,out _,out _) ||
            !TryGetNativeXrVector2(_rightControllerDeviceId,"Primary2DAxis",out var v)){
            _turnNeutral=false;_turnHub.Reset();return;
        }
        if(Mathf.Abs(v.x)<.3f && Mathf.Abs(v.y)<.45f)_turnNeutral=true;
        if(!_turnNeutral)return;
        float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
        float step=vrPrefs[7]==0?Mathf.Sign(v.x)*Mathf.InverseLerp(.21f,1,Mathf.Abs(v.x))*vrPrefs[1]*1.15f*dt:
            _turnHub.Advance(v.x,v.y,dt,vrPrefs[7],vrPrefs[8],vrPrefs[9]);
        if(step==0)return;
        var head=InputTracking.GetLocalPosition(XRNode.CenterEye);
        var pivot=_titleAxes*(head-_titleOrigin);
        _titleAxes=Quaternion.Euler(0,step,0)*_titleAxes;
        _titleOrigin=head-Quaternion.Inverse(_titleAxes)*pivot;
        ResetMenuPointerSmoothing();
    }
    // XR dispatches Application.onBeforeRender during title presentation.
    // Camera delegates are not guaranteed for the tracked stereo output.
    private int hubLate,hubUpdated,hubMoved,hubLateFrame=-1;
    private float hubMaxChange,hubMaxPosition;
    private void ArmHubTracking(){
        hubLate=hubUpdated=hubMoved=0;hubLateFrame=-1;
        hubMaxChange=hubMaxPosition=0;
    }
    private void StopHubTracking(){
        LoggerInstance.Msg(FormattableString.Invariant($"VR-TITLE tracking late={hubLate} revised={hubUpdated} turned={hubMoved} maxDeg={hubMaxChange:F3} maxMm={hubMaxPosition*1000:F3}"));
    }
    private bool ReadTitleHead(out Vector3 pos,out Quaternion rot){
        if(!TryGetPresentationHeadPose(out pos,out rot) || !float.IsFinite(pos.sqrMagnitude)
            || !(Quaternion.Dot(rot,rot) is >.9f and <1.1f))return false;
        rot=rot.normalized;
        return true;
    }
    private void RefreshTitleTracking(){
        if(_lateHubFault||!_titleAligned||!_titleEye||hubLateFrame==Time.frameCount)return;
        if(!ReadTitleHead(out var pos,out var rot))return;
        hubLateFrame=Time.frameCount;
        var t=_titleEye.transform;
        var point=TitleTrackingPoint(pos);
        var orientation=_titleAxes*rot;
        float delta=Quaternion.Angle(orientation,t.localRotation);
        float shift=Vector3.Distance(point,t.localPosition);
        hubLate++;
        if(delta>.05f || shift>.0001f)hubUpdated++;
        if(Quaternion.Angle(orientation,Quaternion.identity)>10)hubMoved++;
        hubMaxChange=Mathf.Max(hubMaxChange,delta);
        hubMaxPosition=Mathf.Max(hubMaxPosition,shift);
        t.SetLocalPositionAndRotation(point,orientation);
        if(!_sessionFocused)return;
        if(!_hadTitleHands || _titleOutside || _titleHandFault)return;
        for(int i=0;i<2;i++){
            var h=titleHands[i]; if(!h || !h.activeSelf)continue;
            if(!TryReadControllerPose(i==1?_rightControllerDeviceId:_leftControllerDeviceId,out var p,out var q))continue;
            if(!float.IsFinite(p.sqrMagnitude) || !(Quaternion.Dot(q,q) is >.9f and <1.1f))continue;
            h.transform.SetLocalPositionAndRotation(TitleTrackingPoint(p),
                _titleAxes*q.normalized*(i==1?RightHandGripRotationOffset:LeftHandGripRotationOffset));
        }
    }

    private sealed class HubFingers {
        internal SkinnedMeshRenderer Draw;
        internal TrialRig.NativeWrist Wrist;
        internal Vector3[] Open;
        internal Vector3[][] Grip,Index,Thumb;
        internal Vector3 Last=new(-1,-1,-1);
        private int[] avatarMarkers;
        private Quaternion[] inverseNeutral;
        private Vector3 lastAvatar=new(-1,-1,-1);

        private Vector3 Sample(int i, Vector3 values) =>
            Open[i]+Offset(Grip,i,values.x)+Offset(Index,i,values.y)+Offset(Thumb,i,values.z);

        private static Vector3 Offset(Vector3[][] frames,int i,float value)
        {
            float frame=Mathf.Clamp(value*MotionHandPoseSampleCount,0f,frames.Length-1);
            int k=Mathf.FloorToInt(frame);
            if(k==frames.Length-1)return frames[k][i];
            return Vector3.LerpUnclamped(frames[k][i],frames[k+1][i],frame-k);
        }

        internal bool BindAvatar(ActorHand hand)
        {
            if(hand.markers==null || hand.markers.Length!=45)return false;
            inverseNeutral=new Quaternion[15];
            for(int digit=0;digit<inverseNeutral.Length;digit++)
            {
                int n=digit*3;
                int a=hand.markers[n],b=hand.markers[n+1],c=hand.markers[n+2];
                if((uint)a>=(uint)Open.Length || (uint)b>=(uint)Open.Length || (uint)c>=(uint)Open.Length ||
                   Vector3.Cross(Open[b]-Open[a],Open[c]-Open[a]).sqrMagnitude<1e-14f)return false;
                inverseNeutral[digit]=Quaternion.Inverse(Triad(Open[a],Open[b],Open[c]));
            }
            avatarMarkers=hand.markers;
            return true;
        }

        internal void Retarget(Vector3 values, Quaternion[] fingers)
        {
            if((values-lastAvatar).sqrMagnitude<.00005f)return;
            lastAvatar=values;
            for(int digit=0;digit<fingers.Length;digit++)
            {
                fingers[digit]=Quaternion.identity;
                if(avatarMarkers==null)continue;
                int n=digit*3;
                var a=Sample(avatarMarkers[n],values);
                var b=Sample(avatarMarkers[n+1],values);
                var c=Sample(avatarMarkers[n+2],values);
                if(Vector3.Cross(b-a,c-a).sqrMagnitude>=1e-14f)
                    fingers[digit]=Triad(a,b,c)*inverseNeutral[digit];
            }
        }

        internal void Bend(Vector3 values){
            if((values-Last).sqrMagnitude<.00005f)return;
            Last=values;
            Draw.SetBlendShapeWeight(0,values.x*100f);
            Draw.SetBlendShapeWeight(1,values.y*100f);
            Draw.SetBlendShapeWeight(2,values.z*100f);
        }
    }
    private readonly HubFingers[] hubFingers=new HubFingers[2];
    private readonly Vector3[] hubCurl=new Vector3[2];
    private readonly float[] hubTrigger=new float[2];
    private TrialRig hubRig;
    private Wardrobe hubWear;
    private bool hubNativeHands,hubNativeFailed;
    private readonly Quaternion[][] hubDeltas={new Quaternion[15],new Quaternion[15]};
    private void ReleaseTitleBody(){
        hubRig?.Dispose();hubWear?.Dispose();hubRig=null;hubWear=null;_hubBodyFault=false;
        hubNativeHands=hubNativeFailed=false;
        hubFingers[0]=hubFingers[1]=null;
        hubCurl[0]=hubCurl[1]=Vector3.zero;
        hubTrigger[0]=hubTrigger[1]=0;_lateHubFault=false;
    }
    private void UpdateHubAvatar(){
        if(!_hadTitleHands)return;
        bool whole=trialEnabled && trialFull && !_hubBodyFault && !_titleOutside;
        for(int i=0;i<2;i++){
            var h=titleHands[i];
            if(!h || !h.activeSelf)continue;
            var id=i==0?_leftControllerDeviceId:_rightControllerDeviceId;
            TryGetNativeXrFloat(id,"Grip",out float g);TryGetNativeXrFloat(id,"Trigger",out float t);
            bool indexContact=TryGetNativeXrBool(id,"TriggerTouch",out var touched) && touched;
            bool thumbContact=TryGetNativeXrBool(id,"ThumbTouch",out var thumb) && thumb;
            float grip=Mathf.Clamp01(g);
            float index=Mathf.Max(Mathf.Clamp01(t)*P5MaximumTriggerPose,indexContact?.18f:0f);
            float curl=Mathf.InverseLerp(.55f,1f,grip)*(i==1?.14f:.18f);
            var target=new Vector3(grip*.62f,index,thumbContact?(i==1?.16f:.20f):curl);
            // The bare, empty gameplay hand closes the index with grip.
            // Filter trigger independently so releasing grip with the trigger
            // still pressed has the same crossover as UpdateMotionHandPose.
            float fingers=SmoothHandPoseValue(hubCurl[i].x,target.x,14f);
            hubTrigger[i]=SmoothHandPoseValue(hubTrigger[i],target.y,14f);
            hubCurl[i]=new Vector3(fingers,Mathf.Max(fingers,hubTrigger[i]),
                SmoothHandPoseValue(hubCurl[i].z,target.z,14f));
            hubFingers[i]?.Bend(hubCurl[i]);
        }
        try{
            if(whole){
                if(hubRig==null){
                    hubWear=new Wardrobe("Mackenzie",TrialResource,TitleRoom.PresentationShader);
                    hubRig=new TrialRig(hubWear,VrUiLayer);
                    Object.DontDestroyOnLoad(hubRig.Root.gameObject);
                    if(!hubRig.Dress(23))throw new InvalidOperationException("No starter outfit");
                    hubRig.SetLiveEyeHeight(HubAvatarEyeHeight,true);
                    for(int i=0;i<2;i++)
                        if(!hubFingers[i].BindAvatar(hubWear.Actor.hands[i]))
                            LoggerInstance.Warning($"VR-TITLE native finger markers unavailable hand={i}");
                    LoggerInstance.Msg("VR-TITLE body ready");
                }
                var head=_titleEye.transform;
                var floor=_shelter.transform.position-Vector3.up*HubFloorBelowOrigin;
                if(!hubRig.FullBody)hubRig.SetMode(true,false);
                // Temporary tracking loss must not swap the equipped hand meshes.
                bool native=!hubNativeFailed &&
                    hubFingers[0].Wrist.Renderer && hubFingers[1].Wrist.Renderer;
                if(native!=hubNativeHands)
                {
                    if(!hubRig.Dress(23,nativeHands:native))throw new InvalidOperationException("No starter outfit");
                    hubNativeHands=native;
                }
                hubRig.EncounterReachEye=head.position;
                var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
                if(forward.sqrMagnitude<.01f)forward=Vector3.forward;else forward.Normalize();
                // Follow a cross-body reach with the shoulders while the headset and ray stay tracked.
                for(int side=0;side<2;side++){
                    var hand=titleHands[side];if(!hand||!hand.activeSelf)continue;
                    var delta=hand.transform.position-head.position;
                    float cross=Vector3.Dot(delta,Vector3.Cross(Vector3.up,forward))*(side==1?-1:1);
                    float reach=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.50f,cross));
                    if(reach>0f)forward=Quaternion.AngleAxis((side==1?-34f:34f)*reach,Vector3.up)*forward;
                }
                float physicalDrop=Mathf.Max(0f,HubTrackingHeightOffset-head.localPosition.y);
                float viewDown=Mathf.Max(0f,-head.forward.y);
                hubRig.PlaceTrackedBody(head.position,forward,floor,_p5AppSpaceGeneration,
                    PoseAgreement.UprightWeight(physicalDrop,viewDown),vrPrefs.Seated);
                hubRig.MoveLowerBody(head.position.y-floor.y,Time.unscaledDeltaTime,head.position,viewDown,physicalDrop);
                for(int i=0;i<2;i++){
                    var h=titleHands[i];
                    hubFingers[i].Retarget(hubCurl[i],hubDeltas[i]);
                    if(!h || !h.activeSelf)hubRig.RestFreeArm(i,hubDeltas[i],Time.unscaledDeltaTime);
                    else {
                        // Extremely long crossed rays can take a hand beyond the shoulder's reach.
                        // Keep the visual arm in front of the eye. Do not bend the actual ray.
                        var reach=head.InverseTransformPoint(h.transform.position);
                        float across=(i==1?-1:1)*reach.x;
                        float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.235f,.51f,across))*
                            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,.69f,reach.magnitude));
                        Vector3? wrist=null;
                        if(weight>0 && !native){
                            var constrained=new Vector3((i==1?-1:1)*.19f,Mathf.Min(-.163f,reach.y),Mathf.Max(.442f,reach.z));
                            wrist=head.TransformPoint(Vector3.Lerp(reach,constrained,weight));
                            if(_rightControllerRay && _rightControllerRay.enabled && _pointLeft==(i==0))
                                _rightControllerRay.SetPosition(0,wrist.Value+h.transform.rotation*fingerTip[i]);
                        }
                        var input=hubFingers[i].Wrist;
                        if(native)wrist=h.transform.TransformPoint(input.Joint);
                        var along=native ? h.transform.TransformDirection(input.Along).normalized : (Vector3?)null;
                        hubRig.PoseTrackedArm(i,h.transform,null,hubDeltas[i],wrist,null,Time.unscaledDeltaTime,native,along);
                    }
                }
                if(native && !hubRig.PoseConnectedBody(hubFingers[0].Wrist,hubFingers[1].Wrist))
                {
                    hubNativeHands=false;
                    hubNativeFailed=true;
                    hubRig.Dress(23);
                    LoggerInstance.Warning("VR-TITLE native wrist joining unavailable; fitted hands retained");
                }
            }else if(hubRig?.FullBody==true)hubRig.SetMode(false,false);
        }catch(Exception e){
            _hubBodyFault=true;whole=false;
            if(hubRig!=null)hubRig.SetMode(false,false);
            LoggerInstance.Warning("VR-TITLE body fallback "+e);
        }
        bool showNative=!whole||hubNativeHands;
        foreach(var f in hubFingers)if(f?.Draw!=null && f.Draw.enabled!=showNative)f.Draw.enabled=showNative;
    }
}
