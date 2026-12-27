using System;
using System.Numerics;

namespace TLDVR.MatchboxLab;

// Coordinates in metres relative to the box, with the striker along X,
// across Y, and its outward face normal along Z.
public readonly record struct StrikerStrip(float Length, float Width);

public sealed class StrikeGesture(StrikerStrip strip)
{
    private const float MinimumSpeed = .12f;
    private const float MaximumSpeed = 4f;
    private Vector3 _start, _last;
    private float _startedAt, _lastAt, _lastMotion;
    private bool _hasLast, _used;
    public bool InContact { get; private set; }

    public bool Sample(Vector3 tip, float seconds, bool tracked, bool holdingBox, bool pinchingMatch)
    {
        if (_used) return false;
        if (!tracked || !holdingBox || !pinchingMatch || !float.IsFinite(seconds)
            || !float.IsFinite(tip.LengthSquared()))
        {
            _hasLast = InContact = false;
            return false;
        }

        // Clip the whole path of the head relative to the moving box.
        // Count only travel on the abrasive surface, even on a dropped frame.
        var from = _last;
        float dt = seconds - _lastAt;
        if (_hasLast && dt == 0f) return false;
        _last = tip;
        _lastAt = seconds;
        var d = tip - from;
        bool continuous = _hasLast && dt > 0f && dt <= .09f && d.Length() <= MaximumSpeed * dt;
        _hasLast = true;
        float enter = 0f, exit = 1f;
        if (!continuous || !Clip(from.X, d.X, -strip.Length / 2, strip.Length / 2, ref enter, ref exit)
            || !Clip(from.Y, d.Y, -strip.Width / 2, strip.Width / 2, ref enter, ref exit)
            || !Clip(from.Z, d.Z, -.003f, .004f, ref enter, ref exit))
        {
            InContact = false;
            return false;
        }
        // OpenXR can repeat one pose across several render frames. Stationary
        // samples preserve short strokes, while a rest starts a new stroke.
        bool moving = Math.Abs(d.X) >= .0004f;
        if (!InContact || enter > 0f || seconds - _startedAt > .35f
            || seconds - dt - _lastMotion > .09f || (moving && (from.X - _start.X) * d.X < 0f))
        {
            _start = from + d * enter;
            _startedAt = seconds - dt * (1f - enter);
        }
        InContact = exit >= 1f;
        if (!moving) return false;
        _lastMotion = seconds;
        var travel = from + d * exit - _start;
        float span = seconds - dt * (1f - exit) - _startedAt;
        float along = Math.Abs(travel.X);
        if (span <= 0f || along < Math.Min(.019f, strip.Length * .33f)
            || along < 2f * Math.Abs(travel.Y) || along < MinimumSpeed * span) return false;
        return _used = true;
    }

    private static bool Clip(float p, float d, float min, float max, ref float enter, ref float exit)
    {
        if (Math.Abs(d) < 1e-8f) return p >= min && p <= max;
        float a = (min - p) / d, b = (max - p) / d;
        enter = Math.Max(enter, Math.Min(a, b));
        exit = Math.Min(exit, Math.Max(a, b));
        return enter < exit;
    }
}
