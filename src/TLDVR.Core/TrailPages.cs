namespace TLDVR.Core;

internal struct TrailPages
{
    // At the loading quote only controller input is real. Inventory lessons
    // are planned separately, after the player has control of the new save.
    private static readonly byte[] Exercises={1,2,11,6};
    private byte[] gear;
    internal int Length=>(gear??Exercises).Length;
    internal int Topic=>Index==0?0:(gear??Exercises)[Index-1];
    internal int Index { get; private set; }
    internal bool Finished { get; private set; }
    private bool armed;
    private int frame;

    internal void Plan(bool pack,bool vessel,bool wrap,bool ammunition,bool shoulder,bool light){
        var pages=new List<byte>();
        if(pack)pages.Add(4);
        if(shoulder)pages.Add(9);
        if(light)pages.Add(10);
        if(vessel){pages.Add(8);pages.Add(3);}
        if(wrap)pages.Add(5);
        if(ammunition)pages.Add(7);
        this=default;
        gear=pages.ToArray();
    }
    internal void SelectGear(int slot){
        if(gear==null || slot<0 || slot>=gear.Length)
            throw new ArgumentOutOfRangeException(nameof(slot));
        Index=slot+1;
    }

    internal bool Step(bool focused,bool left,bool right,int tick,bool completed=false)
    {
        if(!focused){armed=false;return false;}
        if(gear!=null || Finished || tick==frame)return false;
        if(Index==0){
            if(!left && !right){armed=true;return false;}
            bool start=armed && left!=right;
            armed=false;
            if(!start)return false;
        }else if(!completed)return false;
        frame=tick;
        if(Index==Length){Index=0;Finished=true;}
        else Index++;
        return true;
    }
}
