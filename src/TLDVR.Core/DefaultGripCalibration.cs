using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Recorded F8 development corrections, in the existing profile frame.
    // The F8 store still contains only player edits and uses full corrections.
    private static readonly Dictionary<string, GripCalibrationPose> DefaultGripCorrections = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bow:left"] = Correction(new(-.01f, .051140342f, .058968477f), new(0f, 0f, -4f), closure: .125f),
        ["bow:right"] = Correction(new(.00014367729f, .05114034f, .06033548f), new(3.5472732f, 0f, -4.23322f), closure: .125f),
        ["flare:left"] = Correction(new(.005f, 0f, -.055f), new(0f, 0f, -4f)),
        ["flare:right"] = Correction(new(.014056357f, 0f, .00980794f), new(0f, 0f, -2f)),
        ["flashlight:left:alternate"] = Correction(new(-.009740583f, 0f, -.010667459f), new(0f, -5.100566f, 0f),
            new(0f, .014024317f, 0f), -.080584615f),
        ["flashlight:right:alternate"] = Correction(new(-.0042081554f, -.0014685612f, -.0063544824f),
            new(6.0655036f, -6.742041f, 0f), closure: -.1608094f),
        ["flashlight:left:forward"] = Correction(new(-.0039710603f, .050760135f, .038563f), new(-52.1466f, -2f, 0f),
            new(32.594566f, -14.94041f, -6.999206f), -.1849204f),
        ["flashlight:right:forward"] = Correction(new(-.007863273f, .060760137f, .038563f), new(-52.13519f, 4.2575736f, -.3401134f),
            new(-43.661575f, 13.258517f, 0f), -.120299116f),
        ["hacksaw:right"] = Correction(new(.033860456f, -.057402175f, -.3054532f), new(1.7963176f, -101.55102f, 3.601876f)),
        ["hatchet:left"] = Correction(new(.018f, 0f, -.01f), new(10f, 0f, -4f)),
        ["hatchet:right"] = Correction(default, default),
        ["prybar:right"] = Correction(new(-.07f, -.09f, -.045f), new(-110f, 172f, 0f), closure: -.25f),
        // Level the pan in the neutral controller frame, rotating the hand
        // and handle together so the measured finger contact stays intact.
        ["generic:GEAR_Skillet:left"] = Correction(default, default, new(-34.02f, 7.93f, -11.71f)),
        ["generic:GEAR_Skillet:right"] = Correction(default, default, new(36f, 0f, 0f)),
    };

    private static readonly GripCalibrationPose DefaultHammerLeft = Correction(default, default, closure: -.125f);
    private static readonly GripCalibrationPose DefaultHammerRight = Correction(default, default, closure: -.175f);

    private static GripCalibrationPose Correction(Vector3 position, Vector3 euler, Vector3 handEuler = default, float closure = 0f) =>
        new() { Position = position, Euler = euler, HandEuler = handEuler, HandClosure = closure };

    private GripCalibrationPose StoredOrDefaultGripCorrection(string key) =>
        _gripCalibrationPoses.GetValueOrDefault(key) ?? DefaultGripCorrections.GetValueOrDefault(key);

    private static GripCalibrationPose CopyGripCorrection(GripCalibrationPose source) => new()
    {
        Position = source.Position,
        Euler = source.Euler,
        HandEuler = source.HandEuler,
        HandClosure = source.HandClosure,
        HandThumb = source.HandThumb,
    };
}
