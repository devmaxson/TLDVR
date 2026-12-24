using System;
using System.Runtime.InteropServices;
using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadTrackingOriginMode(IntPtr subsystem);
    private const int FloorTrackingOrigin = 2;
    private ReadTrackingOriginMode _trialReadTrackingOriginMode;
    private float _trialFloorBias, _trialFloorNeutral, _trialFloorSupportAtCalibration, _trialFloorSupportDrift;
    private int _trialFloorSpace = -1;
    private int _trialFloorPlayer;

    private bool HasTrialFloorOrigin()
    {
        if (_input == null || !_input.running) return false;
        var pointer = GetProperty<IntPtr>(_input,typeof(IntegratedSubsystem),"m_Ptr");
        if (pointer == IntPtr.Zero) return false;
        if (_trialReadTrackingOriginMode == null)
        {
            var binding = IL2CPP.il2cpp_resolve_icall("UnityEngine.XR.XRInputSubsystem::GetTrackingOriginMode_Injected");
            if (binding == IntPtr.Zero)
            {
                LoggerInstance.Msg("FB145 floor alignment skipped: tracking origin binding unavailable");
                return false;
            }
            _trialReadTrackingOriginMode = Marshal.GetDelegateForFunctionPointer<ReadTrackingOriginMode>(binding);
        }
        return _trialReadTrackingOriginMode(pointer) == FloorTrackingOrigin;
    }

    private bool CaptureTrialFloor(float standingEye)
    {
        if (_p0LateWorldBaseFrame < Time.frameCount - 2 || Mathf.Abs(trialCrouchShift) > .005f
            || !HasTrialFloorOrigin()) return false;
        var player = GameManager.GetPlayerTransform();
        var controller = PlayerManager.GetPlayerController();
        if (player == null || controller == null || !controller.isGrounded) return false;
        var bounds = controller.bounds;
        float previousBias = _trialAppliedFloorBias;
        var nativeEye = _p0LateWorldBasePosition.y - previousBias;
        var hits = Physics.RaycastAll(new Vector3(bounds.center.x,bounds.min.y+.13f,bounds.center.z),
            Vector3.down,.30f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        float ground = float.NegativeInfinity;
        foreach (var hit in hits)
        {
            var collider = hit.collider;
            if (collider == null || collider == controller || collider.transform.IsChildOf(player)
                || hit.normal.y < .92f || Mathf.Abs(hit.point.y-bounds.min.y) > .12f
                || collider.GetComponentInParent<GearItem>() != null)
                continue;
            ground = Mathf.Max(ground,hit.point.y);
        }
        if (!float.IsFinite(ground)) return false;
        // In Floor mode OpenXR y=0 is the physical floor. Core maps all tracked
        // poses with the same world translation, so one correction moves head
        // and hands together and preserves their measured reach.
        if (!ReviewGeometry.TryFloorBias(standingEye,nativeEye,ground,out float needed))
            return false;
        _trialFloorBias = needed;
        _trialFloorSupportAtCalibration = ground - player.position.y;
        _trialFloorSupportDrift = 0f;
        _trialFloorPlayer = player.GetInstanceID();
        _trialFloorSpace = _p5AppSpaceGeneration;
        _trialFloorNeutral = standingEye;
        LoggerInstance.Msg($"FB154 floor aligned: stageEye={standingEye:F4} nativeEyeAboveFloor={nativeEye-ground:F4} bias={needed:F4}");
        return true;
    }

    private int _trialFloorFrame = -1;
    private float _trialAppliedFloorBias;
    private void ApplyTrialFloor(Camera source, ref Vector3 at)
    {
        if (source == _worldCamera)
        {
            TryTrialFloorProbe();
            _trialAppliedFloorBias = 0;
            _trialFloorFrame = -1;
            if (!_sessionFocused || !_trackingOriginCaptured) return;
            if (trialCrouchBaseReady && (vrPrefs.Seated || vrPrefs.ReferenceMm>0 || trialHeightLoaded)) {
                var root=GameManager.GetPlayerTransform();
                if (root && root.GetInstanceID()==trialCrouchPlayer && trialCrouchSpace==_p5AppSpaceGeneration) {
                    RefreshTrialSupportFloor(root);
                    // Preserve native crouch interpolation and relative tracked motion.
                    float reference=vrPrefs.Seated?1.64f:_trackingOriginPosition.y;
                    _trialAppliedFloorBias=reference-trialStandingBase+trialGroundBias;
                    _trialFloorFrame=Time.frameCount;
                    at.y+=_trialAppliedFloorBias;
                    return;
                }
            }
            if (_trialFloorSpace!=_p5AppSpaceGeneration) return;
            var player = GameManager.GetPlayerTransform();
            if (player == null || player.GetInstanceID()!=_trialFloorPlayer) return;
            RefreshTrialSupportFloor(player);
            if (trialGroundMeasured)
                _trialFloorSupportDrift = Mathf.Clamp(trialGroundBias - _trialFloorSupportAtCalibration, -.16f, .16f);
            _trialAppliedFloorBias = ReviewGeometry.FloorBiasAtNeutral(_trialFloorBias,_trialFloorNeutral,_trackingOriginPosition.y)
                + _trialFloorSupportDrift;
            _trialFloorFrame = Time.frameCount;
        }
        if (_trialFloorFrame == Time.frameCount)
            at.y += _trialAppliedFloorBias;
    }

    private bool HasTrialFloor => _trialFloorFrame == Time.frameCount;
}
