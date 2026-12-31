namespace TLDVR.Core;

// Panel_Inventory queries both axes twice before the single native Navigate.
// Decide once per frame. Never write the index, scroll position or native input.
internal struct InventoryStick
{
    internal const double InitialDelay = 1.0, RepeatDelay = .20;
    private const float Enter = .50f, Release = .16f;
    private int frame, generation, owner, dx, dy;
    private bool sampled, ready, emit;
    private double next, lastPoll;
    internal bool Repeating { get; private set; }

    internal static bool CanRepeat(int slot,int count,int columns,int x,int y)
    {
        if(slot<0 || slot>=count || columns<1)return false;
        int target=slot+x-y*columns;
        return target>=0 && target<count && (x==0 || target/columns==slot/columns);
    }

    internal (int x,int y) Read(bool secondary,int id,int focus,double time,
        float lx,float ly,float rx,float ry)
    {
        if (!sampled || generation != focus || id != frame)
        {
            // Native navigation pauses briefly after a selection, even at high FPS.
            // Panel changes reset separately. A short native cooldown is not a release.
            if (!sampled || generation != focus || id<frame || (id-frame>1 && time-lastPoll>.50))
                this = default;
            sampled=true;
            lastPoll=time;
            Repeating=false;
            frame=id;
            generation=focus;
            emit=false;
            float left=lx*lx+ly*ly, right=rx*rx+ry*ry;
            if (!float.IsFinite(left+right) || !double.IsFinite(time))
                this=default;
            else if (left<=Release*Release && right<=Release*Release)
            {
                owner=0;
                ready=true;
            }
            else if (ready && MathF.Max(left,right)>=Enter*Enter)
            {
                ready=false;
                owner=left>=right ? 1 : 2;
                float x=owner==1 ? lx : rx, y=owner==1 ? ly : ry;
                bool horizontal=MathF.Abs(x)>MathF.Abs(y);
                dx=horizontal ? Math.Sign(x) : 0;
                dy=horizontal ? 0 : Math.Sign(y);
                emit=true;
                next=time+InitialDelay;
            }
            else if (owner!=0)
            {
                float x=owner==1 ? lx : rx, y=owner==1 ? ly : ry;
                float along=x*dx+y*dy, across=MathF.Abs(x*dy-y*dx);
                // Reversing or rotating without centering must not keep scrolling.
                if (along<=Release || across>along+.18f) owner=0;
                else if (time>=next && along>=.32f)
                {
                    emit=true;
                    Repeating=true;
                    next=time+RepeatDelay;
                }
            }
        }
        return emit && owner==(secondary?2:1) ? (dx,dy) : default;
    }
}
