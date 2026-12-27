namespace TLDVR.Core;

internal struct BackpackTarget
{
    internal const float EntryDepth = -.045f;
    private float _lastInside;
    private bool _armed;

    // Retain a confirmed shoulder entry through a short release wobble.
    // The hand has to remain behind the head. No latch on a throw or reach.
    internal bool Sample(float lateral, float height, float forward, float time)
    {
        float side = MathF.Abs(lateral);
        if (side <= .59f && height >= -.55f && height <= .14f
            && forward >= -.62f && forward <= EntryDepth)
        {
            _lastInside = time;
            return _armed = true;
        }

        return _armed = _armed && time >= _lastInside && time - _lastInside <= .18f
            && side <= .64f && height >= -.60f && height <= .19f
            && forward >= -.67f && forward <= -.005f;
    }
}
