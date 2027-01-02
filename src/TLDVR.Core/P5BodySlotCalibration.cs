using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5SlotCalibrationFrame
    {public Vector3 Base,Position;public int Frame;public Quaternion Yaw,Rotation;}
    private readonly Dictionary<string,P5SlotCalibrationFrame> _p5SlotCalibrationFrames=new();
    private string _p5SlotDragKey;
    private bool _p5SlotDragDirty;
    private Vector3 _p5SlotDragOffset;
    private Quaternion _p5SlotDragRotation;
    private const string P5FlareSlotKey="vr-slot:FlareA";
    private static string P5WeaponSlotKey(P5WeaponSlot slot)=>"vr-slot:"+(slot.LeftShoulder?slot.Name:slot.Type.ToString());
    private Vector3 CalibrateP5SlotPoint(string key,Vector3 baseline,Quaternion yaw)
    {
        if(!_p5SlotCalibrationFrames.TryGetValue(key,out var f))_p5SlotCalibrationFrames[key]=f=new P5SlotCalibrationFrame();
        f.Frame=Time.frameCount;f.Base=baseline;f.Yaw=yaw;
        _gripCalibrationPoses.TryGetValue(key,out var pose);
        f.Position=baseline+yaw*(key==_p5SlotDragKey ? previewOffset : pose?.Position??Vector3.zero);
        f.Rotation=yaw*P5SlotRotation(key);
        return f.Position;
    }
    private Quaternion P5SlotRotation(string key)=>key==_p5SlotDragKey?previewRotation:_gripCalibrationPoses.TryGetValue(key,out var pose)?Quaternion.Euler(pose.Euler):Quaternion.identity;
    // Empty hand only. Moving away immediately replays the ordinary draw
    // edge to the existing inventory owner. A hold never equips an item.
    private const float SlotHoldSeconds=TrailTraining.HoldSeconds;
    private bool holsterEditFault;
    private string slotWait;
    private bool slotSide;
    private float slotBegan;
    private Vector3 slotStart,previewOffset;
    private Quaternion previewRotation;
    private bool CanEditHolster(PhysicalHandGrabState hand,PhysicalHandGrabState other) =>
        _sessionFocused && !_menuWasOpen && !_inspectModeActive && !_titleActive &&
        _leftControllerTracked && _rightControllerTracked && !HasEncounterControl &&
        !HandOwnsItem(hand) && !HandOwnsItem(other) && !P5SmallTriggerState(true).Held &&
        !P5SmallTriggerState(false).Held && _p5SlotPendingHand==null && _p5UtilityPendingHand==null &&
        _calibrationHand==null && _handRadialSide==0 && SharedTrackedGameplay();
    private void ResetSlotHold(){
        slotWait=null;_p5SlotDragKey=null;_p5SlotDragDirty=false;
    }
    private bool HoldHolster(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,ref MotionButtonState grip){
        if(editMount.HasValue)return false;
        if(slotWait!=null && hand.Right!=slotSide)return false;
        if(slotWait==null && !grip.PressedThisFrame)return false;
        if(!CanEditHolster(hand,other)){bool busy=_p5SlotDragKey!=null;ResetSlotHold();return busy;}
        if(slotWait==null){
            float nearest=.092f*.092f;
            foreach(var pair in _p5SlotCalibrationFrames){
                var site=pair.Value;
                if(Time.frameCount-site.Frame>2)continue;
                var d=(anchor.position-site.Position).sqrMagnitude;
                if(d<nearest){nearest=d;slotWait=pair.Key;}
            }
            if(slotWait==null)return false;
            if(GetPhysicalGrabCandidateForCurrentFrame(hand,anchor,null)!=null){ResetSlotHold();return false;}
            slotSide=hand.Right;slotBegan=Time.unscaledTime;slotStart=anchor.position;
            hand.GripIntentUntil=0;
        }
        if(!_p5SlotCalibrationFrames.TryGetValue(slotWait,out var f) || Time.frameCount-f.Frame>2){
            ResetSlotHold();return false;
        }
        if(_p5SlotDragKey==null){
            if(!grip.Held){ResetSlotHold();return true;}
            if((slotStart-anchor.position).sqrMagnitude>.042f*.042f ||
               (f.Position-anchor.position).sqrMagnitude>.11f*.11f){
                ResetSlotHold();grip.PressedThisFrame=true;return false;
            }
            if(Time.unscaledTime-slotBegan<SlotHoldSeconds)return true;
            _p5SlotDragKey=slotWait;
            _p5SlotDragOffset=Quaternion.Inverse(anchor.rotation)*(f.Position-anchor.position);
            _p5SlotDragRotation=Quaternion.Inverse(anchor.rotation)*f.Rotation;
            previewOffset=Quaternion.Inverse(f.Yaw)*(f.Position-f.Base);
            previewRotation=Quaternion.Inverse(f.Yaw)*f.Rotation;
            PulseControllerHaptics(hand.Right,.30f,.065f);
        }
        var position=anchor.position+anchor.rotation*_p5SlotDragOffset;
        var local=Quaternion.Inverse(f.Yaw)*(position-f.Base);
        bool valid=local.sqrMagnitude<=.5f*.5f && float.IsFinite(local.sqrMagnitude);
        if(valid){
            previewOffset=local;
            previewRotation=Quaternion.Inverse(f.Yaw)*anchor.rotation*_p5SlotDragRotation;
            _p5SlotDragDirty=true;
        }
        if(!grip.Held){
            if(valid && grip.ReleasedThisFrame && _p5SlotDragDirty){
                if(!_gripCalibrationPoses.TryGetValue(slotWait,out var pose))
                    _gripCalibrationPoses[slotWait]=pose=new GripCalibrationPose();
                pose.Position=previewOffset;pose.Euler=previewRotation.eulerAngles;
                SaveGripCalibrationStore();
            }
            ResetSlotHold();
        }
        return true;
    }
}
