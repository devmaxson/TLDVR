using UnityEngine;

namespace TLDVR.Core;

internal sealed class WoodMatchFxPose
{
    private Vector3 _positionInProp;
    private Transform flame,owner;
    internal readonly Transform Glow;
    private readonly Quaternion face;
    private readonly Vector3 centre;
    internal void AtTip(Vector3 tip,Transform eye){
        if(!Hook || !owner)return;
        if(!flame)flame=Hook.Find("FX/MatchFlame");
        if(!flame)return;
        var delta=tip-flame.position;
        if(!float.IsFinite(delta.sqrMagnitude))return;
        if(delta.sqrMagnitude>=.00000004f){
            Hook.position+=delta;
            _positionInProp=owner.InverseTransformPoint(Hook.position);
        }
        // The native flat halo is independent of the burning particle system.
        // Align its centre, not the mesh pivot, to the actual tracked match head.
        if(Glow && eye && (eye.position-tip).sqrMagnitude>.0001f){
            var rot=Quaternion.LookRotation(eye.position-tip,eye.up)*face;
            Glow.SetPositionAndRotation(tip-rot*Vector3.Scale(centre,Glow.lossyScale),rot);
        }
    }
    private readonly Quaternion _rotationInProp;
    internal readonly Transform Hook;

    internal WoodMatchFxPose(Transform hook, Transform sourceProp)
    {
        Hook = hook;
        foreach(var renderer in hook.GetComponentsInChildren<Renderer>(true)){
            if(!renderer || renderer.name!="RadialGradient")continue;
            var mesh=renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if(!mesh)continue;
            var b=mesh.bounds;
            var a=b.size;
            var normal=a.x<=a.y && a.x<=a.z ? Vector3.right : a.y<=a.z ? Vector3.up : Vector3.forward;
            if(mesh.isReadable && mesh.normals.Length>0)normal=mesh.normals[0].normalized;
            face=Quaternion.FromToRotation(normal,Vector3.forward);
            Glow=renderer.transform;
            centre=b.center;
            break;
        }
        _positionInProp = sourceProp.InverseTransformPoint(hook.position);
        _rotationInProp = Quaternion.Inverse(sourceProp.rotation) * hook.rotation;
    }

    internal void Extinguish()
    {
        if(!Hook)return;
        try{
            foreach(var particles in Hook.GetComponentsInChildren<ParticleSystem>(true))
                if(particles)particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }catch{ /* Native putout must still run. */ }
    }

    internal void Follow(Transform heldProp)
    {
        if (Hook == null || heldProp == null) return;
        owner=heldProp;
        Hook.SetPositionAndRotation(heldProp.TransformPoint(_positionInProp), heldProp.rotation * _rotationInProp);
    }
}
