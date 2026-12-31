namespace TLDVR.Core;

// Sample in the frame of the opposite forearm. Translation and turning the
// whole body together cannot count as wrapping. The first contact pins the
// start, then winding and unwinding are signed until the final turn.
internal struct BandageTurns
{
    internal const float Revolutions=3f;
    private const float Finish=2*MathF.PI*Revolutions;
    private float lastX,lastY,time;
    private bool tracking;
    private int peak;
    internal float Phase {get; private set;}
    internal float Angle {get; private set;}
    internal bool Active {get; private set;}
    internal bool Completed {get; private set;}
    internal float Progress=>MathF.Min(1,MathF.Abs(Angle)/Finish);

    // The part leading to the roll leaves the sleeve tangentially. Only
    // drawing uses the tangent. The signed turn counter stays independent.
    internal static float ContactAngle(float turn,float sleeve,float distance)
    {
        if(sleeve<=0 || distance<=sleeve)return turn;
        float offset=MathF.Acos(Math.Clamp(sleeve/distance,0f,1f));
        float a=MathF.Abs(turn);
        if(offset<.0001f || a>=2f*offset)return turn-MathF.CopySign(Math.Min(a,offset),turn);
        // Ease the first contact without ever winding backwards.
        return MathF.CopySign(a*a/(4f*offset),turn);
    }

    internal enum Signal { Idle, Attach, Continue, Pulse, Complete, Abort }

    internal Signal Step(float x,float y,float axial,float now)
    {
        if(Completed)return Signal.Idle;
        float radius=MathF.Sqrt(x*x+y*y);
        bool valid=float.IsFinite(radius) && float.IsFinite(axial) && float.IsFinite(now);
        bool outside=!valid || radius>.29f || axial<-.03f || axial>.26f ||
                     (Active && (now-time>.6f || now<time));
        if(outside){
            var result=Active?Signal.Abort:Signal.Idle;
            this=default;
            return result;
        }
        if(!Active && (radius>.112f || axial<.032f || axial>.205f))return Signal.Idle;
        // A path through the arm has an undefined angle. Reacquire on the
        // next valid sample without credit for crossing the centre.
        if(radius<.033f){
            tracking=false;
            return Active?Signal.Continue:Signal.Idle;
        }
        x/=radius;y/=radius;
        bool first=!Active;
        if(first)Phase=MathF.Atan2(y,x);
        // A slow frame can leave a roll outside the initial contact radius.
        // Keep the laid cloth for a short interruption, but rebase the
        // direction without crediting any unobserved rotation. Repeated
        // stale samples never accumulate turns.
        if(tracking && now-time<=.25f){
            float delta=MathF.Atan2(lastX*y-lastY*x,lastX*x+lastY*y);
            // Reject discontinuities and tracking jumps across the arm.
            if(MathF.Abs(delta)<=MathF.Min(1.48f,(now-time)*17f+.095f) && now>time)
                Angle+=delta;
        }
        time=now;lastX=x;lastY=y;
        tracking=Active=true;
        if(MathF.Abs(Angle)>=Finish-.0002f){
            Angle=MathF.CopySign(Finish,Angle);
            Completed=true;
            return Signal.Complete;
        }
        int halfTurns=(int)(MathF.Abs(Angle)/MathF.PI);
        if(halfTurns>peak){peak=halfTurns;return Signal.Pulse;}
        return first?Signal.Attach:Signal.Continue;
    }
}
