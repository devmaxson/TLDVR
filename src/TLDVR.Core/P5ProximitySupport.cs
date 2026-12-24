using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool KeepP5Support(P5RifleSupport s,MotionButtonState grip) =>
        (s.IsRevolver || s.SmoothSupport && s.Automatic && P5ProximitySupportReady(s.SupportHand)) ? _sessionStarted && _sessionFocused && !_menuWasOpen && !_inspectModeActive
            && !_p5MenuFocusResetPending && _calibrationHand==null && !_p5WristCalibrationActive
            : !grip.ReleasedThisFrame && (grip.Held || s.Automatic && P5ProximitySupportReady(s.SupportHand));

    private bool P5ProximitySupportReady(PhysicalHandGrabState hand)
        =>hand!=null&&_sessionStarted&&_sessionFocused&&_leftControllerTracked&&_rightControllerTracked&&!_p5MenuFocusResetPending
            &&!_menuWasOpen&&!_inspectModeActive&&_calibrationHand==null&&!_p5WristCalibrationActive
            &&!(hand.Right?_rightTriggerHeld:_leftTriggerHeld);

    private static void ResetP5ProximityCandidate(P5RifleSupport s)
    {
        s.ProximityCandidate=null;s.ProximitySince=-1f;s.ProximityLast=-1f;s.ProximityHandId=0;
    }

    private bool P5SupportControllerNearSurface(P5RifleSupport s,Transform anchor)
    {
        if(s?.Visual==null||s.ContactIndex==null||anchor==null)return false;
        var scale=s.Visual.lossyScale;
        float minimum=Mathf.Min(Mathf.Abs(scale.x),Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
        // Broadphase only: the unchanged native palmar/triangle tests still
        // decide acquisition. No hand mesh bake while the controller is far.
        return minimum>.00001f&&s.ContactIndex.WithinBounds(NV(s.Visual.InverseTransformPoint(anchor.position)),.22f/minimum);
    }

    private bool P5SupportContactExited(P5RifleSupport s,Transform anchor)
    {
        var primary=s.Primary?.Right==true?_rightControllerAnchor:_leftControllerAnchor;
        if(!s.HasPrimaryPose||primary==null||s.Visual==null||s.ContactIndex==null)
            return !P5SupportControllerNearSurface(s,anchor);
        // Use independent tracking and the current unmodified primary pose,
        // never the hand/weapon pose constrained by the previous support solve.
        var position=primary.position+primary.rotation*s.PrimaryPosePositionInController;
        var rotation=primary.rotation*s.PrimaryPoseRotationInController;
        var physical=anchor.position+anchor.rotation*s.ControllerContactLocal;
        var scale=s.Visual.lossyScale;
        float minimum=Mathf.Min(Mathf.Abs(scale.x),Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
        if(minimum<.00001f)return true;
        var p=Quaternion.Inverse(rotation)*(physical-position);
        var local=new Vector3(p.x/scale.x,p.y/scale.y,p.z/scale.z);
        if(!s.ContactIndex.Nearest(NV(local),.05f/minimum,out var nearest))return true;
        return (position+rotation*Vector3.Scale(UV(nearest),scale)-physical).sqrMagnitude>.05f*.05f;
    }

    private bool P5ProximityRearm(P5RifleSupport s,PhysicalHandGrabState hand,Transform anchor,MotionButtonState grip)
    {
        if(!s.ProximityNeedsExit||s.SupportHand!=hand)return true;
        // An explicit new Grip retains the existing deliberate manual route.
        // Hands-free reacquisition requires actually leaving and re-entering.
        if(grip.PressedThisFrame||s.IsRevolver&&grip.Held){s.ProximityNeedsExit=false;return true;}
        // A brief bad sample must not require dropping the primary gun. A new
        // contact still needs the ordinary unconstrained palmar test below.
        if(P5SupportContactExited(s,anchor) || (s.SmoothSupport && Time.unscaledTime-s.ReleaseAt>.32f && !grip.Held)){s.ProximityNeedsExit=false;ResetP5ProximityCandidate(s);}
        return false;
    }

    private bool ConfirmP5ProximityContact(P5RifleSupport s,PhysicalHandGrabState hand,MotionHandVisual visual)
    {
        float now=Time.unscaledTime;int id=SafeInstanceId(visual.HandObject);
        if(s.ProximityCandidate!=hand||s.ProximityHandId!=id||now-s.ProximityLast>.1f){
            s.ProximityCandidate=hand;s.ProximityHandId=id;s.ProximitySince=now;
        }
        s.ProximityLast=now;s.NextAcquireAttempt=now+.025f;
        return now-s.ProximitySince>=.05f;
    }

    private void EndP5SupportContact(P5RifleSupport s,string reason)
    {
        if(s==null)return;
        if (!s.Held) return;
        s.ReleaseStrength = s.AnimateHand && reason != "physical-mechanism" ? s.Entry : 0f;
        s.ReleaseAt=Time.unscaledTime;s.Held=false;s.Blend=0;s.EndpointLogged=false;
        if(s.SupportHand!=null)s.ProximityNeedsExit=true;
        ResetP5ProximityCandidate(s);
        LoggerInstance.Msg($"P5-SUPPORT released frame={Time.frameCount} reason={reason} automatic={s.Automatic} nativeOwner={SafeInstanceId(s.Primary?.NativeEquippedItem)}");
    }

    private void YieldP5SupportForMechanism(PhysicalHandGrabState primary)
    {
        if(_p5RifleSupport?.Primary==primary)EndP5SupportContact(_p5RifleSupport,"physical-mechanism");
    }

    // A departing hand has no gameplay ownership. Its short visual transition
    // ends immediately on another action, a tracking loss or a change of gun.
    private bool ShowSupportHand(PhysicalHandGrabState hand)
    {
        var s = _p5RifleSupport;
        if (s == null || s.SupportHand != hand || hand == null) return false;
        if (s.Held) return true;
        if (s.HandBlend <= 0f) return false;
        if (_sessionFocused && !_menuWasOpen && !_inspectModeActive &&
            _leftControllerTracked && _rightControllerTracked && !HandOwnsItem(hand) &&
            _calibrationHand == null && s.Primary != null && s.Visual && s.Primary.NativeWeaponTransform == s.Visual &&
            IsP5SupportedGunHand(s.Primary) && !TryP5NativeMechanicalOwner(hand, out _) &&
            P5NativeManipulationRole(hand) == P5NativeManipulationKind.None) return true;
        s.ReleaseStrength = 0f;
        return false;
    }

    private bool IsP5AutomaticSupportPose(PhysicalHandGrabState hand)
        =>_p5RifleSupport?.Held==true&&_p5RifleSupport.Automatic&&_p5RifleSupport.SupportHand==hand;
}
