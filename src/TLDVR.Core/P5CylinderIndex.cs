using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Index only the existing native cylinder/cartridge meshes. Payload order,
    // conditions, live/spent counts and native Fire remain GunItem's authority.
    // TLD selects the next live FIFO payload; this presents that exact chamber
    // at the real bore when the native shot is observed. No synthetic shots,
    // empty-chamber ammo edits or imported animation.
    private void UpdateP5CylinderIndex(P5ManualReload s)
    {
        if(s.Type!=GunType.Revolver||s.Chambers?.Length!=6)return;
        if(s.CylinderParts==null){
            var source=s.Primary.NativeSourceProp;
            var emission=s.Primary.NativeWeapon?.m_BulletEmissionPoint?.transform;
            if(source==null||emission==null)return;
            s.CylinderAxis=source.InverseTransformDirection(emission.forward).normalized;
            var centres=s.Chambers.Select(c=>c.Live?.GetComponent<MeshFilter>()?.sharedMesh?.bounds.center).ToArray();
            if(centres.Any(c=>!c.HasValue))return;
            s.CylinderPivot=centres.Aggregate(Vector3.zero,(v,c)=>v+c.Value)/6f;
            s.CylinderTarget=Vector3.ProjectOnPlane(source.InverseTransformPoint(emission.position)-s.CylinderPivot,s.CylinderAxis);
            if(s.CylinderTarget.sqrMagnitude<.00001f)return;
            s.CylinderParts=s.MovingParts.Where(t=>t!=null
                &&(t.name.Contains("cylinder_geo",StringComparison.Ordinal)||t.name.Contains("Cartridge",StringComparison.Ordinal))).ToArray();
            if(s.CylinderParts.Length!=7){s.CylinderParts=null;return;}
        }
        int index=P5Mechanism(s.Gear).RevolverPresentedChamber;
        var mesh=s.Chambers[index].Live.GetComponent<MeshFilter>().sharedMesh;
        var radial=Vector3.ProjectOnPlane(mesh.bounds.center-s.CylinderPivot,s.CylinderAxis);
        if(radial.sqrMagnitude<.00001f)return;
        s.CylinderSpin=Quaternion.AngleAxis(Vector3.SignedAngle(radial,s.CylinderTarget,s.CylinderAxis),s.CylinderAxis);
        P5ManualPartContactPose(s,s.Amount,out var p,out var q);
        foreach(var t in s.CylinderParts)t.SetLocalPositionAndRotation(p,q);
    }
    private static void P5ManualPartContactPose(P5ManualReload s,float amount,out Vector3 p,out Quaternion q)
    {
        P5ManualPartPose(s,amount,out p,out q);
        if(s.Type!=GunType.Revolver)return;
        // Compose the genuine crane hinge with cylinder axial rotation. The
        // crane and extractor rod keep their own unspun mechanism authorities.
        p+=q*(s.CylinderPivot-s.CylinderSpin*s.CylinderPivot);
        q*=s.CylinderSpin;
    }
}
