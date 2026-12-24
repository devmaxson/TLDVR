using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // The coastal and burbot prefabs use the opposite longitudinal axis.
    // Roll in model space, before the head's yaw. Never mirror the gear.
    private static Quaternion FishDisplayRotation(string id)
    {
        bool reversed=StockFishSource(id).OppositeEnd;
        return Quaternion.AngleAxis(reversed?-90:90,Vector3.up)
            *Quaternion.AngleAxis(id is "GEAR_RawBurbot" or "GEAR_RawRedIrishLord" ? 0 : reversed?-90:90, Vector3.forward);
    }

    private static Bounds FishSection(FishSections profile,float z)
    {
        float t=Mathf.InverseLerp(profile.First,profile.Last,z)*(profile.Ring.Length-1);
        int i=Mathf.Min(Mathf.FloorToInt(t),profile.Ring.Length-2);
        var p=Vector4.Lerp(profile.Ring[i],profile.Ring[i+1],t-i);
        return new Bounds(new Vector3(p.x,p.y,Mathf.Clamp(z,profile.First,profile.Last)),
            new Vector3(2*p.z,2*p.w,0));
    }

    // One cross section on pickup, in gear space. No live solver or gravity snap.
    // The player's approach fixes the orientation and the touched part fixes z.
    private static void HoldFish(UtilityGripBinding b,StockFish fish,Vector3 hit,
        Quaternion original,Quaternion palm,Vector3 scale)
    {
        b.HandRotation=original;
        var profile=SectionsForFish(fish.MeshName);
        var section=FishSection(profile,hit.z);
        var e=Vector3.Scale(section.extents,scale);
        var along=original*Vector3.forward;
        var normal=palm*Vector3.up;
        var axial=Mathf.Abs(Vector3.Dot(normal,along));
        var wrap=Mathf.InverseLerp(.054f,.016f,Mathf.Min(e.x,e.y));
        b.Channels=Vector3.Lerp(new Vector3(.105f,.205f,.20f),new Vector3(.545f,.66f,.29f),wrap);
        b.ItemCentre=section.center;

        // A palm facing down the length of the fish cannot wrap the full girth.
        // Meet its edge with the pads. From the side it rests across the palm.
        // Blend continuously so turning the hand before pickup never flips ends.
        float Radius(Vector3 worldDirection){
            var dir=Quaternion.Inverse(original)*worldDirection;
            return 1f/Mathf.Sqrt(Mathf.Max(1f,dir.x*dir.x/(e.x*e.x)+dir.y*dir.y/(e.y*e.y)));
        }
        var alongPads=Vector3.ProjectOnPlane(palm*Vector3.forward,along);
        var acrossPalm=Vector3.ProjectOnPlane(normal,along);
        float girth=Mathf.Max(e.x,e.y);
        float depth=alongPads.sqrMagnitude>.01f?Radius(alongPads.normalized):girth;
        float width=acrossPalm.sqrMagnitude>.01f?Radius(acrossPalm.normalized):girth;
        var padSeat=new Vector3((b.Hand.Right?-1:1)*(.026f+.008f*wrap),.049f,.109f+1.65f*depth);
        // Keep the larger flank outside the palm. A narrow tail can sit
        // deeper between the curled fingertips and thumb.
        float inset=.018f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1f,wrap));
        var palmSeat=new Vector3(0,.073f+width-inset,.071f);
        b.HandPoint=b.Hand.NativePalmWrist+palm*Vector3.Lerp(palmSeat,padSeat,
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.94f,axial)));
    }
}
