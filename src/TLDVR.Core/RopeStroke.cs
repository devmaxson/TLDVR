namespace TLDVR.Core;

// Signed vertical motion in tracking space. Do not feed the game's own
// upward body motion back into the measurement. Output is one native axis.
internal struct RopeStroke
{
    // At the pole of a scripted roll the two equivalent Euler solutions
    // differ by 180 degrees in yaw. Preserve the last climbing heading
    // during the fall. XR supplies the full tracked rotation afterwards.
    internal static float Heading(float yaw,float roll,bool falling,bool continuous,float last)
    {
        if(!falling)return yaw;
        if(continuous && float.IsFinite(last))return last;
        return roll>90f && roll<270f ? (yaw+180f)%360f : yaw;
    }

    internal bool Attached {get;private set;}
    internal float Velocity {get;private set;}
    // Animation cadence is native. Limit the length of the step, using the
    // distance the game actually accepted along its own rope last frame.
    // Deficit stays bounded and cannot drive the player after release.
    internal struct Step
    {
        private float last,remaining;
        private int dir;
        internal float Length(float t,float path,int direction,float speed,float dt,float top,float stride)
        {
            if(!float.IsFinite(t+path+speed+dt+top+stride) || dt<=0 || dt>.15f || t<0 || t>1 ||
               speed<=0 || Math.Abs(top)<.01f || stride<=0 || path<=0 || direction==0){
                this=default;
                return 0;
            }
            float distance=dir==direction ? (last-t)*path*direction : 0f;
            if(dir!=direction || distance<-.045f || distance>.35f)remaining=0f;
            else remaining-=Math.Max(0,distance);
            remaining=Math.Clamp(remaining+Math.Min(1.65f,speed)*dt,-.075f,.090f);
            last=t;dir=direction;
            return Math.Clamp(Math.Min(.05f,Math.Max(0,remaining))/(Math.Abs(top)*dt),0,stride);
        }
    }

    private bool armed;
    private float y,initial,filtered,quiet;
    private int direction;

    internal float Read(float height,float distance,bool pressed,bool held,float seconds)
    {
        Velocity=0;
        if(!float.IsFinite(height+distance+seconds) || seconds<0 || seconds>.15f ||
           !held || distance<0 || distance>.31f){
            this=default;
            return 0;
        }
        if(!Attached){
            if(pressed && distance<=.148f){
                Attached=true;
                initial=y=height;
            }
            return 0;
        }
        if(seconds<.0005f)return 0;
        float delta=y-height;
        y=height;
        if(Math.Abs(delta)>.056f+seconds*2.9f){this=default;return 0;}
        float speed=delta/seconds;
        filtered+=(speed-filtered)*(1-MathF.Exp(-seconds*32));
        quiet=Math.Abs(speed)<.036f?quiet+seconds:0;
        if(quiet>.062f){
            armed=false;filtered=0;direction=0;initial=height;return 0;
        }
        if(!armed){
            if(Math.Abs(initial-height)<.026f || Math.Abs(filtered)<.084f)return 0;
            direction=Math.Sign(initial-height);
            armed=true;
        }
        if(filtered*direction<-.085f){
            armed=false;direction=0;initial=height;return 0;
        }
        if(direction*filtered<.053f)return 0;
        Velocity=Math.Abs(filtered);
        return direction*Math.Clamp(Math.Abs(filtered)/.52f,.25f,1);
    }

    // Express the miss angle as a distance on a virtual arm-length plane.
    // The projected gesture is only available in the near climbing zone.
    internal static float Sight(float radius,float depth,float miss,float ahead)
        => !float.IsFinite(radius+depth+miss+ahead) || radius<.24f || radius>1.08f ||
           depth<.51f || depth>2.42f || radius>depth+.07f || ahead<.25f || miss<0
           ?float.PositiveInfinity:.74f*miss/depth;

    internal static float Together(float a,float b)
        =>a*b<0 ? 0 : Math.Abs(a)>Math.Abs(b) ? a : b;
}
