namespace TLDVR.Core;

// Top-left hotspot in texture space. Size relative to the actual panel, so
// tracking is independent of panel distance, resolution and window aspect.
internal struct ClassicPointer
{
    internal static bool Inside(float x,float y,int width,int height) =>
        width>0 && height>0 && x>=0 && y>=0 && x<=width && y<=height;
    internal const float Tip=2.5f/32;
    internal static float Width(float aspect)=>Math.Clamp(.0625f/Math.Max(.1f,aspect),.022f,.05f);
    private bool sampled, mouse, previousPad;
    private float lastX,lastY;
    internal bool Show(bool panel,bool pad,float x,float y,bool click)
    {
        if(!panel || !float.IsFinite(x+y)){this=default;return false;}
        bool moved=sampled && (lastX!=x || lastY!=y);
        if(!sampled || pad!=previousPad)mouse=!pad;
        if(moved || click)mouse=true;
        sampled=true;lastX=x;lastY=y;previousPad=pad;
        return mouse;
    }

    private static bool Shape(int x,int y)
    {
        if(x<2 || y<2)return false;
        // Straight leading edge and one continuous diagonal from the
        // hotspot. Leave a notch on each side of the tilted shaft.
        int u=x-2,v=y-2;
        if(v<=17 && u<=v)return true;
        if(v>17 && u+v<=23)return true;
        int normal=2*u-v;
        return v>=15 && normal>=-5 && normal<=6 && u+2*v<=65;
    }
    internal static int Ink(int x,int y)
    {
        if(!Shape(x,y))return 0;
        for(int dy=-1;dy<=1;dy++)
            for(int dx=-1;dx<=1;dx++)
                if(!Shape(x+dx,y+dy))return 1;
        return 2;
    }
}
