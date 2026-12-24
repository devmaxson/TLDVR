using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private GripCalibrationPose _p5HacksawMirror;
    private (Vector3 Position, Vector3 Euler, Vector3 HandEuler, float Closure, float Thumb) _p5HacksawSource;
    private int _p5HacksawGeometryId;

    private GripCalibrationPose ResolveP5HacksawMirror(GripProfile profile, GripCalibrationPose source, GearItem gear)
    {
        var signature = (source.Position, source.Euler, source.HandEuler, source.HandClosure, source.HandThumb);
        var id=gear==null?0:gear.GetInstanceID();
        if (_p5HacksawMirror != null && _p5HacksawSource.Equals(signature) && id==_p5HacksawGeometryId)
            return _p5HacksawMirror;
        _p5HacksawMirror = new GripCalibrationPose();
        MirrorEffectiveGripCalibration(profile,true,0f,source,_p5HacksawMirror);
        var anchor=_leftControllerAnchor;
        if(gear!=null && anchor!=null && TryGetGearLocalVisualBounds(gear,out var bounds)
            && bounds.size.y*3f<Mathf.Min(bounds.size.x,bounds.size.z)
            && TryCreateDirectToolGripPose(gear,anchor,true,profile,out var rightP,out var rightQ)
            && TryCreateDirectToolGripPose(gear,anchor,false,profile,out var leftP,out var leftQ))
        {
            // Installed Hacksaw is planar in local XZ. Reflect the COMPLETE
            // accepted right rigid pose, not its correction Euler in isolation.
            // M_controller * R * M_item is a proper rotation (two reflections).
            Vector3 ControllerMirror(Vector3 v)=>new(-v.x,v.y,v.z);
            var effectiveQ=rightQ*profile.GripCalibrationRotation(true,0f)*Quaternion.Euler(source.Euler);
            var desiredQ=Quaternion.LookRotation(ControllerMirror(effectiveQ*Vector3.forward),
                ControllerMirror(effectiveQ*(-Vector3.up)));
            var desiredP=ControllerMirror(rightP+profile.GripCalibrationPosition(true,0f)+source.Position
                +effectiveQ*new Vector3(0f,2f*bounds.center.y*gear.transform.lossyScale.y,0f));
            _p5HacksawMirror.Position=desiredP-leftP-profile.GripCalibrationPosition(false,0f);
            _p5HacksawMirror.Euler=NormalizeSignedEuler((Quaternion.Inverse(
                leftQ*profile.GripCalibrationRotation(false,0f))*desiredQ).eulerAngles);
        }
        _p5HacksawSource = signature;
        _p5HacksawGeometryId=id;
        ;
        return _p5HacksawMirror;
    }
}
