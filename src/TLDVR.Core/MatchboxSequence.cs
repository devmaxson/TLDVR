using System;
using System.Numerics;

namespace TLDVR.MatchboxLab;

public enum MatchPhase { Closed, Open, Held, AwaitingNativeIgnition, Burning }

public sealed class MatchboxSequence(StrikerStrip strip)
{
    private StrikeGesture _stroke;
    private bool _rightBoxHand;
    private int _boxId;
    private int _stripSide;
    public MatchPhase Phase { get; private set; }

    public bool TryOpen(int boxId, bool rightHand, int units, bool triggerPressed, bool otherHandFree)
    {
        if (boxId == 0 || units < 1 || !triggerPressed || !otherHandFree || Phase != MatchPhase.Closed)
            return false;
        _boxId = boxId;
        _rightBoxHand = rightHand;
        Phase = MatchPhase.Open;
        return true;
    }

    public bool TryExtract(int boxId, bool rightHand, bool gripPressed, Vector3 contactFromExposedMatch)
    {
        if (boxId != _boxId || rightHand == _rightBoxHand || !gripPressed || Phase != MatchPhase.Open
            || !(contactFromExposedMatch.LengthSquared() <= .035f * .035f)) return false;
        // Extraction closes the tray visually. Native accounting happens
        // later, once the strike has been accepted by TLD.
        Phase = MatchPhase.Held;
        return true;
    }

    public bool UpdateStrike(int boxId, bool rightHand, Vector3 tip, float seconds,
        bool bothHandsTracked, bool holdingBox, bool pinchingMatch, int side = 1)
    {
        if (Phase == MatchPhase.Burning) return false;
        if (boxId != _boxId || !bothHandsTracked || !holdingBox || (Phase == MatchPhase.Held && !pinchingMatch))
        {
            Cancel();
            return false;
        }
        if (rightHand == _rightBoxHand || Phase != MatchPhase.Held || (side != -1 && side != 1)) return false;
        if (_stroke == null || _stripSide != side)
        {
            _stripSide = side;
            _stroke = new StrikeGesture(strip);
        }
        if (!_stroke.Sample(tip, seconds, bothHandsTracked, holdingBox, pinchingMatch)) return false;
        Phase = MatchPhase.AwaitingNativeIgnition;
        return true;
    }

    public bool CompleteIgnition(int boxId, bool nativeBurning)
    {
        if (boxId != _boxId || Phase != MatchPhase.AwaitingNativeIgnition) return false;
        if (!nativeBurning)
        {
            Cancel();
            return false;
        }
        Phase = MatchPhase.Burning;
        return true;
    }

    public void Cancel()
    {
        _boxId = 0;
        _stroke = null;
        Phase = MatchPhase.Closed;
    }
}
