using System;
using System.Globalization;
using System.IO;
using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrialCalibrationButtons trialCalibration = new();
    private int trialCalibrationFocusGeneration;
    private int trialCalibrationFrame = -1, trialCalibrationSpace;
    private bool trialStandingStable, trialStandingWasMeasuring;
    private Vector3 trialStandingSample;
    private bool trialHeightLoaded, trialFloorPending;
    private float trialHeight, trialFloorUntil, trialFloorProbeAt;
    private bool trialPhysicalCrouch, trialButtonCrouch, trialCrouchOwned;
    private int trialCrouchInputPlayer, trialCrouchInputFrame = -1;
    private float trialNextCrouchEdge;
    private bool trialCrouchEdge;

    private bool TrialGameplayInput() => trialFull && TrialTrackedGameplay();

    private bool TrialTrackedGameplay() => trialEnabled && !trialFault && SharedTrackedGameplay();

    private bool SharedTrackedGameplay()
        => _sessionStarted && _sessionFocused && _trackingOriginCaptured
            && !_menuWasOpen && !_inspectModeActive && !IsGameObjectActive(_menuQuad)
            && _calibrationHand == null && !_p5WristCalibrationActive;

    private void UpdateTrialCalibrationInput()
    {
        int generation = System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration);
        if (trialCalibrationFocusGeneration != generation) {
            // Discard a pending X/Y calibration chord from the preceding focus session.
            trialCalibration = new TrialCalibrationButtons();
            trialCalibrationFocusGeneration = generation;
            trialStandingWasMeasuring = false;
        }
        if (trialCalibrationFrame == Time.frameCount) return;
        trialCalibrationFrame = Time.frameCount;
        bool available = TrialGameplayInput() && _leftControllerTracked
            && !HandOwnsItem(_leftPhysicalGrab) && !HandOwnsItem(_rightPhysicalGrab);
        trialCalibration.Update(Time.unscaledTime, available, _leftPrimaryButton.Held, _leftSecondaryButton.Held,
            _leftPrimaryButton.PressedThisFrame, _leftSecondaryButton.PressedThisFrame);
        if (!trialCalibration.Measuring && !trialCalibration.Measure)
        {
            trialStandingWasMeasuring = false;
            return;
        }

        var sample = InputTracking.GetLocalPosition(XRNode.CenterEye);
        if (!trialStandingWasMeasuring)
        {
            trialStandingSample = sample;
            trialCalibrationSpace = _p5AppSpaceGeneration;
            trialStandingStable = true;
        }
        trialStandingWasMeasuring = trialCalibration.Measuring;
        trialStandingStable &= Vector3.Distance(trialStandingSample, sample) <= .045f
            && trialCalibrationSpace == _p5AppSpaceGeneration;
        if (!trialCalibration.Measure) return;
        try
        {
            if (!trialStandingStable || GameManager.GetPlayerManagerComponent() is not { } player
                || player.GetControlMode() != PlayerControlMode.Normal || player.PlayerIsCrouched())
            {
                TrialNotice(StandHint());
                LoggerInstance.Msg("FB154 standing calibration rejected: unstable pose or crouch");
                return;
            }
            if (!HasTrialFloorOrigin() || !ValidTrialHeight(sample.y))
            {
                TrialNotice(HudWords[VrLocale.Text.Floor]);
                LoggerInstance.Msg("FB154 standing calibration rejected: floor reference or sample invalid");
                return;
            }

            bool persisted;
            if(vrPrefs.Seated || vrPrefs.ReferenceMm>0){
                vrPrefs.Measure(sample.y);
                try{vrPrefs.Write(vrFile);persisted=true;}catch{persisted=false;}
            }else persisted = SaveTrialHeight(sample.y);
            trialHeightLoaded = true;
            spaceLift=0;pendingFloor=default;priorStandingEye=priorStandingOrigin=0;standingSamples=default;
            trialHeight = sample.y;
            _trackingOriginPosition.y = sample.y;
            if(!vrPrefs.Seated)StartTrialFloorProbe();
            bool floor = vrPrefs.Seated || TryTrialFloorProbe();
            PulseControllerHaptics(false, floor ? .35f : .20f, floor ? .10f : .06f);
            TrialNotice(persisted ? HudWords[VrLocale.Text.HeightSaved] : HudWords[VrLocale.Text.HeightSession]);
            LoggerInstance.Msg($"FB154 standing eye={sample.y:F4} persisted={persisted} floor={floor}");
        }
        catch (Exception error) { LoggerInstance.Warning("FB154 standing calibration: " + error.Message); }
    }

    private void TrialNotice(string message)
    {
        trialHeightMessage = message;
        trialHeightNoticeUntil = Time.unscaledTime + 2f;
    }

    private string TrialHeightPath()
    {
        var layout = mountFile;
        return string.IsNullOrWhiteSpace(layout) ? null
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(layout)), "Standhoehe.txt");
    }

    private static bool ValidTrialHeight(float height) => float.IsFinite(height) && height is >= 1.05f and <= 2.25f;

    private bool SaveTrialHeight(float height)
    {
        string staged = null;
        try
        {
            var path = TrialHeightPath();
            if (path == null) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                staged = temporary;
                using var writer = new StreamWriter(stream);
                writer.Write(height.ToString("R", CultureInfo.InvariantCulture));
            }
            File.Move(staged, path, overwrite: true);
            staged = null;
            return true;
        }
        catch (Exception error)
        {
            LoggerInstance.Warning("FB154 standing profile write: " + error.Message);
            return false;
        }
        finally
        {
            if (staged != null) {
                try { File.Delete(staged); }
                catch (Exception cleanup) { LoggerInstance.Warning("Standing profile temporary file: " + cleanup.Message); }
            }
        }
    }

    private float priorStandingEye,priorStandingOrigin,spaceLift;
    private PendingFloorChange pendingFloor;
    private StandingSampleHistory standingSamples;
    private int spaceMessages;
    // The game can skip GetCrouchPressed while carrying UI or manipulating gear.
    // Collect only the already tracked eye, once per frame, independently of input.
    private void ObserveStandingSample(float y){
        bool valid=_sessionStarted && _sessionFocused && _trackingOriginCaptured && trialHeightLoaded &&
            !vrPrefs.Seated && !_titleActive && !_p5LoadingPresentationActive &&
            !trialButtonCrouch && !trialPhysicalCrouch && ValidTrialHeight(y);
        int frame=Time.frameCount;
        standingSamples.Record(valid,y,frame);
        if(!pendingFloor.Armed)return;
        float delta=pendingFloor.Observe(valid,y,frame,Time.unscaledTime);
        if(delta!=0)ApplyStandingOffset(delta);
    }
    private void OnStandingSpaceChange()
    {
        priorStandingEye=0;pendingFloor=default;
        if(!trialEnabled || vrPrefs.Seated || !_sessionStarted || !_sessionFocused || !trialHeightLoaded)return;
        priorStandingOrigin=_trackingOriginPosition.y;
        priorStandingEye=standingSamples.Take(priorStandingOrigin,Time.frameCount);
    }

    private float StandingWorldEye=>_trackingOriginPosition.y+spaceLift;
    private void RebaseStandingOrigin(float eye)
    {
        float previous=priorStandingEye;
        if(priorStandingOrigin>0 && spaceMessages++<8)
            LoggerInstance.Msg($"Standing origin event before={previous:F4} captured={eye:F4} reference={priorStandingOrigin:F4}");
        priorStandingEye=0;
        if(vrPrefs.Seated || !trialHeightLoaded || !ValidTrialHeight(eye))return;
        if(previous>0){
            float delta=StandingSpace.Offset(previous,priorStandingOrigin,eye);
            if(delta==0 && Math.Abs(previous-eye)<.012f)
                pendingFloor.Arm(previous,priorStandingOrigin,Time.frameCount,Time.unscaledTime);
            ApplyStandingOffset(delta);
        }
    }
    private void ApplyStandingOffset(float delta)
    {
            if(delta!=0 && Math.Abs(spaceLift-delta)<=.24f){
                pendingFloor=default;
                spaceLift-=delta;
                trialHeight=priorStandingOrigin+delta;
                _trackingOriginPosition.y=trialHeight;
                ResetTrialCrouchBase();
                StartTrialFloorProbe();
                SupportNote("standing=space-adjusted");
                if(spaceMessages<=8)LoggerInstance.Msg($"Standing origin adjusted from={priorStandingOrigin:F4} to={trialHeight:F4} world={StandingWorldEye:F4}");
            }else if(!pendingFloor.Armed)SupportNote("standing=space-unchanged");
    }

    private void RestoreTrialHeight()
    {
        trialFloorPending = false;
        if (vrPrefs.Seated || vrPrefs.ReferenceMm>0) { ApplyEyeReference(true);return; }
        if (!HasTrialFloorOrigin()) return;
        try
        {
            if (!trialHeightLoaded)
            {
                var path = TrialHeightPath();
                if (path == null || !File.Exists(path)
                    || !float.TryParse(File.ReadAllText(path), NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
                    || !ValidTrialHeight(height)){
                    float initial=_trackingOriginPosition.y;
                    if(initial>=1.40f && initial<=2.15f){trialHeight=initial;trialHeightLoaded=true;}
                    return;
                }
                trialHeight = height;
                trialHeightLoaded = true;
            }
            if (!ValidTrialHeight(trialHeight)) return;
            _trackingOriginPosition.y = trialHeight;
            StartTrialFloorProbe();
        }
        catch (Exception error) { LoggerInstance.Warning("FB154 standing profile read: " + error.Message); }
    }

    private void StartTrialFloorProbe()
    {
        trialFloorPending = true;
        trialFloorUntil = Time.unscaledTime + 8f;
        trialFloorProbeAt = 0f;
    }

    private bool TryTrialFloorProbe()
    {
        if (!trialFloorPending || !TrialGameplayInput() || Time.unscaledTime < trialFloorProbeAt) return false;
        if (Time.unscaledTime > trialFloorUntil) { trialFloorPending = false; return false; }
        trialFloorProbeAt = Time.unscaledTime + .75f;
        try
        {
            if (GameManager.GetPlayerManagerComponent() is not { } player || player.PlayerIsCrouched()
                || Mathf.Abs(InputTracking.GetLocalPosition(XRNode.CenterEye).y - trialHeight) > .11f)
                return false;
            bool matched = CaptureTrialFloor(StandingWorldEye);
            trialFloorPending = !matched;
            return matched;
        }
        catch (Exception error)
        {
            trialFloorPending = false;
            LoggerInstance.Warning("FB154 floor alignment: " + error.Message);
            return false;
        }
    }

    private bool _p7CrouchFault;
    private bool? _toggleSprint;
    private bool _sprintLatched;
    private int _sprintEdgeFrame = -1;
    private int _sprintFocusGeneration, _sprintSpace, _sprintPlayer;

    private bool ReadToggleSprint()
    {
        try
        {
            var path = Environment.GetEnvironmentVariable("TLDVR_CONTROLS_FILE")
                ?? Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TLDVR", "Controls.json");
            if (!File.Exists(path)) return false;
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            return json.RootElement.TryGetProperty("toggleSprint", out var value) &&
                value.ValueKind == System.Text.Json.JsonValueKind.True;
        }
        catch (Exception error)
        {
            LoggerInstance.Warning("VR controls profile: " + error.Message);
            return false;
        }
    }

    private bool ControllerSprintDown()
    {
        if (!(_toggleSprint ??= ReadToggleSprint())) return _leftStickClick.Held;
        if (!SharedTrackedGameplay() || !_leftControllerTracked || !_p5WalkStickReadable)
        {
            _sprintLatched = false;
            return false;
        }
        var player = GameManager.GetPlayerManagerComponent();
        if (player == null || player.GetControlMode() != PlayerControlMode.Normal ||
            player.IsActionInProgress || player.PlayerIsCrouched())
        {
            _sprintLatched = false;
            return false;
        }
        int id = player.GetInstanceID();
        int generation = System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration);
        if (_sprintFocusGeneration != generation || _sprintSpace != _p5AppSpaceGeneration || _sprintPlayer != id)
        {
            _sprintLatched = false;
            _sprintFocusGeneration = generation;
            _sprintSpace = _p5AppSpaceGeneration;
            _sprintPlayer = id;
        }
        if (_leftStickClick.PressedThisFrame && _sprintEdgeFrame != Time.frameCount)
        {
            _sprintEdgeFrame = Time.frameCount;
            _sprintLatched = !_sprintLatched;
        }
        return _sprintLatched;
    }

    // Native InputManager.Update skips the crouch branch while the generic
    // progress panel owns the overlay. Re-enter only its single crouch action.
    private int workCrouchFrame=-1;
    private void TryWorkCrouch()
    {
        if (!WorkingInWorld || !InterfaceManager.s_IsOverlayActive || GameManager.m_IsPaused ||
            !_trackingOriginCaptured || _p7CrouchFault || _p5WristCalibrationActive || _calibrationHand!=null ||
            workCrouchFrame==Time.frameCount || GameManager.ControlsLocked() ||
            GameManager.GetPlayerManagerComponent()?.GetControlMode()!=PlayerControlMode.Normal ||
            InterfaceManager.GetPanel<Panel_Confirmation>()?.IsEnabled()==true) return;
        if(!TrialCrouchPressed(false,_rightStickClick.PressedThisFrame))return;
        workCrouchFrame=Time.frameCount;
        // ExecuteCrouchAction always rejects the live progress panel via
        // IsOverlayActiveImmediate. Call its final movement primitive instead,
        // keeping native HasHeadRoom and the native crouch/archery state.
        var fps=GameManager.GetVpFPSPlayer();
        var pm=GameManager.GetPlayerManagerComponent();
        if(!fps || !pm || pm.IsInPlacementMode() ||
            GameManager.GetPlayerInVehicle()?.IsInside()==true ||
            GameManager.GetSnowShelterManager()?.PlayerInShelter()==true)return;
        fps.EnableCrouch(trialButtonCrouch || trialPhysicalCrouch);
    }

    private bool TrialCrouchPressed(bool native, bool stick)
    {
        if ((!SharedTrackedGameplay() && !WorkingInWorld) || _p7CrouchFault) return native || stick;
        if (trialCrouchInputFrame == Time.frameCount) return trialCrouchEdge;
        trialCrouchInputFrame = Time.frameCount;
        trialCrouchEdge = native || stick;
        var player = GameManager.GetPlayerManagerComponent();
        if (player == null || player.GetControlMode() != PlayerControlMode.Normal || (player.IsActionInProgress && !WorkingInWorld))
            return trialCrouchEdge;

        bool crouched = player.PlayerIsCrouched();
        int id = player.GetInstanceID();
        if (id != trialCrouchInputPlayer)
        {
            trialCrouchInputPlayer = id;
            trialButtonCrouch = crouched;
            trialCrouchOwned = trialPhysicalCrouch = false;
            trialNextCrouchEdge = 0f;
        }

        if(recoveryPlayer!=0){
            if(recoveryPlayer==id && Time.unscaledTime<=recoveryDeadline && _sessionFocused &&
                !native && !stick){
                trialButtonCrouch=true;
                trialCrouchOwned=true;
                trialNextCrouchEdge=0f;
                trialDisplayedBase=.94f;
                trialWasCrouched=true;
                trialCrouchVelocity=0;
            }
            recoveryPlayer=0;
        }
        var eyeY = InputTracking.GetLocalPosition(XRNode.CenterEye).y;
        float eyeDrop = _trackingOriginPosition.y - eyeY;
        // A seated startup provides only a relative origin. It cannot activate
        // auto-crouch until a measured/standing-sized reference is available.
        bool physical = !vrPrefs.Seated && ValidTrialHeight(_trackingOriginPosition.y) && eyeY > .35f
            && TrialMotionPolicy.PhysicalCrouch(trialPhysicalCrouch, eyeDrop);
        if (native || stick)
        {
            trialButtonCrouch = !trialButtonCrouch;
            trialCrouchOwned = true;
            trialNextCrouchEdge = 0f;
        }
        else if (physical != trialPhysicalCrouch)
        {
            if (!trialCrouchOwned)
                trialButtonCrouch = crouched;
            trialCrouchOwned = true;
            trialNextCrouchEdge = 0f;
        }
        trialPhysicalCrouch = physical;
        if (!trialCrouchOwned) return trialCrouchEdge;

        bool wanted = trialButtonCrouch || trialPhysicalCrouch;
        trialCrouchEdge = false;
        if (wanted == crouched)
        {
            trialCrouchOwned = trialPhysicalCrouch;
            if (!trialCrouchOwned) trialButtonCrouch = crouched;
            return false;
        }
        if (Time.unscaledTime < trialNextCrouchEdge) return false;
        trialNextCrouchEdge = Time.unscaledTime + .55f;
        return trialCrouchEdge = true;
    }
}
