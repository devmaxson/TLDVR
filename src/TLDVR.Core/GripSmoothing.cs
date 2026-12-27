using System;
using System.Numerics;

namespace TLDVR.Core;

// Filter the grip in tracking space once, before applying the changing world camera.
// Fast reaches, a recenter, a tracking interruption or intentional turns snap to the sample.
internal struct GripSmoothing
{
    internal Vector3 Position;
    internal Quaternion Rotation;
    private bool ready;
    private int frame,space,focus;

    internal void Update(int strength,int now,int trackingSpace,int focusGeneration,float dt,
        Vector3 position,Quaternion rotation)
    {
        bool continuous=ready && space==trackingSpace && focus==focusGeneration;
        if(continuous && frame==now && strength>0) return;
        if(continuous && now==frame+1 && strength>0 && dt>0 && dt<.08f)
        {
            float translation=Vector3.Distance(position,Position)/.02f;
            float angle=2f*MathF.Acos(Math.Min(1f,MathF.Abs(Quaternion.Dot(Rotation,rotation))))/.105f;
            float motion=Math.Max(translation,angle);
            if(motion<1f)
            {
                float retained=MathF.Exp(-dt/(strength*.00045f))*(1f-motion*motion);
                position=Vector3.Lerp(position,Position,retained);
                rotation=Quaternion.Slerp(rotation,Rotation,retained);
            }
        }
        Position=position;
        Rotation=rotation;
        ready=strength>0;
        frame=now;
        space=trackingSpace;
        focus=focusGeneration;
    }
}
