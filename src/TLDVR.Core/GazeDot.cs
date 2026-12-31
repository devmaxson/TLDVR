namespace TLDVR.Core;

internal static class GazeDot
{
    // At arm's length the native sprite keeps its ordinary size and fade.
    // In the near field stereo disparity makes even a small dot obtrusive.
    internal static float Opacity(float depth)
    {
        if (depth <= .215f) return 0f;
        if (!(depth < .33f)) return 1f;
        float t = (depth - .215f) / .115f;
        return t * t * (3f - 2f * t);
    }
}
