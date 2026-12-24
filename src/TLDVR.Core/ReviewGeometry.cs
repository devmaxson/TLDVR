using System;
using System.Numerics;

namespace TLDVR.Core;

internal static class ReviewGeometry
{
    internal static Vector2 TurnPoint(Vector2 roomHead, Vector2 nativeCameraArm)
        => roomHead + nativeCameraArm;

    internal static bool TryFloorBias(float standingEye, float nativeEye, float ground, out float correction)
    {
        correction = ground - (nativeEye - standingEye);
        return float.IsFinite(correction) && MathF.Abs(correction) <= .25f;
    }

    internal static float FloorBiasAtNeutral(float measuredCorrection, float measuredNeutral, float currentNeutral)
        => measuredCorrection + (currentNeutral - measuredNeutral);

    internal static bool AlongKnifeHandle(float longitudinal, float length)
        => float.IsFinite(longitudinal) && float.IsFinite(length) && length > .015f
            && longitudinal >= -.51f * length && longitudinal <= -.12f * length;
}

