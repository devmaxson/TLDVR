using System;
namespace TLDVR.Core;

// Relative wrist roll, not view yaw. One discrete, deliberate second grip
// can make one decision. Releasing either hand or losing tracking cancels it.
internal struct AnimalTwist
{
    // The contact is supplied by the visual pass after input sampling.
    // A long rendering frame can therefore make the most recent pose look
    // old. Only a current/previous pose counts, within the gesture timeout.
    private const float SampleTimeout=.18f;
    internal static bool FreshContact(int frames,float seconds)
        => frames is 0 or 1 && seconds>=0 && seconds<=SampleTimeout;

    internal bool Attached { get; private set; }
    internal float Progress { get; private set; }
    private float began,last,previous;
    private int count,direction;
    // Swing/twist decomposition in animal space. Input is delta *in the
    // parent frame*, so the same motion survives handedness and recentering.
    internal static bool AroundNeck(System.Numerics.Quaternion change,System.Numerics.Vector3 neck,out float roll)
    {
        roll=0;
        float len=neck.LengthSquared(),norm=change.LengthSquared();
        if(!float.IsFinite(len+norm) || len<.0001f || norm<.8f || norm>1.2f)return false;
        change=System.Numerics.Quaternion.Normalize(change);
        var xyz=new System.Numerics.Vector3(change.X,change.Y,change.Z);
        float along=System.Numerics.Vector3.Dot(xyz,neck)/MathF.Sqrt(len);
        if(change.W<0)along=-along;
        float off=Math.Max(0,xyz.LengthSquared()-along*along);
        // Ignore small wrist adjustments. Reject a swing across the neck,
        // even when a large compound rotation includes some axial roll.
        if(off>.04323f || off>.012f+.34f*along*along)return false;
        roll=2*MathF.Atan2(along,MathF.Abs(change.W))*(180f/MathF.PI);
        return float.IsFinite(roll);
    }
    internal void Clear()=>this=default;
    internal bool Sample(bool valid,bool edge,bool held,float distance,float roll,float time)
    {
        if(!valid || !held || !float.IsFinite(time+distance+roll) || distance<0f){
            Clear();return false;
        }
        if(!Attached){
            if(!edge || distance>.091f)return false;
            Attached=true;began=last=time;previous=0;count=0;
            return false;
        }
        if(time==last)return false;
        if(time<last || time-last>SampleTimeout || time-began>2.25f || distance>.145f ||
           Math.Abs(roll-previous)>38f || Math.Abs(roll)>150f){
            Clear();return false;
        }
        // A reversal must first unwind. Crossing neutral after a committed
        // turn cancels that attempt. Never add opposing arcs together.
        if(direction==0 && Math.Abs(roll)>=14)direction=Math.Sign(roll);
        if(direction*roll < -8f){Clear();return false;}
        last=time;previous=roll;++count;
        Progress=Math.Clamp((Math.Abs(roll)-6f)/44f,0f,1f);
        if(Progress<1 || time-began<.105f || count<3)return false;
        Clear();return true;
    }
}
