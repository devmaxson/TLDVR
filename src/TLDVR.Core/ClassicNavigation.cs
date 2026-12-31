using System;

namespace TLDVR.Core;

// One edge per deliberate direction, then repeat while held. A slide
// through the dead zone re-arms immediately, even at a low frame rate.
internal struct ClassicNavigation
{
    private int direction;
    private float next;
    private bool blocked;
    internal void WaitForRelease(){blocked=true;direction=0;}
    internal int Step(float x,float y,float now)
    {
        if(!float.IsFinite(x+y+now)){WaitForRelease();return 0;}
        float ax=Math.Abs(x),ay=Math.Abs(y);
        if(Math.Max(ax,ay)<.35f){this=default;return 0;}
        if(blocked || Math.Max(ax,ay)<.60f)return 0;
        int d=ay>ax?(y>0?-2:2):Math.Sign(x);
        if(d==direction && now<next)return 0;
        next=now+(direction==d?.145f:.42f);
        direction=d;
        return d;
    }

    internal static int Move(int[] rows,int current,int delta,bool wrap)
    {
        int count=rows.Length+6;
        int At(int i) => i<rows.Length?rows[i]+10:(i-rows.Length) switch {
            0=>5,1=>6,2=>7,3=>2,4=>3,_=>4
        };
        int i=0;
        while(i<count && At(i)!=current)i++;
        if(i==count)return At(delta>0?0:count-1);
        i+=delta>0?1:-1;
        return At(wrap?(i+count)%count:Math.Clamp(i,0,count-1));
    }
}
