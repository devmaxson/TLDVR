using System;
using System.Numerics;

namespace TLDVR.Core;

// Critically damped response in local tracking space. Controller deltas used by
// throws, strikes and gesture detection are deliberately not passed through it.
internal struct HandInertia
{
    internal Vector3 Position;
    internal Quaternion Rotation;
    private Vector3 velocity,spin;
    private int frame;
    private bool ready;
    private static Vector3 Follow(Vector3 error,ref Vector3 rate,float omega,float dt,float limit)
    {
        float decay=MathF.Exp(-omega*dt);
        Vector3 b=rate+omega*error;
        rate=(rate-omega*dt*b)*decay;
        Vector3 result=(error+b*dt)*decay;
        if(result.LengthSquared()>limit*limit){
            rate=default;
            return Vector3.Normalize(result)*limit;
        }
        return result;
    }
    internal void Step(int tick,float dt,float kg,float reach,Vector3 target,Quaternion orientation)
    {
        if(ready && frame==tick)return;
        if(!ready || frame+1!=tick || !(dt>0 && dt<.085f) || !(kg>0 && kg<50) ||
            Vector3.DistanceSquared(target,Position)>.16f || MathF.Abs(Quaternion.Dot(orientation,Rotation))<.55f){
            Position=target;Rotation=orientation;velocity=spin=default;
        }else{
            float load=Math.Clamp(MathF.Sqrt(kg)*.64f,.08f,1);
            float moment=Math.Clamp(load*(.55f+reach*2.7f),.12f,1);
            Position=target+Follow(Position-target,ref velocity,2f/(.009f+.044f*load),dt,.027f*load);
            var offset=Rotation*Quaternion.Conjugate(orientation);
            if(offset.W<0)offset=Quaternion.Negate(offset);
            Vector3 angle=new(offset.X,offset.Y,offset.Z);
            float half=MathF.Acos(Math.Clamp(offset.W,0,1));
            if(half>.0002f)angle*=half/MathF.Sin(half);
            angle=Follow(angle,ref spin,2f/(.009f+.052f*moment),dt,.105f*moment);
            half=angle.Length();
            Rotation=Quaternion.Normalize(new Quaternion(angle*(half>.0002f?MathF.Sin(half)/half:1),MathF.Cos(half))*orientation);
        }
        frame=tick;ready=true;
    }
}