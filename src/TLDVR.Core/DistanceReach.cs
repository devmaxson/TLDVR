namespace TLDVR.Core;

// The pull starts at the real object's pose. The endpoint stays with the
// moving hand and remains under the existing calibrated pose resolver.
internal static class DistanceReach
{
    internal const float Limit=1.81f;
    internal const float Radius=.30f;
    internal const float EyeLimit=1.85f;
    // The local hand model is pitched relative to the OpenXR aim pose.
    // Accept the space between the two without extrapolating past either cap.
    internal const float HalfSegment=.66f;
    internal const float MinAlong=.19f;
    internal const float MaxAlong=MinAlong+2*HalfSegment;
    internal const float MaxPalmShift=.27f;
    internal static float AxisDistance(float along,float sidewaysSquared)
    {
        float gap=along-Math.Clamp(along,MinAlong,MaxAlong);
        return MathF.Sqrt(Math.Max(0,sidewaysSquared)+gap*gap);
    }

    // Distance to a finite cross-section joining the calibrated pointer and
    // relaxed hand. Slightly prefer the pointer for otherwise equal targets.
    internal static float Corridor(float along,float sideSquared,float towardHand,float handSlope)
    {
        if(!float.IsFinite(along) || !float.IsFinite(sideSquared) || !float.IsFinite(towardHand)
            || !float.IsFinite(handSlope) || along<=0f)return float.PositiveInfinity;
        float offset=Math.Clamp(towardHand,0f,Math.Clamp(handSlope*Math.Min(along,MaxAlong),0f,MaxPalmShift));
        float residual=AxisDistance(along,sideSquared-offset*(2*towardHand-offset));
        return residual+.14f*offset;
    }
    internal static float Resume(float lastPeak,float sinceExit)=>Focus(lastPeak,sinceExit,false);
    internal static float Duration(float metres,float degrees)
    {
        float time=Math.Min(.15f,Math.Max(metres/5.12f,degrees/1080f));
        return time<=1f/90f ? 0f : time;
    }

    internal static float Travel(float elapsed,float duration)
        =>duration<=0f ? 1f : Math.Clamp(elapsed/duration,0f,1f);

    // Prevent a long first pickup frame from using up a short flight.
    // Unity can resolve a grip in Update and again from the late hand pose.
    // Tick at most once and keep the pose attached to a moving destination.
    internal struct Flight
    {
        private int frame;
        private float duration;
        internal float Phase {get; private set;}
        internal void Start(int current,float length)
        {
            frame=current;duration=length;Phase=length<=0f?1f:0f;
        }
        internal float Tick(int current,float dt)
        {
            if(Phase>=1f || current==frame || !float.IsFinite(dt) || dt<=0f)return Phase;
            frame=current;
            float step=dt/duration;
            // Keep short, already-near poses short at native headset rates.
            float cap=duration>=.095f?.20f:Math.Min(1f,Math.Max(.20f,1f/(60f*duration)));
            Phase=Math.Min(1f,Phase+Math.Min(step,cap));
            if(Phase>.99998f)Phase=1;
            return Phase;
        }
    }

    internal static float Focus(float current,float seconds,bool selected)
        =>Math.Clamp(current+Math.Max(0f,seconds)*(selected?2f:-5f),0f,1f);

    internal static bool Better(float lateral,float distance,float score,float bestDistance,bool selected=false)
    {
        if(!float.IsFinite(distance) || distance<=0f || !float.IsFinite(lateral) ||
            lateral<0f || lateral>Radius)return false;
        float ratio=Score(lateral,distance,selected);
        return Math.Abs(ratio-score)<=.0001f ? distance<bestDistance : ratio<score;
    }

    // Retain a selected target through small pointing changes. A direct
    // surface hit still wins before this comparison.
    internal static float Score(float lateral,float distance,bool selected)
        =>lateral/distance*(selected?.80f:1f);

    // Independent envelopes for acquisition, stroke and the gaps in the ring.
    internal static float RingSize(float phase)=>.24f+.76f*EaseOut(phase,.47f);
    internal static float RingWidth(float phase)=>.48f-.37f*EaseOut(phase,.51f);
    internal static float RingGap(float phase)=>EaseOut(phase-.30f,.70f);
    private static float EaseOut(float elapsed,float duration)
    {
        float remaining=1f-Math.Clamp(elapsed/duration,0f,1f);
        return 1f-remaining*remaining*remaining;
    }
    internal static float PullPhase(float start,float travel)=>start*(1f-Math.Clamp(travel/.68f,0f,1f));
    internal static float PullOpacity(float travel)=>1f-Blend(travel-.72f,.28f);
    internal static float Blend(float elapsed,float duration)
    {
        float t=Math.Clamp(elapsed/duration,0f,1f);
        return t*t*(3f-2f*t);
    }
    internal static bool Eligible(float distance,float eyeDistance,float near)
        =>distance>near && distance<=Limit && eyeDistance<=EyeLimit && eyeDistance>0f;
}
