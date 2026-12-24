using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private int _p5BodyHeadingFrame=-1,_p5BodyHeadingPlayer;
    private bool _p5BodyHeadingReference;
    private float _p5BodyPhysicalYaw,_p5BodyReferenceAt,_p5BodyCandidateAt=-1,_p5BodyCandidate;
    private Vector3 _p5BodyReferenceLeft,_p5BodyReferenceRight,_p5BodyOrigin;
    private Quaternion _p5BodyOriginRotation;
    private float _p5BodyReferenceLeftYaw,_p5BodyReferenceRightYaw;
    private float _p5BodyReferenceQuietSince=-1,_p5BodyQuietLeftYaw,_p5BodyQuietRightYaw;
    private Vector3 _p5BodyQuietLeft,_p5BodyQuietRight;

    private static bool TryP5HorizontalYaw(Vector3 forward,out float yaw)
    {
        forward=Vector3.ProjectOnPlane(forward,Vector3.up);yaw=0;
        if(forward.sqrMagnitude<.04f)return false;
        yaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;return true;
    }
    private void UpdateP5PhysicalBodyHeading(Transform body,Transform head,Quaternion nativeYaw)
    {
        if(_p5BodyHeadingFrame==Time.frameCount)return;
        _p5BodyHeadingFrame=Time.frameCount;
        var player=body.GetInstanceID();
        if(player!=_p5BodyHeadingPlayer||Vector3.Distance(_p5BodyOrigin,_trackingOriginPosition)>.01f
            ||Quaternion.Angle(_p5BodyOriginRotation,_trackingOriginRotation)>1f){
            _p5BodyHeadingPlayer=player;_p5BodyOrigin=_trackingOriginPosition;_p5BodyOriginRotation=_trackingOriginRotation;
            _p5BodyHeadingReference=false;_p5BodyPhysicalYaw=0;_p5BodyCandidateAt=-1;
        }
        if(!_leftControllerTracked||!_rightControllerTracked||_leftControllerAnchor==null||_rightControllerAnchor==null){
            _p5BodyHeadingReference=false;_p5BodyCandidateAt=-1;return;
        }
        if(_menuWasOpen||_inspectModeActive||_calibrationHand!=null||_p5ManualReload?.Manipulator!=null){
            // These are temporary interaction owners, not a changed tracking
            // origin or lost controller pair. Keep the last qualified torso
            // reference so a real common turn during F8/menu/mechanism use is
            // evaluated after it ends. Reseeding at the already-turned pose
            // discarded the entire turn (native111: belt44.7cm/shoulder75.3cm).
            _p5BodyCandidateAt=-1;_p5BodyReferenceQuietSince=-1;return;
        }
        // Remove only native locomotion yaw. This prevents a thumbstick turn
        // being counted again as physical turning. Raw controller anchors are
        // never replaced by constrained virtual hands or weapon transforms.
        var inverse=Quaternion.Inverse(nativeYaw);
        var left=inverse*(_leftControllerAnchor.position-head.position);
        var right=inverse*(_rightControllerAnchor.position-head.position);
        if(!TryP5HorizontalYaw(inverse*_leftControllerAnchor.forward,out var leftYaw)
            ||!TryP5HorizontalYaw(inverse*_rightControllerAnchor.forward,out var rightYaw)
            ||!TryP5HorizontalYaw(inverse*head.forward,out var headYaw))return;
        var span=Vector3.ProjectOnPlane(right-left,Vector3.up);
        var planarLeft=Vector3.ProjectOnPlane(left,Vector3.up);
        var planarRight=Vector3.ProjectOnPlane(right,Vector3.up);
        // Two hands can legitimately meet under a handgun. Their difference
        // vector then has almost no rotational leverage, but each controller
        // still has a stable measured radius from the head/body pivot.
        if(planarLeft.sqrMagnitude+planarRight.sqrMagnitude<.04f||left.magnitude>1.1f||right.magnitude>1.1f){_p5BodyHeadingReference=false;_p5BodyCandidateAt=-1;return;}
        if(!_p5BodyHeadingReference){CaptureP5BodyHeadingReference(left,right,leftYaw,rightYaw);return;}
        var referenceSpan=Vector3.ProjectOnPlane(_p5BodyReferenceRight-_p5BodyReferenceLeft,Vector3.up);
        var referenceLeft=Vector3.ProjectOnPlane(_p5BodyReferenceLeft,Vector3.up);
        var referenceRight=Vector3.ProjectOnPlane(_p5BodyReferenceRight,Vector3.up);
        // Least-squares common yaw of both actual head-relative controller
        // positions. Preserve the existing independent wrist/head/coherence
        // controls and dwell; this never steers a gun or smooths tracking.
        var dot=Vector3.Dot(referenceLeft,planarLeft)+Vector3.Dot(referenceRight,planarRight);
        var cross=Vector3.Cross(referenceLeft,planarLeft).y+Vector3.Cross(referenceRight,planarRight).y;
        var turn=Mathf.Atan2(cross,dot)*Mathf.Rad2Deg;
        var rotation=Quaternion.Euler(0,turn,0);
        bool coherent=Mathf.Abs(turn)>=12f
            &&Mathf.Abs(span.magnitude-referenceSpan.magnitude)<.08f
            &&Vector3.Distance(rotation*_p5BodyReferenceLeft,left)<.10f
            &&Vector3.Distance(rotation*_p5BodyReferenceRight,right)<.10f
            &&Mathf.Abs(Mathf.DeltaAngle(turn,Mathf.DeltaAngle(_p5BodyReferenceLeftYaw,leftYaw)))<18f
            &&Mathf.Abs(Mathf.DeltaAngle(turn,Mathf.DeltaAngle(_p5BodyReferenceRightYaw,rightYaw)))<18f
            &&Mathf.Abs(Mathf.DeltaAngle(_p5BodyPhysicalYaw+turn,headYaw))<45f;
        if(coherent){
            if(_p5BodyCandidateAt<0||Mathf.Abs(Mathf.DeltaAngle(_p5BodyCandidate,turn))>8f){_p5BodyCandidateAt=Time.unscaledTime;_p5BodyCandidate=turn;}
            // A brief head-only turn, a reach, or sequential controller updates
            // cannot rotate the belt. No change to player, aim, hands or world.
            if(Time.unscaledTime-_p5BodyCandidateAt>=.45f){
                _p5BodyPhysicalYaw=Mathf.DeltaAngle(0,_p5BodyPhysicalYaw+turn);
                CaptureP5BodyHeadingReference(left,right,leftYaw,rightYaw);
            }
        }else{
            _p5BodyCandidateAt=-1;
            // Never reseed the torso from the middle of one hand's reach or
            // a staggered tracking update. Run30 captured LEFT already turned
            // with RIGHT still at its prior pose. That invalid reference then
            // prevented the following genuine common turn from being detected.
            // A far head-only look must not redefine the known body heading.
            if(Time.unscaledTime-_p5BodyReferenceAt>2f
                &&Mathf.Abs(Mathf.DeltaAngle(_p5BodyPhysicalYaw,headYaw))<45f){
                if(P5BodyReferencePairSettled(left,right,leftYaw,rightYaw))CaptureP5BodyHeadingReference(left,right,leftYaw,rightYaw);
            }else _p5BodyReferenceQuietSince=-1;
        }
    }
    private bool P5BodyReferencePairSettled(Vector3 left,Vector3 right,float leftYaw,float rightYaw)
    {
        if(_p5BodyReferenceQuietSince<0||Vector3.Distance(left,_p5BodyQuietLeft)>.01f
            ||Vector3.Distance(right,_p5BodyQuietRight)>.01f
            ||Mathf.Abs(Mathf.DeltaAngle(leftYaw,_p5BodyQuietLeftYaw))>2f
            ||Mathf.Abs(Mathf.DeltaAngle(rightYaw,_p5BodyQuietRightYaw))>2f){
            _p5BodyQuietLeft=left;_p5BodyQuietRight=right;
            _p5BodyQuietLeftYaw=leftYaw;_p5BodyQuietRightYaw=rightYaw;
            _p5BodyReferenceQuietSince=Time.unscaledTime;return false;
        }
        // Stability qualifies a new display/body reference only. Real head,
        // controllers, weapon constraints and aim are never filtered or delayed.
        return Time.unscaledTime-_p5BodyReferenceQuietSince>=.25f;
    }
    private void CaptureP5BodyHeadingReference(Vector3 left,Vector3 right,float leftYaw,float rightYaw)
    {
        _p5BodyReferenceLeft=left;_p5BodyReferenceRight=right;
        _p5BodyReferenceLeftYaw=leftYaw;_p5BodyReferenceRightYaw=rightYaw;
        _p5BodyReferenceAt=Time.unscaledTime;_p5BodyHeadingReference=true;_p5BodyCandidateAt=-1;
        _p5BodyReferenceQuietSince=-1;
    }
}
