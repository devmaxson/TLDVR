using System;
using System.Numerics;

namespace TLDVR.MatchboxLab;

// Coordinates in metres relative to the box, with the striker along X,
// across Y, and its outward face normal along Z.
public readonly record struct StrikerStrip(float Length, float Width);

public sealed class StrikeGesture(StrikerStrip strip)
{
    private const float ContactTolerance = .005f;
    private const float InsideTolerance = .002f;
    private const float MinimumSpeed = .18f;
    private const float MaximumSpeed = 4f;
    private const float MinimumSampleTravel = .0006f;
    private Vector3 _start;
    private Vector3 _last;
    private float _startedAt;
    private float _lastAt;
    private bool _inContact;
    private bool _used;
    private int _samples;

    public bool Sample(Vector3 tip, float seconds, bool tracked, bool holdingBox, bool pinchingMatch)
    {
        if (_used) return false;
        if (!tracked || !holdingBox || !pinchingMatch || !FitsStrip(tip) || !float.IsFinite(seconds))
        {
            _inContact = false;
            return false;
        }

        if (!_inContact)
        {
            StartContact(tip, seconds);
            return false;
        }

        float span = seconds - _startedAt;
        float elapsed = seconds - _lastAt;
        float movement = Vector3.Distance(tip, _last);
        if (elapsed == 0f) return false;
        if (elapsed < 0f || elapsed > .09f || span > .35f || movement > MaximumSpeed * elapsed)
        {
            _inContact = false;
            return false;
        }
        if (movement < MinimumSampleTravel)
        {
            // Idle contact is a starting point. Repeated almost identical
            // poses must not make one later tracking jump a complete stroke.
            if (_samples == 1 || elapsed > .055f) StartContact(tip, seconds);
            return false;
        }

        _last = tip;
        _lastAt = seconds;
        _samples++;
        float alongStrip = Math.Abs(tip.X - _start.X);
        float acrossStrip = Math.Abs(tip.Y - _start.Y);
        if ((_samples < 3 && (elapsed<.008f || alongStrip<.024f)) || alongStrip < Math.Min(.019f, strip.Length * .33f)
            || alongStrip < 2f * acrossStrip
            || alongStrip < MinimumSpeed * span) return false;

        _used = true;
        return true;
    }

    private bool FitsStrip(Vector3 tip) =>
        Math.Abs(tip.X) <= strip.Length / 2f
        && Math.Abs(tip.Y) <= strip.Width / 2f
        && tip.Z >= -InsideTolerance && tip.Z <= ContactTolerance;

    private void StartContact(Vector3 tip, float seconds)
    {
        _start = _last = tip;
        _startedAt = _lastAt = seconds;
        _inContact = true;
        _samples = 1;
    }
}
