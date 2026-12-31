using System;

namespace TLDVR.Core;

// Layout in metres. Painted bounds differ from NGUI's transparent sprite boxes.
// Based on the FB522 1280x1400 stereo pair at a measured 38 mm column pitch.
internal static class WristStatusLayout
{
    // Dimensions in metres. The needs and the three smaller warnings share
    // top and bottom edges. Empty slots keep the same centre as occupied ones.
    internal const float Gap = .0095f;
    internal const float Circle = .014f, CircleBox = .030f;
    internal const float Pitch = Circle + Gap;
    private const float GroupHeight = Circle + Pitch;
    private const float Small = .0105f;
    private const float GroupWidth = GroupHeight + Gap + Small;
    // Centre the painted group in hand space, independent of the stored
    // F8 mount. In the previous layout the right column covered the digits.
    private const float CentreX = -.024f;
    internal const float Top = .011f;
    internal const float Bottom = Top - Pitch - .0175f;
    internal const float NeedsX = CentreX - (Gap + Small) / 2;
    internal const float StatusX = CentreX + (GroupWidth - Small) / 2;
    // Tiny optical correction for the asymmetrical sprites, in the hand plane.
    internal const float ScentX = StatusX - .001f, WindX = StatusX - .0005f;
    internal const float WindY = Top - Pitch / 2;
    internal const float ScentY = WindY + (GroupHeight - Small) / 2;
    internal const float LoadY = WindY - (GroupHeight - Small) / 2;
    // Fit each painted mark to the same square, compensating the different
    // transparent gutters in the native atlas. Preserve aspect and empty slots.
    internal const float ScentBox = Small * 2.58f;
    internal const float LoadBox = Small * 1.18f;
    internal const float WindBox = Small * 1.37f;
    internal const float HealthBox = GroupWidth * 1.20f;
    internal const float HealthX = CentreX + .0024f;
    internal const float SprintY = Bottom - Small * .5f - Gap - .002f;
    // Place time to the left of the two needs columns, in the same
    // calibrated plane. Opening the watch never shifts the other marks.
    internal const float ClockBox = .038f;
    internal const float ClockX = NeedsX - GroupHeight / 2 - Gap * .65f - ClockBox / 2;
    internal const float ClockY = WindY;
    internal const float Reach = .069f;
    internal const float Standoff = .011f;

    private static float Smooth(float value,float low,float high)
    {
        float t=Math.Clamp((value-low)/(high-low),0f,1f);
        return t*t*(3f-2f*t);
    }

    // Shared view for both eyes. No eye tracking required. A turned palm or
    // lost tracking never leaves a readable projection on the far surface.
    internal static float Opacity(float previous, float facing, float inView, float dt)
    {
        if(!float.IsFinite(facing+inView+dt+previous) || facing<=.36f || inView<=0f)return 0f;
        float target=Smooth(facing,.38f,.71f)*Smooth(inView,.743145f,.951057f);
        float step=Math.Clamp(dt,0f,.1f) / (target<previous?.085f:.12f);
        return previous+Math.Clamp(target-previous,-step,step);
    }
}
