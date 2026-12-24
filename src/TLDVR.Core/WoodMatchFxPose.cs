using UnityEngine;

namespace TLDVR.Core;

internal sealed class WoodMatchFxPose
{
    private Vector3 _positionInProp;
    private Transform flame,owner;
    internal void AtTip(Vector3 tip){
        if(!Hook || !owner)return;
        if(!flame)flame=Hook.Find("FX/MatchFlame");
        if(!flame)return;
        var delta=tip-flame.position;
        if(delta.sqrMagnitude>.12f*.12f || delta.sqrMagnitude<.000001f)return;
        Hook.position+=delta;
        _positionInProp=owner.InverseTransformPoint(Hook.position);
    }
    private readonly Quaternion _rotationInProp;
    internal readonly Transform Hook;

    internal WoodMatchFxPose(Transform hook, Transform sourceProp)
    {
        Hook = hook;
        _positionInProp = sourceProp.InverseTransformPoint(hook.position);
        _rotationInProp = Quaternion.Inverse(sourceProp.rotation) * hook.rotation;
    }

    internal void Follow(Transform heldProp)
    {
        if (Hook == null || heldProp == null) return;
        owner=heldProp;
        Hook.SetPositionAndRotation(heldProp.TransformPoint(_positionInProp), heldProp.rotation * _rotationInProp);
    }
}
