namespace TLDVR.Core;

internal static class FloorReach
{
    internal static float Down(bool seatedCrouch,float extra=0f) => (seatedCrouch ? .40f : .28f)+extra;
    internal static bool Eligible(float palm, float eye, bool crouching, bool seatedCrouch,float extra=0f) =>
        (crouching || eye < 1.28f) && palm >= -.12f && palm <= (seatedCrouch ? .48f : .32f)+extra;

    internal static bool Close(float height, float below, float sideSquared, bool seatedCrouch,float extra=0f) =>
        height >= -.32f && height <= .16f && below >= -.025f && below <= Down(seatedCrouch,extra)
        && sideSquared <= (.105f+extra) * (.105f+extra);
}
