namespace TLDVR.Core;

// No inventory calls here. The caller reports successful transfers, not grip edges.
internal struct PackLesson
{
    internal enum Stage { Inactive, Shoulder, Take, Return, Close, Done }
    internal Stage Current { get; private set; }
    private int item;
    private float remaining;
    internal static bool Ready(bool visible,bool closing,float open)=>visible && !closing && open>=.86f;
    internal void Begin(){Current=Stage.Shoulder;item=0;remaining=120;}
    internal void Tick(float dt,bool open,bool stillHeld)
    {
        if(Current==Stage.Inactive)return;
        if(!float.IsFinite(dt) || (remaining-=Math.Max(0,dt))<=0){this=default;return;}
        if(Current==Stage.Close && !open){Current=Stage.Done;remaining=2.1f;}
        if(Current==Stage.Return && !stillHeld){item=0;Current=Stage.Take;}
        if(Current==Stage.Take && !open)Current=Stage.Shoulder;
        if(Current==Stage.Shoulder && open)Current=Stage.Take;
    }
    internal void Taken(int id)
    {
        if(Current!=Stage.Take || id==0)return;
        item=id;Current=Stage.Return;
    }
    internal void Stored(int id)
    {
        if(Current!=Stage.Return || id!=item)return;
        item=0;Current=Stage.Close;
    }
    internal bool Owns(int id)=>item!=0 && item==id;
}
