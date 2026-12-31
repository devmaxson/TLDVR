using System;

namespace TLDVR.Core;

// The opening thumb must be free to reach the stick. The second press
// dismisses the wheel and is consumed until it has physically ended.
internal struct RadialToggle
{
    private bool released;
    internal bool Closing { get; private set; }

    internal bool KeepOpen(bool held,bool tracked)
    {
        if(!tracked || (released && held)) Closing=true;
        if(!held) released=true;
        return !Closing;
    }

    internal bool ConsumeAfterClose(bool held)
    {
        if(!held) this=default;
        return Closing;
    }
}

internal static class HandRadialSelection
{
    // TLD arm order starts with the four main axes, then the diagonal slots.
    private static readonly float[] Centres = { 90f, 0f, 180f, -90f, 135f, 45f, -135f, -45f };

    internal static float Angle(int sector)=>Centres[sector];

    public static int FromDisplacement(float x, float y, int previous)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y)) return -1;

        bool hasPrevious = previous >= 0 && previous < Centres.Length;
        float radius = hasPrevious ? .03f : .045f;
        if (x * x + y * y < radius * radius) return -1;

        float angle = Degrees(x, y);
        if (hasPrevious)
        {
            // Hold the existing arm for four degrees beyond either boundary.
            float delta = MathF.Abs(angle - Centres[previous]);
            if (MathF.Min(delta, 360f - delta) <= 26.5f) return previous;
        }
        return FromAngle(angle);
    }

    public static int FromStick(float x,float y,int previous)
    {
        // Use the existing eight sectors and their angular hysteresis.
        // The axes have already passed the user's stick dead zone.
        return FromDisplacement(.15f*x,.15f*y,previous);
    }

    public static int FromDirection(float x, float y) => FromAngle(Degrees(x, y));

    private static float Degrees(float x, float y) => MathF.Atan2(y, x) * (180f / MathF.PI);

    private static int FromAngle(float angle)
    {
        if (angle >= 67.5f && angle <= 112.5f) return 0;
        if (angle >= -22.5f && angle <= 22.5f) return 1;
        if (MathF.Abs(angle) >= 157.5f) return 2;
        if (angle >= -112.5f && angle <= -67.5f) return 3;
        if (angle > 112.5f) return 4;
        if (angle > 22.5f) return 5;
        return angle < -112.5f ? 6 : 7;
    }
}
