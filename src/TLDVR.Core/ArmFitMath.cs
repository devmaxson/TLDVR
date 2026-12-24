using System;
using System.Numerics;

namespace TLDVR.FullBodyTrial;

internal static class ArmFitMath
{
    internal static float ArmScale(float measuredReach, float rigLength)
        => Math.Clamp(measuredReach / (rigLength * .999f), .85f, 1.14f);

    internal static float ShoulderLift(float outward, float elevation)
        => 13f * Smooth(.30f, .93f, outward) + 10f * Smooth(.05f, .72f, elevation);

    internal static float BodyRadius(float shoulderSpan)
        => Math.Clamp(shoulderSpan * .5f + .075f, .265f, .32f);

    internal static bool IsExtended(float outward, float elevation, float palmOutward, float reachRatio)
        => outward >= .88f && MathF.Abs(elevation) <= .24f && palmOutward >= .80f
            && reachRatio is >= .82f and <= 1.18f;

    internal static (float Reach, float Projection, float BendRadius) Triangle(float upper, float fore, float target)
    {
        float reach = Math.Clamp(target, MathF.Abs(upper - fore) + .0001f, upper + fore - .0001f);
        float projection = (upper * upper + reach * reach - fore * fore) / (2 * reach);
        return (reach, projection, MathF.Sqrt(MathF.Max(0, upper * upper - projection * projection)));
    }

    private static float Smooth(float start, float end, float value)
    {
        float ratio = Math.Clamp((value - start) / (end - start), 0f, 1f);
        return ratio * ratio * (3f - 2f * ratio);
    }
}

internal readonly struct HandPoseBasis
{
    private readonly Vector3 translation, x, y, z;
    private readonly Quaternion normalRotation;

    internal HandPoseBasis(Vector3 translation, Vector3 x, Vector3 y, Vector3 z, Quaternion normalRotation)
    {
        this.translation = translation;
        this.x = x;
        this.y = y;
        this.z = z;
        this.normalRotation = normalRotation;
    }

    internal Vector3 Point(Vector3 point)
        => translation + point.X * x + point.Y * y + point.Z * z;

    internal Vector3 Normal(Vector3 normal)
    {
        var rotated = Vector3.Transform(normal, normalRotation);
        var squared = rotated.LengthSquared();
        return squared > 1e-10f ? rotated / MathF.Sqrt(squared) : Vector3.Zero;
    }
}
