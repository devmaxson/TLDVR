namespace TLDVR.Core;

internal struct TrailPages
{
    private byte[] steps;
    internal int Length=>steps?.Length??0;
    internal int Topic=>Index==0?0:steps[Index-1];
    internal int Index { get; private set; }
    internal bool Finished { get; private set; }
    private int frame;
    internal static bool CanPractisePack(bool motionControls,bool unavailable)=>motionControls && !unavailable;
    internal void Plan(bool pack,bool shoulder,bool light,bool adjust=false){
        // Pickup is taught on the first actual object in the world.
        var pages=new List<byte>{1,11};
        if(pack)pages.Add(4);
        if(shoulder)pages.Add(9);
        if(light)pages.Add(10);
        if(adjust)pages.Add(3);
        steps=pages.ToArray();
    }
    internal bool Step(bool focused,bool begin,int tick,bool completed=false){
        if(!focused || Finished || tick==frame || (Index==0?!begin:!completed))return false;
        frame=tick;
        if(Index>0 && Index==Length){Index=0;Finished=true;}
        else Index++;
        return true;
    }
}

// As in trader dialogue, gaze is the head ray, not a controller ray. No
// selection on a neutral head pose or on the first frame after tracking loss.
internal struct TrailInvitation
{
    internal const float Seconds=3f;
    internal int Target {get;private set;}
    internal float Progress {get;private set;}
    private bool armed;
    private ReplyDirection stick;
    internal bool Directional=>stick.Active;
    internal int Read(float skipAngle,float startAngle,float dt,bool ready,bool held,bool pressed,float x=0,float y=0,bool available=false){
        if(!ready || !(dt>=0 && dt<=.18f) || !float.IsFinite(skipAngle+startAngle)){
            this=default;return 0;
        }
        bool prior=stick.Active;
        bool directional=stick.Read(available,x,y);
        int side=skipAngle<startAngle?-1:1;
        float angle=Math.Min(skipAngle,startAngle);
        if(directional){
            // Only the two horizontal choices exist in this layout.
            side=MathF.Abs(x)<.20f || MathF.Abs(y)>MathF.Abs(x)*1.3f?0:Math.Sign(x);
        }else if(angle>=(side==Target?7f:5.8f))side=0;
        bool confirm=armed && pressed && side==Target && prior==directional;
        armed=!held;
        if(side!=Target || prior!=directional){Target=side;Progress=0;}
        else if(side!=0)Progress=Math.Min(1,Progress+Math.Min(dt,.10f)/Seconds);
        return (confirm || Progress>=1f)?side:0;
    }
}
