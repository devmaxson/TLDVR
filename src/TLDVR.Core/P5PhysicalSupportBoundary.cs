using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private void CaptureP5SupportPrimaryPose(PhysicalHandGrabState hand,Transform controller,Vector3 position,Quaternion rotation)
    {
        var s=_p5RifleSupport;
        if(s?.Primary!=hand||controller==null||s.Visual!=hand.NativeWeaponTransform)return;
        // Exact existing profile/calibration/transfer pose BEFORE support and
        // native recoil. Never validate against last frame's animated render.
        var inverse=Quaternion.Inverse(controller.rotation);
        s.PrimaryPosePositionInController=inverse*(position-controller.position);
        s.PrimaryPoseRotationInController=inverse*rotation;s.HasPrimaryPose=true;
    }
    private bool FailP5PhysicalSupport(P5RifleSupport s,string reason,float distance,float angle)
    {
        if(!s.ReacquireNeedsGripRelease)
            LoggerInstance.Msg($"P5-SUPPORT retention-lost frame={Time.frameCount} primaryRight={s.Primary?.Right} nativeOwner={SafeInstanceId(s.Primary?.NativeEquippedItem)} reason={reason} distance={distance:F5} wristDegrees={angle:F2}");
        s.ReacquireNeedsGripRelease=true;return false;
    }
    private bool IsP5SupportPhysicalReachValid(P5RifleSupport s)
    {
        if(s?.Held!=true||s.SupportHand==null||s.Visual==null)return false;
        var anchor=s.SupportHand.Right?_rightControllerAnchor:_leftControllerAnchor;
        var primary=s.Primary?.Right==true?_rightControllerAnchor:_leftControllerAnchor;
        if(anchor==null||primary==null)return false;
        // HUMAN256 aimed native recoil moved the visible contact beyond6cm
        // while BOTH physical controllers were stationary. Retention must compare
        // independent contemporaneous tracking, not last render's animated weapon.
        // Cache the genuine material contact in both raw controller frames at Grip.
        // World metres: controller anchors can be scaled, so do not TransformPoint.
        var physical=anchor.position+anchor.rotation*s.ControllerContactLocal;
        // The sliding solution is an output, never the reference of the next
        // solve. Native62 retained both real controllers yet ratcheted the left
        // contact by6mm and returned1.39degrees off after the same input pose.
        var reference=s.Primary.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle
            ?s.AcquiredPrimaryControllerContactLocal:s.PrimaryControllerContactLocal;
        var material=primary.position+primary.rotation*reference;
        var target=physical-primary.position;var lever=material-primary.position;
        var expected=primary.rotation*s.SecondaryHandInPrimaryController;
        if(s.Primary.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle
            &&target.sqrMagnitude>.0001f&&lever.sqrMagnitude>.0001f)
            expected=Quaternion.FromToRotation(lever,target)*expected;
        var tracked=anchor.rotation*s.SecondaryHandInController;
        float wrist=Quaternion.Angle(expected,tracked);
        bool Grace(){
            if(!s.SmoothSupport)return false;
            if(s.InvalidSince<0)s.InvalidSince=Time.unscaledTime;
            return Time.unscaledTime-s.InvalidSince<.105f;
        }
        if(wrist>(s.SmoothSupport?106f:80f)){
            // Do not steer a weapon through a clearly separated palm
            // during the brief tolerance for a noisy wrist reading.
            if (wrist < 128f && (physical-material).sqrMagnitude < .32f*.32f && Grace()) return true;
            // Both frames come from independent controller tracking. Authored
            // recoil never invalidates the physical grip. An inverted wrist
            // cannot stay glued or immediately reattach while Grip stays held.
            return FailP5PhysicalSupport(s,"wrist-inversion",(physical-material).magnitude,wrist);
        }
        if(s.Primary.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle&&s.HasPrimaryPose)
        {
            var posePosition=primary.position+primary.rotation*s.PrimaryPosePositionInController;
            var poseRotation=primary.rotation*s.PrimaryPoseRotationInController;
            var scale=s.Visual.lossyScale;
            var pivot=primary.position;
            if(_p5TransferredHold?.Hand!=s.Primary&&_p5PrimaryGripGeometry.TryGetValue(s.Primary.Right,out var fit)&&fit.Visual==s.Visual)
                pivot=posePosition+poseRotation*Vector3.Scale(fit.GripLocal,scale);
            var baseContact=posePosition+poseRotation*Vector3.Scale(s.AcquiredContactLocal,scale);
            var from=baseContact-pivot;var to=physical-pivot;
            if(from.sqrMagnitude<.0001f||to.sqrMagnitude<.0001f)return FailP5PhysicalSupport(s,"degenerate-lever",0,wrist);
            // Keep the anchor at the original grip, but solve the distance along the
            // actual stock. Using a ray from the pivot alone misses sloping wood.
            var axis=poseRotation*s.SupportAxis;
            if(axis.sqrMagnitude>.9f){
                var along=Vector3.Dot(from,axis);
                var radiusSq=to.sqrMagnitude-(from.sqrMagnitude-along*along);
                if(radiusSq>0)from+=axis*(Mathf.Sqrt(radiusSq)-along);
            }
            float swingAngle=Vector3.Angle(from,to);
            // An open palm swept far to the side is leaving the stock.
            // Otherwise a sideways reach also solves as a long slide towards
            // the muzzle and drags the rifle across the player. Keep full
            // steering for a deliberate grip or a turn with both hands.
            var grip = s.SupportHand.Right ? _rightGripButton : _leftGripButton;
            // With a tucked stock even a half-metre withdrawal can be
            // under 62 degrees. Use broadside displacement as well, measured
            // in the independent primary-hand frame. Sliding is axial.
            float across=Vector3.ProjectOnPlane(to-from,axis).sqrMagnitude;
            if (s.Automatic && !grip.Held && ((swingAngle>62f && across>.22f*.22f)
                || (swingAngle>45f && across>.31f*.31f)))
                return FailP5PhysicalSupport(s,"open-palm-away", (to-from).magnitude, wrist);
            if(swingAngle>84f){
                if(swingAngle<99f && Grace())return true;
                return FailP5PhysicalSupport(s,"incompatible-primary-grip",(to-from).magnitude,wrist);
            }
            var swing=Quaternion.FromToRotation(from,to);
            var solvedRotation=swing*poseRotation;
            var solvedPosition=pivot+swing*(posePosition-pivot);
            var minScale=Mathf.Min(Mathf.Abs(scale.x),Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
            if(minScale<.00001f||s.ContactIndex==null)return FailP5PhysicalSupport(s,"missing-solid-surface",0,wrist);
            var q=Quaternion.Inverse(solvedRotation)*(physical-solvedPosition);
            var local=new Vector3(q.x/scale.x,q.y/scale.y,q.z/scale.z);
            // Acquisition is tighter than retention. Project only on indexed metal
            // or wood. Hold through brief tracking changes at the very edge.
            if(!s.ProjectStock(NV(local),minScale,out var nearest,grace:true))
                return FailP5PhysicalSupport(s,"outside-foreend",Mathf.Abs(to.magnitude-from.magnitude),wrist);
            var contact=UV(nearest);
            var gap=(solvedPosition+solvedRotation*Vector3.Scale(contact,scale)-physical).magnitude;
            if(gap>P5RifleSupport.StockContact){
                if(gap<.068f && Grace())return true;
                return FailP5PhysicalSupport(s,"outside-foreend",gap,wrist);
            }
            s.InvalidSince=-1;
            // Static friction along the stock. Apply a spatial dead band once
            // against the last supported station, independent of frame rate.
            var travel = Vector3.Dot(contact - s.ContactLocal, s.SupportAxis) * minScale;
            // Reject small changes of hand spacing when shouldering the rifle.
            // Keep the excess motion so crossing the threshold never jumps.
            // Wrist rotation can move the offset palm even though neither
            // tracked grip moved. Require real extension between the raw grips.
            float separation=Vector3.Distance(primary.position,anchor.position);
            if(s.LockedDistance<=0)s.LockedDistance=separation;
            float reach=separation-s.LockedDistance;
            const float slack=.021f;
            if(Mathf.Abs(travel)<=slack || reach*Mathf.Sign(travel)<=slack)return true;
            // Keep angular movement out of a simultaneous slide.
            float excess=Mathf.Min(Mathf.Min(Mathf.Abs(travel),Mathf.Abs(reach))-slack,.60f*Time.unscaledDeltaTime);
            contact-=s.SupportAxis*(Mathf.Sign(travel)*(Mathf.Abs(travel)-slack-excess)/minScale);
            var steady = contact - s.SupportAxis * (Mathf.Sign(travel) * slack / minScale);
            if (!s.ContactIndex.Nearest(NV(steady), .012f / minScale, out var surface))
                return true;
            contact = UV(surface);
            float actual=Vector3.Dot(contact-s.ContactLocal,s.SupportAxis)*minScale;
            if(actual*travel<=0 || Mathf.Abs(actual)>excess+.003f)return true;
            s.LockedDistance+=actual;
            s.ContactLocal=contact;
            s.PrimaryControllerContactLocal=s.PrimaryPosePositionInController+s.PrimaryPoseRotationInController*Vector3.Scale(contact,scale);
            return true;
        }
        if(s.IsRevolver){
            float d=(physical-material).sqrMagnitude;
            if(d<=.10f*.10f){s.FarSince=s.InvalidSince=-1;return true;}
            if(s.FarSince<0)s.FarSince=Time.unscaledTime;
            return d<.155f*.155f && Time.unscaledTime-s.FarSince<.08f;
        }
        bool reachable=s.Primary.NativeEquippedItem?.m_GunItem?.m_GunType==Il2Cpp.GunType.Rifle
            ?Mathf.Abs(target.magnitude-lever.magnitude)<=.065f&&Vector3.Angle(target,lever)<=70f
            :(physical-material).sqrMagnitude<=.065f*.065f;
        // A lost physical grip cannot reacquire from the previous constrained
        // virtual hand while the same Grip stays down (native39 pose snap).
        if(!reachable)s.ReacquireNeedsGripRelease=true;
        return reachable;

    }
    private PhysicalHandGrabState ResolveP5PrimaryGunOwner()
    {
        var s=_p5RifleSupport;
        if(s!=null&&IsP5SupportedGunHand(s.Primary))return s.Primary;
        if(_p5TransferredHold!=null&&IsP5SupportedGunHand(_p5TransferredHold.Hand))return _p5TransferredHold.Hand;
        if(IsP5SupportedGunHand(_rightPhysicalGrab))return _rightPhysicalGrab;
        return IsP5SupportedGunHand(_leftPhysicalGrab)?_leftPhysicalGrab:null;
    }
}
