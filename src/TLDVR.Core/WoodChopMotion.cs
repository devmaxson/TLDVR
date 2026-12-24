using System;
using System.Numerics;

namespace TLDVR.Core;

internal sealed class WoodChopMotion
{
    private Vector3 _previous;
    private float _previousAt = float.NaN;
    private int _swingSamples;
    internal float Elapsed { get; private set; }
    internal float Travel { get; private set; }
    internal float Downward { get; private set; }
    internal float SharpEdgeAlignment { get; private set; }
    internal int MovingSamples => _swingSamples;

    public void Reset()
    {
        _previousAt = float.NaN;
        _swingSamples = 0;
    }

    public bool Sample(Vector3 blade, Vector3 cuttingDirection, float seconds)
    {
        var displacement = blade - _previous;
        float elapsed = seconds - _previousAt;
        float travel = displacement.Length();
        Elapsed = float.IsFinite(elapsed) ? elapsed : 0f;
        Travel = float.IsFinite(travel) ? travel : 0f;
        Downward = travel > 0f ? -displacement.Y / travel : 0f;
        SharpEdgeAlignment = travel > 0f ? Vector3.Dot(displacement, cuttingDirection) / travel : 0f;
        // A runtime can repeat its most recent device pose between samples.
        // Carry the elapsed time through a short hold so average speed remains real.
        if (elapsed == 0f || (elapsed > 0f && elapsed <= .075f && travel < .0008f)) return false;
        _previous = blade;
        _previousAt = seconds;

        if (!(elapsed >= .003f && elapsed <= .075f && travel <= 9f * elapsed &&
            Downward >= .23f && SharpEdgeAlignment >= .55f))
        {
            _swingSamples = 0;
            return false;
        }

        if (travel < 1.05f * elapsed)
        {
            // A valid swing can decelerate at the next contact sample. Allow
            // the follow-through once, and only while the edge is still moving.
            bool followThrough = _swingSamples == 2 && elapsed <= .06f && travel >= .8f * elapsed;
            _swingSamples = followThrough ? 1 : 0;
            return followThrough;
        }

        _swingSamples = Math.Min(2, _swingSamples + 1);
        return _swingSamples == 2;
    }
}
