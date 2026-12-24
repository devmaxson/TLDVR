using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5SlotCalibrationFrame
    {public Vector3 Base,Position;public Quaternion Yaw,Rotation;}
    private readonly Dictionary<string,P5SlotCalibrationFrame> _p5SlotCalibrationFrames=new();
    private string _p5SlotDragKey;
    private bool _p5SlotDragRight,_p5SlotDragDirty;
    private Vector3 _p5SlotDragOffset;
    private Quaternion _p5SlotDragRotation;
    private const string P5FlareSlotKey="vr-slot:FlareA";
    private static string P5WeaponSlotKey(P5WeaponSlot slot)=>"vr-slot:"+(slot.LeftShoulder?slot.Name:slot.Type.ToString());
    private Vector3 CalibrateP5SlotPoint(string key,Vector3 baseline,Quaternion yaw)
    {
        if(!_p5SlotCalibrationFrames.TryGetValue(key,out var f))_p5SlotCalibrationFrames[key]=f=new P5SlotCalibrationFrame();
        f.Base=baseline;f.Yaw=yaw;
        _gripCalibrationPoses.TryGetValue(key,out var pose);
        f.Position=baseline+yaw*(pose?.Position??Vector3.zero);
        f.Rotation=yaw*Quaternion.Euler(pose?.Euler??Vector3.zero);
        return f.Position;
    }
    private Quaternion P5SlotRotation(string key)=>_gripCalibrationPoses.TryGetValue(key,out var pose)?Quaternion.Euler(pose.Euler):Quaternion.identity;
    private void EndP5SlotCalibrationDrag(string reason)
    {
        if(_p5SlotDragDirty){
            SaveGripCalibrationStore();
            LoggerInstance.Msg($"P5-SLOT-CAL commit key={_p5SlotDragKey} reason={reason} nativeGearUnchanged=True existingAtomicStore=True");
        }
        _p5SlotDragKey=null;_p5SlotDragDirty=false;
    }
    private bool UpdateP5SlotCalibrationInput(bool wristOwnsGrip)
    {
        if(!_p5WristCalibrationActive)return false;
        if(_p5SlotDragKey!=null){
            var tracked=_p5SlotDragRight?_rightControllerTracked:_leftControllerTracked;
            var controller=_p5SlotDragRight?_rightControllerAnchor:_leftControllerAnchor;
            var grip=_p5SlotDragRight?_rightGripButton:_leftGripButton;
            if(!tracked||controller==null||!grip.Held||!_sessionFocused){EndP5SlotCalibrationDrag("release-or-tracking-interruption");return true;}
            if(!_p5SlotCalibrationFrames.TryGetValue(_p5SlotDragKey,out var f))return true;
            var position=controller.position+controller.rotation*_p5SlotDragOffset;
            var rotation=controller.rotation*_p5SlotDragRotation;
            var local=Quaternion.Inverse(f.Yaw)*(position-f.Base);
            if(local.sqrMagnitude<=.5f*.5f&&float.IsFinite(local.x)&&float.IsFinite(local.y)&&float.IsFinite(local.z)){
                if(!_gripCalibrationPoses.TryGetValue(_p5SlotDragKey,out var pose))_gripCalibrationPoses[_p5SlotDragKey]=pose=new GripCalibrationPose();
                pose.Position=local;pose.Euler=(Quaternion.Inverse(f.Yaw)*rotation).eulerAngles;_p5SlotDragDirty=true;
            }
            return true;
        }
        if(wristOwnsGrip)return false;
        foreach(bool right in new[]{true,false}){
            var grip=right?_rightGripButton:_leftGripButton;var controller=right?_rightControllerAnchor:_leftControllerAnchor;
            if(!grip.PressedThisFrame||controller==null||!(right?_rightControllerTracked:_leftControllerTracked))continue;
            string nearest=null;float distance=.11f*.11f;
            foreach(var pair in _p5SlotCalibrationFrames){var d=(controller.position-pair.Value.Position).sqrMagnitude;if(d<distance){distance=d;nearest=pair.Key;}}
            if(nearest==null)continue;
            var f=_p5SlotCalibrationFrames[nearest];_p5SlotDragKey=nearest;_p5SlotDragRight=right;
            _p5SlotDragOffset=Quaternion.Inverse(controller.rotation)*(f.Position-controller.position);
            _p5SlotDragRotation=Quaternion.Inverse(controller.rotation)*f.Rotation;
            PulseControllerHaptics(right,.25f,.045f);return true;
        }
        return false;
    }
}
