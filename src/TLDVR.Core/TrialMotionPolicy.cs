using System;
using System.Numerics;

namespace TLDVR.Core;

internal sealed class TrialCalibrationButtons
{
    private const float ChordWindow = .16f;
    private const float HoldSeconds = 1.15f;
    private float started;
    private int pending;
    private bool combining;
    private bool delivered;
    private bool consumed;
    internal bool InventoryPressed { get; private set; }
    internal bool RadialDown { get; private set; }
    internal bool Measure { get; private set; }
    internal bool Measuring => combining && !consumed;

    internal void Update(float now, bool available, bool x, bool y, bool xPressed, bool yPressed)
    {
        InventoryPressed = false;
        RadialDown = false;
        Measure = false;
        if (combining)
        {
            if (!available || !x || !y)
                consumed = true;
            if (!consumed && now - started >= HoldSeconds)
            {
                Measure = true;
                consumed = true;
            }
            if (!x && !y)
            {
                combining = false;
                consumed = false;
            }
            return;
        }

        if (!available || delivered)
        {
            InventoryPressed = xPressed || pending == 1;
            RadialDown = y || pending == 2;
            pending = 0;
            delivered = x || y;
            return;
        }

        if (x && y && (xPressed || yPressed)
            && (pending == 0 || now - started <= ChordWindow))
        {
            combining = true;
            started = now;
            pending = 0;
            return;
        }

        if (pending == 0)
        {
            if (!xPressed && !yPressed)
            {
                RadialDown = y;
                return;
            }
            pending = xPressed ? 1 : 2;
            started = now;
        }

        if ((pending == 1 ? x : y) && now - started < ChordWindow)
            return;

        InventoryPressed = pending == 1 || xPressed;
        RadialDown = pending == 2 || y;
        pending = 0;
        delivered = x || y;
    }
}

internal static class TrialMotionPolicy
{
    internal static bool PhysicalCrouch(bool current, float eyeDrop)
        => float.IsFinite(eyeDrop) && eyeDrop >= (current ? .22f : .35f);

    internal static float Delta(float from, float to)
    {
        float delta = (to - from) % 360f;
        if (delta > 180f) delta -= 360f;
        if (delta < -180f) delta += 360f;
        return delta;
    }

    internal static float FollowTorso(float torso, float head, float dt, bool settled)
    {
        float delta = Delta(torso, head);
        if (!settled || MathF.Abs(delta) < 49f)
            return torso;
        return torso + MathF.CopySign(MathF.Min(MathF.Abs(delta) - 48f, MathF.Max(0f, dt) * 215f), delta);
    }

    // Relative avatar yaw. The HMD and right-stick world rotation use their
    // existing paths. Use the same comfortable response throughout a held look.
    internal static float StepTorso(float current, float target, ref float speed, float dt, bool fast)
    {
        float error = Delta(current, target);
        if (MathF.Abs(error) <= .001f)
        {
            speed = 0f;
            return current;
        }
        dt = Math.Clamp(dt, 0f, .035f);
        float acceleration = fast ? 3600f : 540f;
        float limit = fast ? 440f : 105f;
        float goal = MathF.CopySign(MathF.Min(limit, MathF.Sqrt(2f * acceleration * MathF.Abs(error))), error);
        float nextSpeed = speed + Math.Clamp(goal - speed, -acceleration * dt, acceleration * dt);
        float step = .5f * (nextSpeed + speed) * dt;
        if (step * error > 0f && MathF.Abs(step) >= MathF.Abs(error))
        {
            speed = 0f;
            return current + error;
        }
        speed = nextSpeed;
        return current + step;
    }

    internal static Vector2 TurnSupport(Vector2 eye, Vector2 restEyeWorld, Vector2 lean)
        => eye - restEyeWorld - lean;
}
