namespace TLDVR.Core;

// Each stick press chooses a direction in the displayed layout, never a
// dialogue index. A neutral pass is required on focus or answer changes.
internal struct ReplyDirection
{
    private bool armed;
    public bool Active { get; private set; }

    public bool Read(bool available,float x,float y)
    {
        float square=x*x+y*y;
        if(!available || !float.IsFinite(square)){this=default;return false;}
        if(square<=.12f*.12f){armed=true; Active=false;}
        else if(armed && square>=.26f*.26f)Active=true;
        return Active;
    }

    public static float Score(float x,float y,float dx,float dy,bool current)
    {
        float product=(x*x+y*y)*(dx*dx+dy*dy);
        if(product<1e-10f || !float.IsFinite(product))return -1;
        float similarity=(x*dx+y*dy)/MathF.Sqrt(product);
        return similarity<.15f ? -1 : similarity+(current?.05f:0);
    }
}
