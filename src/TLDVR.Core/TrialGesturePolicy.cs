using System;

namespace TLDVR.Core;

internal sealed class TrialDressingGesture
{
    private bool consumed;

    internal bool Ready(bool grip, bool trigger)
    {
        if (!grip || !trigger)
        {
            consumed = false;
            return false;
        }
        return !consumed;
    }

    internal bool Blocks(bool grip, bool trigger) => grip && trigger && consumed;

    internal void Consume() => consumed = true;

    internal static bool WearOnRelease(bool continuousContact, bool released, float heldFor)
        => continuousContact && released && heldFor >= .12f;
}

internal static class TrialSurfacePolicy
{
    internal static float ForearmReturnOffset(float from, float to, float circumference, float t)
    {
        float shortSpan = to - from;
        float longSpan = shortSpan - MathF.CopySign(circumference, shortSpan);
        return from + t * longSpan;
    }
}
