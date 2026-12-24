using System;
using System.Numerics;

namespace TLDVR.Core;

internal sealed class KnifeCutMotion
{
    private bool _hasPrevious;
    private Vector3 _previous;
    private float _last;
    private float _start;
    private float _travel;
    private int _steps;
    private int _direction;

    internal bool Moving => _steps > 0;
    internal float StartedAt => _start;

    internal void Reset()
    {
        _hasPrevious = false;
        _travel = 0f;
        _steps = 0;
        _direction = 0;
    }

    internal bool Sample(Vector3 midpoint, Vector3 alongBlade, float time)
    {
        float deltaTime = time - _last;
        Vector3 movement = midpoint - _previous;
        float distance = movement.Length();
        float draw = Vector3.Dot(movement, alongBlade);
        if (!_hasPrevious || deltaTime > .1f || distance > .15f)
        {
            Reset();
            _hasPrevious = true;
            _previous = midpoint;
            _last = time;
            return false;
        }
        if (deltaTime <= 0f) return false;
        _previous = midpoint;
        _last = time;

        // A draw in either direction is valid. Taps, side slaps and distant
        // repositioning don't accumulate into the same cut.
        if (distance < .0015f || Math.Abs(draw) < distance * .55f)
        {
            _travel = 0f;
            _steps = 0;
            return false;
        }
        int direction = draw > 0f ? 1 : -1;
        if (_steps == 0 || direction != _direction || time - _start > .28f)
        {
            _start = time - deltaTime;
            _direction = direction;
            _travel = 0f;
            _steps = 0;
        }
        _travel += Math.Abs(draw);
        _steps++;
        return _steps >= 2 && _travel >= .028f && time - _start >= .035f;
    }
}
