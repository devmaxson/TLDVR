using UnityEngine;
using UnityEngine.XR;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private const string P5WristHudStoreKey="vr-hud:left";
    // F8 development layout used in the paired Survival views. A saved
    // display entry replaces these defaults in full, including zero values.
    private static readonly Vector3 WristDefaultPosition=new(.02082241f,.0372547f,-.010764715f);
    private static readonly Vector3 WristDefaultEuler=new(16.20675f,21.710384f,15.276893f);
    private const string P5StandingHeightStoreKey="vr-height:standing";
    private bool _p5WristCalibrationActive,_p5WristHudDragging,_p5WristAdjustmentDirty;
    private void PersistP5WristAdjustment(string reason)
    {
        if(!_p5WristAdjustmentDirty)return;
        SaveGripCalibrationStore();
        var p=P5WristPose(false);
        if(p!=null)LoggerInstance.Msg($"P5-WRIST-CAL commit reason={reason} position={p.Position.x:R}|{p.Position.y:R}|{p.Position.z:R} euler={p.Euler.x:R}|{p.Euler.y:R}|{p.Euler.z:R} existingAtomicStore=True");
        _p5WristAdjustmentDirty=false;
    }
    private Vector3 _p5WristBasePosition,_p5WristDragOffset;
    private Quaternion _p5WristBaseRotation=Quaternion.identity,_p5WristDragRotation;
    private P5HudText _p5WristCalibrationHint;
    private GripCalibrationPose P5WristPose(bool create)
    {
        if(_gripCalibrationPoses.TryGetValue(P5WristHudStoreKey,out var pose))return pose;
        if(!create)return null;
        pose=new GripCalibrationPose{Position=WristDefaultPosition,Euler=WristDefaultEuler};_gripCalibrationPoses[P5WristHudStoreKey]=pose;return pose;
    }
    private bool TryP5StandingHeight(out float height)
    {
        height=0;
        if(!_gripCalibrationPoses.TryGetValue(P5StandingHeightStoreKey,out var pose))return false;
        height=pose.Position.y;
        return float.IsFinite(height)&&height>.1f&&height<3f;
    }
    private void ApplyP5WristDisplayCalibration(ref Vector3 p,ref Quaternion q)
    {
        _p5WristBasePosition=p;_p5WristBaseRotation=q;
        var pose=P5WristPose(false);
        p+=q*(pose?.Position??WristDefaultPosition);
        q*=Quaternion.Euler(pose?.Euler??WristDefaultEuler);
    }
    private bool HandleP5WristCalibrationInput()
    {
        if(Input.GetKeyDown(KeyCode.F8)&&(_p5WristCalibrationActive
            ||(_calibrationHand==null&&!HandOwnsItem(_rightPhysicalGrab)&&!HandOwnsItem(_leftPhysicalGrab)))){
            if(_p5WristCalibrationActive){PersistP5WristAdjustment("F8-finish");EndP5SlotCalibrationDrag("F8-finish");}
            _p5WristCalibrationActive=!_p5WristCalibrationActive;_p5WristHudDragging=false;
            if(_p5WristCalibrationActive){P5WristPose(true);LoggerInstance.Msg("F8 wrist HUD calibration: right Grip moves the visible native HUD; right stick click captures your current standing height; Enter records; F8 exits.");}
            else if(_p5WristCalibrationHint?.Root!=null)_p5WristCalibrationHint.Root.SetActive(false);
            return true;
        }
        if(!_p5WristCalibrationActive)return false;
        SampleMotionControllerInput();
        if(!_sessionStarted||_menuWasOpen||_inspectModeActive){_p5WristHudDragging=false;EndP5SlotCalibrationDrag("calibration-interruption");return true;}
        var controller=_rightControllerAnchor;
        var hud=_p5NativeWristAnchor?.transform;
        if(controller==null||hud==null||!_rightControllerTracked){_p5WristHudDragging=false;return true;}
        var grip=_rightGripButton;
        if(grip.PressedThisFrame&&_p5SlotDragKey==null){
            var local=Quaternion.Inverse(hud.rotation)*(controller.position-hud.position);
            // Explicit F8-only adjustment volume around the visible original
            // HUD. This is no world-Gear contact exception or hand-pose fitting.
            if(Mathf.Abs(local.x)<.09f&&Mathf.Abs(local.y)<.10f&&Mathf.Abs(local.z)<.07f){
                _p5WristHudDragging=true;
                _p5WristDragOffset=Quaternion.Inverse(controller.rotation)*(hud.position-controller.position);
                _p5WristDragRotation=Quaternion.Inverse(controller.rotation)*hud.rotation;
                PulseControllerHaptics(true,.25f,.045f);
            }
        }
        if(UpdateP5SlotCalibrationInput(_p5WristHudDragging))return true;
        if(_p5WristHudDragging&&grip.Held){
            var target=controller.position+controller.rotation*_p5WristDragOffset;
            var q=controller.rotation*_p5WristDragRotation;
            var pose=P5WristPose(true);
            var delta=Quaternion.Inverse(_p5WristBaseRotation)*(target-_p5WristBasePosition);
            if(delta.sqrMagnitude<.35f*.35f){pose.Position=delta;pose.Euler=(Quaternion.Inverse(_p5WristBaseRotation)*q).eulerAngles;_p5WristAdjustmentDirty=true;}
        }
        if(!grip.Held&&_p5WristHudDragging){_p5WristHudDragging=false;PersistP5WristAdjustment("physical-release");}
        if(_leftStickClick.PressedThisFrame&&_sessionFocused)ToggleP5AmmoBodySide();
        if(_rightStickClick.PressedThisFrame&&_sessionFocused){
            var head=InputTracking.GetLocalPosition(XRNode.CenterEye);
            if(float.IsFinite(head.y)&&head.y>.1f&&head.y<3f){
                if(!_gripCalibrationPoses.TryGetValue(P5StandingHeightStoreKey,out var pose))
                    _gripCalibrationPoses[P5StandingHeightStoreKey]=pose=new GripCalibrationPose();
                pose.Position=new Vector3(0,head.y,0);_p5WristAdjustmentDirty=true;
                // Vertical neutral only: keep roomscale X/Z and heading, native
                // body/eye height, crouch and world scale completely unchanged.
                _trackingOriginPosition.y=head.y;
                PulseControllerHaptics(true,.35f,.06f);
                LoggerInstance.Msg($"P5-HEIGHT measured-standing-neutral={head.y:F6} nativeCrouchAndWorldScaleUnchanged=True; Enter saves");
            }
        }
        if(Input.GetKeyDown(KeyCode.Backspace)){var pose=P5WristPose(true);pose.Position=WristDefaultPosition;pose.Euler=WristDefaultEuler;_p5WristAdjustmentDirty=true;}
        if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))SaveGripCalibrationStore();
        return true;
    }
    private void ShowP5WristCalibrationHint(Transform head,bool visible)
    {
        if(_p5WristCalibrationHint==null&&visible)_p5WristCalibrationHint=CreateP5HudText("TLDVR-Native-Wrist-Calibration",700,100,22);
        var hint=_p5WristCalibrationHint;if(hint?.Root==null)return;
        hint.Root.SetActive(visible);if(!visible)return;
        hint.Label.text="F8 · "+HudWords[VrLocale.Text.Grab]+"\n"+HudWords[VrLocale.Text.Sticks]+"\n"+HudWords[VrLocale.Text.Save];
        hint.Root.transform.SetPositionAndRotation(head.TransformPoint(new Vector3(0,.15f,.85f)),head.rotation);
        hint.Root.transform.localScale=Vector3.one*.0007f;
    }
}
