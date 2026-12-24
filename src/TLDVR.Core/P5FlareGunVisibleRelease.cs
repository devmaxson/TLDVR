using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private static bool TryP5FlareGunVisibleRelease(PhysicalHandGrabState hand,GameObject detached,out Quaternion offset)
    {
        offset=Quaternion.identity;
        var gear=hand?.NativeEquippedItem;var source=hand?.NativeSourceProp;
        var emission=hand?.NativeWeapon?.m_BulletEmissionPoint?.transform;
        if(gear?.m_GunItem?.m_GunType!=GunType.FlareGun||source==null||emission==null||detached==null)return false;
        // Qualified162 actual LEFT World pickup/release and RIGHT control:
        // unsigned AABB used Rz90, while signed visible meshes require the
        // opposite barrel sign. World Body's muzzle end has166 vertices and
        // .0709/.0638m nearly round cross-section; grip end30, .0349/.0199m.
        // Identify that actual authored bore/handle frame, not a global180 fix.
        var bodies=gear.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.sharedMesh?.name=="Body").ToArray();
        if(bodies.Length!=1)return false;
        var body=bodies[0];var mesh=body.sharedMesh;
        if(!mesh.isReadable||mesh.vertexCount<32||mesh.vertexCount>20000)return false;
        var vv=mesh.vertices;var lo=vv.Aggregate(Vector3.positiveInfinity,Vector3.Min);var hi=vv.Aggregate(Vector3.negativeInfinity,Vector3.Max);
        var size=hi-lo;var axial=size.z;
        if(axial<.05f||axial<=Mathf.Max(size.x,size.y))return false;
        bool End(bool positive,out Vector3 centre,out float ratio)
        {
            centre=default;ratio=float.PositiveInfinity;var a=Vector3.positiveInfinity;var b=Vector3.negativeInfinity;var count=0;
            foreach(var v in vv){if(positive?v.z<hi.z-axial*.01f:v.z>lo.z+axial*.01f)continue;a=Vector3.Min(a,v);b=Vector3.Max(b,v);count++;}
            if(count<8)return false;var s=b-a;var small=Mathf.Min(s.x,s.y);if(small<=.001f)return false;
            centre=(a+b)*.5f;ratio=Mathf.Max(s.x,s.y)/small;return true;
        }
        if(!End(false,out var neg,out var nr)||!End(true,out var pos,out var pr))return false;
        var negativeBore=nr<1.3f&&pr>1.5f;var positiveBore=pr<1.3f&&nr>1.5f;
        if(negativeBore==positiveBore)return false;
        var tip=negativeBore?neg:pos;var grip=negativeBore?pos:neg;
        var forward=negativeBore?Vector3.back:Vector3.forward;
        var up=Vector3.ProjectOnPlane(tip-grip,forward);
        if(up.sqrMagnitude<axial*axial*.0025f)return false;
        var wf=gear.transform.InverseTransformDirection(body.transform.TransformDirection(forward));
        var wu=gear.transform.InverseTransformDirection(body.transform.TransformDirection(up.normalized));
        var hf=source.InverseTransformDirection(emission.forward);var hu=source.InverseTransformDirection(emission.up);
        offset=Quaternion.LookRotation(hf,hu)*Quaternion.Inverse(Quaternion.LookRotation(wf,wu));
        return true;
    }
}
