using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Native locomotion yaw plus measured room-scale translation. Physical
    // turning is estimated only from coherent independent head/hand tracking.
    private bool TryP5BodyFrame(out Vector3 origin,out Quaternion yaw,out float eyeHeight)
    {
        origin=default;yaw=Quaternion.identity;eyeHeight=0;
        var body=GameManager.GetPlayerTransform();var head=_xrWorldCamera?.transform;
        if(body==null||head==null||!_trackingOriginCaptured)return false;
        var forward=Vector3.ProjectOnPlane(body.forward,Vector3.up);
        if(forward.sqrMagnitude<.01f)return false;
        yaw=Quaternion.LookRotation(forward.normalized,Vector3.up);
        var room=Quaternion.Inverse(_trackingOriginRotation)*(InputTracking.GetLocalPosition(XRNode.CenterEye)-_trackingOriginPosition);
        origin=body.position+yaw*new Vector3(room.x,0,room.z)+TrialPivotShift;
        if (trialEnabled && trialFull && !trialFault)
            yaw = Quaternion.LookRotation(TrialBodyForward(body), Vector3.up);
        else
        {
            UpdateP5PhysicalBodyHeading(body,head,yaw);
            yaw*=Quaternion.Euler(0,_p5BodyPhysicalYaw,0);
        }
        eyeHeight=Mathf.Clamp(head.position.y-body.position.y,.55f,2.5f);
        return float.IsFinite(origin.x)&&float.IsFinite(origin.y)&&float.IsFinite(origin.z);
    }
    private const string P5AmmoBodyStoreKey="vr-ammo:body";
    private float P5AmmoBodySide()=>_gripCalibrationPoses.TryGetValue(P5AmmoBodyStoreKey,out var p)
        &&p.Position.x>0?1f:-1f;
    private void ToggleP5AmmoBodySide()
    {
        if(!_gripCalibrationPoses.TryGetValue(P5AmmoBodyStoreKey,out var p))
            _gripCalibrationPoses[P5AmmoBodyStoreKey]=p=new GripCalibrationPose();
        p.Position=new Vector3(-P5AmmoBodySide()*.25f,0,0);
        SaveGripCalibrationStore();
        PulseControllerHaptics(false,.2f,.035f);
        LoggerInstance.Msg($"P5-AMMO body-side user-selected={P5AmmoBodySide()} weaponHandIndependent=True");
    }
}
