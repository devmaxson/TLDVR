namespace TLDVR.Core;

internal struct TrailPages
{
    internal const int Count=11;
    private byte[] order;
    internal int Length=>order?.Length??Count;
    internal int Topic=>Index==0?0:order==null?Index:order[Index-1];

    internal void Plan(bool pack,bool vessel,bool wrap,bool ammunition,bool shoulder,bool light){
        var pages=new List<byte>{1,2,11};
        if(pack)pages.Add(4);
        if(shoulder)pages.Add(9);
        if(light)pages.Add(10);
        if(vessel){pages.Add(8);pages.Add(3);}
        if(wrap)pages.Add(5);
        if(ammunition)pages.Add(7);
        pages.Add(6);
        order=pages.ToArray();
        // Planning happens on the first grip edge, after Step entered page 1.
        Index=Math.Min(Index,1);
    }
    internal void SelectGear(int slot){
        if(order==null || slot<0 || slot>=order.Length || order[slot] is 1 or 2 or 4 or 6 or 11)
            throw new ArgumentOutOfRangeException(nameof(slot));
        Index=slot+1;
    }

    // Page zero is the untouched native quote with the optional help cue.
    internal int Index { get; private set; }
    private bool armed;
    private int frame;
    internal bool Step(bool focused,bool left,bool right,int tick)
    {
        if(!focused){armed=false;return false;}
        if(!left && !right){armed=true;return false;}
        if(!armed || tick==frame)return false;
        armed=false;frame=tick;
        if(left==right)return false;
        Index=Index==0?1:(Index+(right?1:-1)+Length+1)%(Length+1);
        return true;
    }
}
