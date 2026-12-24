using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _p5NoticeBodyFrameValid;
    private int _p5NoticeBodyFrameNumber=-1;
    private Vector3 _p5NoticeBodyOrigin;
    private Quaternion _p5NoticeBodyRotation;
    private Quaternion _noticeBaseYaw;
    private Vector3 _noticeRoom;
    private bool _noticeCatchingUp, _noticeRecentring;
    private void UpdateP5NoticeBodyFrame(Transform head)
    {
        if(_p5NoticeBodyFrameValid && _p5NoticeBodyFrameNumber==Time.frameCount)return;
        _p5NoticeBodyFrameNumber=Time.frameCount;
        var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
        var basis=Vector3.ProjectOnPlane(_p0LateWorldBaseRotation*Vector3.forward,Vector3.up);
        var yaw=basis.sqrMagnitude>.01f?Quaternion.LookRotation(basis):Quaternion.identity;
        var view=forward.sqrMagnitude>.01f?Quaternion.LookRotation(forward):yaw;
        // The flatscreen body can turn independently during a struggle. Stay in
        // the tracked playspace and carry only intentional virtual turns through.
        // Lean and look around freely within a single stable message frame.
        var centre=_trackingOriginCaptured?_p0LateWorldBasePosition:head.position;
        var room=Quaternion.Inverse(yaw)*(head.position-centre);
        var predicted=yaw*Quaternion.Inverse(_noticeBaseYaw)*_p5NoticeBodyRotation;
        if(!_p5NoticeBodyFrameValid || Quaternion.Angle(yaw,_noticeBaseYaw)>10f){
            predicted=view;
            _noticeRoom=room;
            _noticeCatchingUp=_noticeRecentring=false;
        }else{
            // The whole stack has one horizon. Small glances do not drag it.
            // A deliberate turn brings it back, even in encounter slow motion.
            float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);
            float error=Quaternion.Angle(predicted,view);
            // Peripheral placement leaves a smaller angular margin per eye.
            // Keep a short glance stable. Bound lag on fast turns or long frames.
            if(error>8.8f)_noticeCatchingUp=true;
            if(_noticeCatchingUp && forward.sqrMagnitude>.01f){
                predicted=Quaternion.RotateTowards(predicted,view,
                    Mathf.Max(error-8.5f,Mathf.Min(168f*dt,error*(1f-Mathf.Exp(-10f*dt)))));
                if(Quaternion.Angle(predicted,view)<.65f)_noticeCatchingUp=false;
            }
            // Permit natural stereo parallax while leaning. Keep standing and
            // crouching notices within view without a half-metre snap.
            var lean=room-_noticeRoom;
            if(lean.sqrMagnitude>.0121f)_noticeRecentring=true;
            if(_noticeRecentring){
                // Stop close to the new posture, not at the edge of the
                // dead zone. Otherwise standing up leaves every row lower.
                _noticeRoom+=lean*(1f-Mathf.Exp(-13f*dt));
                if(lean.sqrMagnitude<.000009f)_noticeRecentring=false;
            }
        }
        _noticeBaseYaw=yaw;
        _p5NoticeBodyRotation=predicted;
        _p5NoticeBodyOrigin=centre+yaw*_noticeRoom;
        _p5NoticeBodyFrameValid=true;
    }
}
