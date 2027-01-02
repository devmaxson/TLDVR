namespace TLDVR.Core;

// No native objects, inventory ownership or persistent offsets in a rehearsal.
internal enum PracticeSite { None, Forearm, RightHip, LeftHip, Shoulder }
internal enum ShoulderGear { Rifle, Bow, Hatchet }
// A reversible grip phase rather than two stacked low-pass filters.
// Each trigger edge changes direction without jumping to an endpoint.
internal struct PocketTurn
{
    internal const float Seconds=.46f;
    // The wider lamp head needs clearance as it passes the fingertips.
    // Use the reversible phase, including when a second trigger press
    // reverses the motion mid-turn. No offsets at the two calibrated ends.
    internal static float Clearance(float blend){
        if(!float.IsFinite(blend) || blend<=0 || blend>=1)return 0;
        var reach=Math.Min(1,Math.Min(2.15f*blend,5.8f*(1-blend)));
        return MathF.Sin(reach*(MathF.PI*.5f));
    }
    internal static float Roll(float blend)=>float.IsFinite(blend)?Clearance(blend)*(.043f+.015f*blend):0;
    private float phase;
    internal float PreviousPose;
    internal void Set(float v){PreviousPose=phase=Math.Clamp(v,0,1);}
    internal float Advance(bool alternate,float dt){
        if(float.IsFinite(dt) && dt>0)
            phase=Math.Clamp(phase+(alternate?1:-1)*Math.Min(.0667f,dt)/Seconds,0,1);
        return phase*phase*(3-2*phase);
    }
}

internal static class TrailTraining
{
    internal const float HoldSeconds=2f, MaxDrift=.042f, GrabRadius=.092f;
    internal const float Limit=120f;

    // Extra margin only for objects underfoot. At normal viewing angles the
    // old caption placement stays intact. The ramp has no jumps at either end.
    internal static float LookDownMargin(float down){
        float t=Math.Clamp((down-.8660254f)/(.9848078f-.8660254f),0f,1f);
        return .146f*t*t*(3f-2f*t);
    }
    internal static bool PreferLoaded(int rounds,int selected)=>rounds>selected;

    internal static (int right,int left) Choose(IReadOnlyList<ShoulderGear> items,bool pack,IReadOnlyList<int> rounds=null){
        // Inventory order breaks equal ties. Reserve a distinct tool for the
        // second shoulder before comparing duplicates of the first one.
        int Pick(int first){
            int best=-1;
            int Rank(int i)=>first>=0 && items[i]==items[first]?3:(int)items[i];
            for(int i=0;i<items.Count;i++){
                if(i==first)continue;
                if(best<0 || Rank(i)<Rank(best) || (Rank(i)==Rank(best) &&
                    items[i]==ShoulderGear.Rifle && rounds!=null && PreferLoaded(rounds[i],rounds[best])))best=i;
            }
            return best;
        }
        int right=Pick(-1);
        return (right,pack || right<0?-1:Pick(right));
    }
    internal static PracticeSite Site(bool knife,bool revolver,bool flare,bool shoulder)=>
        knife?PracticeSite.Forearm:revolver?PracticeSite.RightHip:flare?PracticeSite.LeftHip:
        shoulder?PracticeSite.Shoulder:PracticeSite.None;
}

internal struct TrailExit
{
    private bool neutral,holding;
    private float start;
    internal float Progress {get; private set;}
    internal bool Cancel(bool focus,bool bothTracked,bool left,bool right,float now){
        if(!focus || !bothTracked){this=default;return false;}
        if(!left && !right)neutral=true;
        if(!neutral || !left || !right){holding=false;Progress=0;return false;}
        if(!holding){start=now;holding=true;}
        Progress=Math.Clamp((now-start)/1.5f,0f,1f);
        return Progress>=1;
    }
}

internal struct TrailAdjustment
{
    private float start,x,y,z;
    private bool neutral,holding,moving,wasGrip,leftSide;
    internal float Progress {get;private set;}
    internal float Travel {get;private set;}
    internal bool Moving=>moving;
    internal float Dx,Dy,Dz;
    private bool dragged;
    internal bool Placed {get;private set;}
    internal bool Read(bool tracked,bool trigger,bool left,bool right,bool contact,
        float px,float py,float pz,float now){
        if(Placed)return false;
        if(!tracked || trigger || (left && right) || !float.IsFinite(px+py+pz+now)){
            this=default;return false;
        }
        bool grip=right || left;
        bool pressed=grip && !wasGrip;
        wasGrip=grip;
        if(!grip && !holding){neutral=true;return false;}
        if(!neutral)return false;
        if(holding && grip && left!=leftSide){this=default;return false;}
        if(!holding){
            if(!pressed || !contact)return false;
            start=now;holding=true;leftSide=left;x=px;y=py;z=pz;
        }
        float dx=px-x,dy=py-y,dz=pz-z;
        float distance=dx*dx+dy*dy+dz*dz;
        if(!moving){
            if(!grip || !contact || distance>TrailTraining.MaxDrift*TrailTraining.MaxDrift){
                this=default;return false;
            }
            Progress=Math.Clamp((now-start)/TrailTraining.HoldSeconds,0f,1f);
            moving=Progress>=1;
            // Do not count drift during the hold or a jump on button release.
            if(moving){x=px;y=py;z=pz;}
            return false;
        }
        Travel=Math.Clamp(MathF.Sqrt(distance)/.055f,0f,1f);
        bool valid=distance>=.03f*.03f && distance<=.50f*.50f;
        if(grip){Dx=dx;Dy=dy;Dz=dz;dragged=valid;return false;}
        if(!dragged || !valid){this=default;return false;}
        holding=moving=neutral=false;
        Placed=true;
        return true;
    }
}
