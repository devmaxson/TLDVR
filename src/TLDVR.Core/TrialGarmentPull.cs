using System;
using System.Numerics;

namespace TLDVR.Core;

internal enum TrialPullDirection
{
    AwayFromWrist,
    Up,
    Forward,
    ForwardOrDown,
    AwayFromContact,
}

internal sealed class TrialGarmentPull
{
    private const float ReleaseTravel = .08f;
    private const float ReleaseSpeed = .90f;
    private const float FirmTravel = .025f;
    private float lastTime;
    private float lastDistance;
    private float fastDistance;
    private float nextPulse, sustainedSince;

    internal float Speed { get; private set; }

    internal static bool ContactLost(float distance)
        => !float.IsFinite(distance) || distance >= .26f;

    internal void Begin(float time)
    {
        lastTime = time;
        lastDistance = 0f;
        Speed = fastDistance = 0f;
        nextPulse = time + .05f;
        sustainedSince = -1f;
    }

    internal bool Update(float distance, float time, out float tension, float heldTravel = .135f)
    {
        tension = 0f;
        if (!float.IsFinite(distance) || !float.IsFinite(time)) return false;
        float dt = time - lastTime;
        if (dt <= 0f) return false;
        float step = distance - lastDistance;
        lastTime = time;
        lastDistance = distance;
        // A tracking discontinuity or blocked frame must not detach clothing.
        if (dt > .075f || MathF.Abs(step) > .10f)
        {
            Speed = fastDistance = 0f;
            sustainedSince = -1f;
            return false;
        }

        float sampleSpeed = step / dt;
        Speed += (sampleSpeed - Speed) * Math.Clamp(dt / .032f, 0f, 1f);
        fastDistance = sampleSpeed >= .64f ? fastDistance + step : 0f;
        if (distance >= ReleaseTravel && Speed >= ReleaseSpeed && fastDistance >= FirmTravel)
            return true;

        if (distance < heldTravel || Speed < -.07f) sustainedSince = -1f;
        else if (sustainedSince < 0f) sustainedSince = time;
        else if (time - sustainedSince >= .12f) return true;

        if (time >= nextPulse && distance >= .012f && (Speed >= .075f || sustainedSince >= 0f))
        {
            float stretch = Math.Clamp(distance / ReleaseTravel, 0f, 1f);
            float effort = Math.Clamp(Speed / ReleaseSpeed, 0f, 1f);
            tension = .075f + .22f * MathF.Max(stretch, effort);
            nextPulse = time + .065f;
        }
        return false;
    }

    internal static float Distance(Vector3 at, Vector3 contact, TrialPullDirection direction)
    {
        var delta = at - contact;
        return direction switch
        {
            TrialPullDirection.AwayFromWrist => Vector3.Distance(at, Vector3.Zero) - contact.Length(),
            TrialPullDirection.Up => delta.Y,
            TrialPullDirection.Forward => delta.Z,
            TrialPullDirection.ForwardOrDown => MathF.Max(delta.Z, -delta.Y),
            _ => delta.Length(),
        };
    }
}
