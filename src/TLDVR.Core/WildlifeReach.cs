namespace TLDVR.Core;

internal static class WildlifeReach
{
    // Do not mistake the tall native proximity and audio volumes for the
    // body lying on the ground. Distances are in world metres.
    internal static bool Contains(float x,float y,float z)
        => (x*x+z*z)/(.31f*.31f)+y*y/(.21f*.21f)<=1f;
}
