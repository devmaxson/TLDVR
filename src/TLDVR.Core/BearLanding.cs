using System;

namespace TLDVR.Core;

// The animation starts at different distances even on the same level fixture.
// Establish one horizontal baseline from the root at contact. Neither the
// moving head bone nor the player's later head movement owns that baseline.
internal struct BearLanding
{
    private bool set;
    private float startDistance, elapsed;
    private float lowTime, settled;
    private bool returning;

    // The second weight transfer carries the entire mesh back, including
    // both supporting paws. Take out its common retreat once. Never follow
    // head bob, alternating swipes or the room-scale position of the eyes.
    public float Support(float mouthDepth,float mouthHeight,float left,float right,float dt)
    {
        if (!float.IsFinite(mouthDepth+mouthHeight+left+right+dt)) return settled;
        float step=Math.Clamp(dt,0f,.065f);
        if (!returning)
        {
            lowTime=elapsed>4f && mouthDepth<.5f && mouthHeight<-.10f ? lowTime+step:0;
            if (lowTime>.59f) returning=true;
        }
        if(returning && mouthHeight<.18f)
        {
            float retreat=MathF.Min(mouthDepth-.46f,MathF.Min(left,right)-.77f);
            settled=MathF.Max(settled,MathF.Min(settled+step*1.68f,Math.Clamp(retreat,0f,.385f)));
        }
        return settled;
    }

    public float Offset(float distance, float dt)
    {
        if (!set)
        {
            if (!float.IsFinite(distance) || distance < .001f) return 0;
            set = true;
            startDistance = distance;
        }
        else if (float.IsFinite(dt)) elapsed += Math.Clamp(dt,0f,.08f);

        // Hold clearance through the first descent and head sweep. Settle
        // once, then leave ordinary animation to the original rig.
        float t = Math.Clamp((elapsed-.83f)/1.32f,0f,1f);
        float depth = 2.09f - .44f * t*t*(3f-2f*t);
        return Math.Clamp(depth-startDistance,-.75f,.90f);
    }
}
