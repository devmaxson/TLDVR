using System.Numerics;

namespace TLDVR.MatchboxLab;

internal static class WoodMatchDrawerLayout
{
    internal const float Travel = .058f;
    internal const float HalfLength = .045f;
    internal const float HalfWidth = .020f;
    internal const float Floor = .003f;
    internal const float Rim = .014f;
    internal const float Headroom = .008f;
    internal const float StickHeight = .009f;
    internal const float Spacing = .009f;
    internal const float ShaftGrip = .010f;
    internal const float MinUpright = .5f;
    internal const float NegativeStripHeight = .0125f;
    internal const float PositiveStripHeight = .00925f;
    internal const float StripWidth = .0045f;
    // The sample point is the centre of the match head. Its outer surface
    // can still touch the textured strip when the centre is just off it.
    internal const float HeadContactWidth = StripWidth + 2f * .002f;

    internal static bool AllowsOpening(float upDot, bool paper=false) => upDot >= (paper ? .05f : MinUpright);

    // Both original long faces carry a striker, at different heights in the UV atlas.
    internal static int StrikerSide(float z, float midPlane) => z < midPlane ? -1 : 1;

    internal static Vector3 ToStriker(Vector3 localTip, int side, float faceZ, float centreX, Vector3 scale)
    {
        float height = side < 0 ? NegativeStripHeight : PositiveStripHeight;
        return new((localTip.X - centreX) * scale.X, (localTip.Y - height) * scale.Y,
            side * (localTip.Z - faceZ) * scale.Z);
    }
    internal static bool AllowsPickup(float upDot, float palmHeight, float tipHeight, bool paper=false) =>
        AllowsOpening(upDot,paper) && palmHeight > Rim - StickHeight && tipHeight >= 0f;

    // The thin tail points out of the box. Reversing the mesh requires
    // placing its actual minimum, rather than its pivot, at the exposed end.
    internal static float StickOrigin(float nativeMinimum) => HalfLength - Headroom + nativeMinimum;

    internal static float StickLane(int slot, int count) => (slot - (count - 1) * .5f) * Spacing;
}
