namespace TLDVR.Core;

// Only actions that can actually be practised at a new spawn belong here.
// A cooking vessel is not a fire, a bandage is not an injury and a weapon
// in the inventory doesn't mean it is already on the right shoulder.
internal struct TrailPages
{
    private byte[] steps;
    internal int Length=>steps?.Length??0;
    internal int Topic=>Index==0?0:steps[Index-1];
    internal int Index { get; private set; }
    internal bool Finished { get; private set; }
    private bool armed;
    private int frame;

    // TLD also shows a default pack for ordinary inventories. Only a
    // backpack owned by this survivor qualifies for the equipment lesson.
    internal static bool CanPractisePack(bool owned,bool unavailable)=>owned && !unavailable;

    internal void Plan(bool pack,bool shoulder,bool light){
        var pages=new List<byte>{1,2,11};
        if(pack)pages.Add(4);
        if(shoulder)pages.Add(9);
        if(light)pages.Add(10);
        steps=pages.ToArray();
    }

    internal bool Step(bool focused,bool left,bool right,int tick,bool completed=false)
    {
        if(!focused){armed=false;return false;}
        if(Finished || tick==frame)return false;
        if(Index==0){
            if(!left && !right){armed=true;return false;}
            bool start=armed && left!=right;
            armed=false;
            if(!start)return false;
        }else if(!completed)return false;
        frame=tick;
        if(Index>0 && Index==Length){Index=0;Finished=true;}
        else Index++;
        return true;
    }
}