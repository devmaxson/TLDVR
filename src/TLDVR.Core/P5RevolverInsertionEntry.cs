using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool P5RevolverInsertionEntry(P5ManualReload s,PhysicalHandGrabState hand,GearItem ammo,
        int index,Vector3 point,Vector3 centre,Vector3 step)
    {
        var chamber=s.Chambers[index];var live=chamber.Live.transform;
        var axis=live.TransformDirection(s.CylinderAxis).normalized;
        var scale=live.lossyScale;
        float radius=chamber.CaseRadius*Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z));
        float spacing=float.PositiveInfinity;
        for(int i=0;i<6;i++)if(i!=index){
            var other=s.Chambers[i].Live;var mesh=other.GetComponent<MeshFilter>().sharedMesh;
            spacing=Mathf.Min(spacing,(other.transform.TransformPoint(mesh.bounds.center)-centre).magnitude);
        }
        // Native38:35mm spheres overlap the actual28mm chamber pitch and
        // capture a neighbouring cartridge during lateral approach. Use the
        // actual case radius/pitch and a real axial entry, without moving the
        // controller, gun, virtual hand or cartridge to manufacture alignment.
        float capture=Mathf.Min(radius*.75f,spacing*.3f);
        var delta=point-centre;float axial=Vector3.Dot(delta,axis);
        bool aligned=capture>.001f&&Vector3.ProjectOnPlane(delta,axis).sqrMagnitude<capture*capture
            &&Mathf.Abs(axial)<.075f&&TryP5PhysicalCartridgeForward(hand,ammo,out var tip)&&Vector3.Dot(tip,axis)>.5f;
        if(!aligned){s.InsertionTarget=-1;s.InsertLatched=false;return false;}
        if(s.InsertionTarget!=index){
            s.InsertionTarget=index;s.InsertionStartAxial=axial;
            PulseControllerHaptics(hand.Right,.07f,.015f);return false;
        }
        // Six millimetres of actual forward seating after alignment. Lateral
        // travel past another hole, backwards motion and stationary overlap
        // cannot silently choose that chamber. Native clip capacity/type and
        // exact-round transaction are still validated by the existing caller.
        return Mathf.Abs(axial)<.035f&&axial-s.InsertionStartAxial>=.006f
            &&step.sqrMagnitude>.0000000025f&&Vector3.Dot(step,axis)>=step.magnitude*.5f;
    }
}
