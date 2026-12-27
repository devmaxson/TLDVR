namespace TLDVR.Core;

// Preserve a click through the small twitch of squeezing or releasing the trigger.
// Once the ray leaves the slop radius this gesture stays a native drag until release.
internal struct MenuPressAnchor
{
    internal bool Stationary => radius>0;
    private float startX,startY,radius;
    internal void Filter(bool down,int height,ref float x,ref float y,bool faceButton=false)
    {
        if (down) {
            startX=x; startY=y; radius=height/(faceButton?40f:60f);
            return;
        }
        if (radius<=0) return;
        float dx=x-startX,dy=y-startY;
        if (dx*dx+dy*dy>radius*radius) { radius=0; return; }
        x=startX; y=startY;
    }
}

// NGUI may emit a fresh sound on every value step or hover change during a drag.
// Leave the slider's value, drag events and the native mouse path alone.
internal struct SliderFeedback
{
    internal bool Active, Dispatching;
    internal bool Played;
    internal bool Allow(bool held)
    {
        if (!Active || !(Dispatching || held)) return true;
        if (Played) return false;
        Played=true;
        return true;
    }
}
