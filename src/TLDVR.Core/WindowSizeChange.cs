namespace TLDVR.Core;

// Windowed mode, display changes and XR resume can produce several sizes
// before the desktop settles. The render target and NGUI must agree in pixels.
internal struct WindowSizeChange
{
    internal int Width,Height;
    private float due;
    internal bool Pending=>Width!=0;
    internal static bool Valid(int w,int h,int limit)=>w>=320 && h>=200 && w<=limit && h<=limit;

    internal bool Ready(int w,int h,int currentW,int currentH,int limit,float now)
    {
        if(w==currentW && h==currentH){this=default;return false;}
        if(!Valid(w,h,limit)){this=default;return false;}
        if(w!=Width || h!=Height){
            Width=w;Height=h;due=now+.25f;
            return false;
        }
        if(now<due)return false;
        due=now+5f;
        return true;
    }
}
