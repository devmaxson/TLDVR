namespace TLDVR.Core;

// The OpenXR change event can arrive before the first pose in the new space.
// Allow a short, single-use second observation. Reject a gradual crouch, a
// transient tracking jump, a stale callback and an already-applied shift.
internal struct PendingFloorChange
{
    private float from,origin,previous,at,jump,arrival;
    // Polling the runtime and receiving the changed pose are separate steps.
    // Once a rigid step arrives, give its confirmation two more distinct frames.
    // No additional jump, gap in focus, or gradual bend can extend this limit.
    private const float ArrivalLimit=.28f, ConfirmLimit=.12f;
    private int frame,stable;
    internal bool Armed=>from>0;
    internal void Arm(float eye,float height,int tick,float time){
        this=default;
        if(!float.IsFinite(eye+height+time) || eye<1.3f || eye>2.2f ||
           MathF.Abs(eye-height)>.06f)return;
        from=previous=eye;origin=height;frame=tick;at=time;
    }
    internal float Observe(bool valid,float value,int tick,float time){
        if(!Armed)return 0;
        if(!valid || tick<frame || time<at || !float.IsFinite(value+time)
           || (stable==0 ? time-at>ArrivalLimit : time<arrival || time-arrival>ConfirmLimit)
           || value is <1.25f or >2.2f){this=default;return 0;}
        if(frame==tick)return 0;
        frame=tick;
        float delta=StandingSpace.Offset(from,origin,value);
        float step=value-previous;previous=value;
        if(stable==0){
            if(MathF.Abs(value-from)<.012f)return 0;
            if(delta==0 || MathF.Abs(step)<.024f){this=default;return 0;}
            arrival=time;jump=delta;stable=1;return 0;
        }
        if(MathF.Abs(delta-jump)>.007f || delta==0){this=default;return 0;}
        if(++stable<3)return 0;
        float result=jump;
        this=default;
        return result;
    }
}


// A new eye can arrive one frame before the application-space event.
// Only take a stable pair from before that frame, never a post-event pose.
internal struct StandingSampleHistory
{
    private float latest,older,oldest;
    private int frame,count;
    internal void Record(bool valid,float eye,int tick){
        if(!valid || !float.IsFinite(eye)){this=default;return;}
        if(count>0 && frame==tick)return;
        if(tick<frame || tick-frame>3)count=0;
        frame=tick;
        oldest=older;
        older=latest;
        latest=eye;
        count=Math.Min(count+1,3);
    }
    internal float Take(float origin,int tick){
        float eye=count==3 && tick-frame is >=0 and <=4 &&
            MathF.Abs(older-oldest)<=.009f && MathF.Abs(older-origin)<=.06f ?
            (older+oldest)*.5f : 0;
        this=default;
        return eye;
    }
}

internal static class StandingSpace
{
    // One rigid change of coordinate frame. Do not learn an ordinary
    // squat, tracking loss or seated pose as a change of floor height.
    internal static float Offset(float previousEye,float previousOrigin,float newEye)
    {
        if(!float.IsFinite(previousEye+previousOrigin+newEye) ||
           previousEye is <1.30f or >2.2f || newEye is <1.25f or >2.2f ||
           Math.Abs(previousEye-previousOrigin)>.06f)return 0;
        var dy=newEye-previousEye;
        return Math.Abs(dy) is >=.025f and <=.24f?dy:0;
    }
}