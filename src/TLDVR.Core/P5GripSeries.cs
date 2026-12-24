using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private const string GripSeriesKeyPrefix = "f8-item:";
    private readonly bool _useGripSeries = Environment.GetEnvironmentVariable("TLDVR_F8_SERIES") == "1";
    private bool _gripSeriesArmed;
    private string _gripSeriesDraftKey;
    private GripCalibrationPose _gripSeriesDraft;
    private GripCalibrationPose _gripSeriesBaseline;
    private GearItem _gripSeriesGear;
    private int _gripSeriesSavedCount;
    private bool _gripSeriesSaved, _gripSeriesSaveFailed;
    private P5HudText _gripSeriesHint;
    private float _nextGripSeriesHudAttempt;
    private string _gripSeriesItemLabel;
    private (string Item, GripCalibrationMode Mode, string Status, int Count) _gripSeriesDisplayed;

    private static string GripSeriesKey(GearItem gear, string legacyKey) => $"{GripSeriesKeyPrefix}{gear.name}:{legacyKey}";

    private bool GripSeriesPanelBlocked => !_sessionStarted || _menuWasOpen || _inspectModeActive;

    private bool UpdateGripSeriesSelection()
    {
        if (GripSeriesPanelBlocked) return false;
        if (Input.GetKeyDown(KeyCode.F8))
        {
            _gripSeriesArmed = !_gripSeriesArmed;
            _gripCalibrationMode = GripCalibrationMode.Item;
            ResetGripSeriesSelection();
        }
        if (!_gripSeriesArmed) return false;
        var hand = _rightPhysicalGrab;
        if (!HandOwnsItem(hand))
        {
            if (_calibrationHand != null) ResetGripSeriesSelection();
            return false;
        }
        var gear = hand.NativeEquippedItem ?? hand.HeldItem;
        if (gear == null) return false;
        var profile = GripProfiles.Resolve(gear.name);
        bool alternate = hand.NativeAlternateGripTarget;
        var suffix = profile.Kind == GripProfileKind.Flashlight ? alternate ? ":alternate" : ":forward" : string.Empty;
        var key = GripSeriesKey(gear, $"{GetGripCalibrationItemKey(gear, profile)}:right{suffix}");
        if (_gripSeriesGear != gear || _gripSeriesDraftKey != key)
        {
            ResetGripSeriesSelection();
            var baseline = GetGripCalibrationPose(gear, true, create: false, alternate);
            _gripSeriesBaseline = baseline == null ? new GripCalibrationPose() : CopyGripCorrection(baseline);
            _gripSeriesDraft = CopyGripCorrection(_gripSeriesBaseline);
            _gripSeriesDraftKey = key;
            _gripSeriesGear = gear;
            _gripSeriesSaved = _gripCalibrationPoses.ContainsKey(key);
            _gripSeriesItemLabel = (gear.DisplayNameWithCondition ?? gear.name)
                + (suffix.Length == 0 ? "" : alternate ? " (gedreht)" : " (normal)");
            _calibrationHand = hand;
        }
        return true;
    }

    private void ResetGripSeriesSelection()
    {
        _gripSeriesDraftKey = null;
        _gripSeriesDraft = null;
        _gripSeriesBaseline = null;
        _gripSeriesGear = null;
        _gripSeriesItemLabel = null;
        _gripSeriesSaved = _gripSeriesSaveFailed = false;
        _calibrationHand = null;
    }

    private bool SaveGripSeriesDraft()
    {
        var key = _gripSeriesDraftKey;
        if (key == null || _gripSeriesDraft == null) return false;
        bool existed = _gripCalibrationPoses.TryGetValue(key, out var previous);
        _gripCalibrationPoses[key] = CopyGripCorrection(_gripSeriesDraft);
        _gripSeriesSaveFailed = !SaveGripCalibrationStore();
        if (_gripSeriesSaveFailed)
        {
            if (existed) _gripCalibrationPoses[key] = previous;
            else _gripCalibrationPoses.Remove(key);
            return false;
        }
        if (!existed) _gripSeriesSavedCount++;
        _gripSeriesSaved = true;
        _gripSeriesBaseline = CopyGripCorrection(_gripSeriesDraft);
        return true;
    }

    private bool GripSeriesHasChanges => _gripSeriesDraft != null &&
        (!_gripSeriesDraft.Position.Equals(_gripSeriesBaseline.Position) ||
         !_gripSeriesDraft.Euler.Equals(_gripSeriesBaseline.Euler) ||
         !_gripSeriesDraft.HandEuler.Equals(_gripSeriesBaseline.HandEuler) ||
         _gripSeriesDraft.HandClosure != _gripSeriesBaseline.HandClosure ||
         _gripSeriesDraft.HandThumb != _gripSeriesBaseline.HandThumb);

    private void UpdateGripSeriesHint()
    {
        var head = (_xrWorldCamera ?? _worldCamera)?.transform;
        bool visible = _gripSeriesArmed && !GripSeriesPanelBlocked && head != null;
        if (_gripSeriesHint?.Root != null) _gripSeriesHint.Root.SetActive(visible);
        if (!visible) return;
        if (_gripSeriesHint?.Root == null)
        {
            if (Time.unscaledTime < _nextGripSeriesHudAttempt) return;
            _nextGripSeriesHudAttempt = Time.unscaledTime + 1f;
            _gripSeriesHint = CreateP5HudText("TLDVR-F8-Testplatz", 700, 110, 22);
            if (_gripSeriesHint?.Root == null) return;
            _gripSeriesHint.Label.effectStyle = UILabel.Effect.Outline;
            _gripSeriesHint.Label.effectColor = new Color(.03f, .05f, .08f, .92f);
            _gripSeriesDisplayed = default;
        }
        var hint = _gripSeriesHint;
        if (_gripSeriesGear != null && _physicalItemInfoGear == _gripSeriesGear &&
            _physicalItemInfoSource == PhysicalItemInfoSource.WorldPickup)
            HidePhysicalItemInfo();
        string status = _gripSeriesSaveFailed ? "Speichern fehlgeschlagen"
            : GripSeriesHasChanges ? "Ungespeichert" : _gripSeriesSaved ? "Gespeichert" : "Offen";
        var display = (_gripSeriesItemLabel, _gripCalibrationMode, status, _gripSeriesSavedCount);
        if (_gripSeriesDisplayed != display)
        {
            _gripSeriesDisplayed = display;
            var mode = _gripCalibrationMode == GripCalibrationMode.HandPose ? "Handpose" : "Objekt";
            var help = _gripCalibrationMode == GripCalibrationMode.HandPose
                ? "Pos1/Ende Finger   Einfg/Entf Daumen   Enter speichern"
                : "Pfeile/Bild bewegen   rechte Strg drehen   Enter speichern";
            hint.Label.text = _gripSeriesItemLabel == null
                ? $"F8 Testplatz | {_gripSeriesSavedCount} gespeichert\nGegenstand rechts greifen   F8 beendet"
                : $"{_gripSeriesItemLabel}\nRechts | {mode} (F9) | {status} | {_gripSeriesSavedCount} gespeichert\n{help}";
        }
        hint.Root.transform.SetPositionAndRotation(head.TransformPoint(new Vector3(0f, .36f, .85f)), head.rotation);
        hint.Root.transform.localScale = Vector3.one * .0019f;
    }
}
