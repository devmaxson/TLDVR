using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // One adjustment to the existing bilateral pose at contact or glove change.
    // The local contact is kept until release. Never move a controller or reflect a mesh.
    private static void FitContact(UtilityGripBinding b, ContactStyle style, Vector3 hit, Quaternion original, bool right, Vector3? previewScale=null)
    {
        if (!TryGetActiveGearLocalVisualBounds(b.Gear,out var bounds))return;
        // Skinned logbook covers include a second, unfolded bind-pose bound.
        // Match BookGrips and use the measured closed cover for both hands.
        if(style==ContactStyle.Page){
            var cover=StockBookSource(b.Gear.name);
            if(cover.SkinnedCentre is { } closed && cover.VariantSize.sqrMagnitude>0)
                bounds=new Bounds(closed,cover.VariantSize);
        }
        var s=previewScale ?? b.Gear.transform.lossyScale;
        var e=bounds.extents;
        var world=Vector3.Scale(e,s);
        if (world.x<0 || world.y<0 || world.z<0 || world.sqrMagnitude<.000025f)return;
        var center=bounds.center;
        // Older F8-style bindings can use the mesh root as pivot. Rebase at the
        // actual fingertip pads before sliding, compensating the offset exactly.
        var measured=MeasuredContactCentre(b.Gear.name,right);
        bool edge=measured.HasValue;
        if(measured is { } pivot){
            b.HandPoint+=b.HandRotation*Vector3.Scale(pivot-b.ItemCentre,s);
            b.ItemCentre=pivot;
        }
        var seat=b.ItemCentre;
        int longest=world.x>world.z ? 0 : 2;
        if(world.y>world[longest])longest=1;
        var axis=longest==0 ? Vector3.right : longest==1 ? Vector3.up : Vector3.forward;
        void Slide(float space,float maxTravel)
        {
            float scale=Mathf.Max(.001f,s[longest]);
            float range=Mathf.Max(0,e[longest]-space/scale);
            float target=Mathf.Clamp(hit[longest]-center[longest],-range,range)+center[longest];
            b.ItemCentre=seat+axis*Mathf.Clamp(target-seat[longest],-maxTravel/scale,maxTravel/scale);
        }
        void Face(Vector3 normal)
        {
            var alt=b.HandRotation*Quaternion.AngleAxis(180f,normal);
            if(Quaternion.Angle(alt,original)<Quaternion.Angle(b.HandRotation,original))b.HandRotation=alt;
        }
        switch(style){
            case ContactStyle.Handle:
                // Lengths in gear space. No grip on the blade or metal head.
                var id=b.Gear.name;
                var (low,high)=id switch{
                    "GEAR_Hatchet"=>(-.151f,-.044f),
                    "GEAR_HatchetImprovised"=>(-.695f,-.20f),
                    "GEAR_Hammer"=>(-.478f,.18f),
                    "GEAR_Firestriker"=>(-.069f,-.015f),
                    _=>(-.190f,.153f)
                };
                b.ItemCentre.x=Mathf.Clamp(hit.x,low,high);
                if(id=="GEAR_Prybar")
                {
                    // Choose the end nearest the approach before resolving roll.
                    if(Vector3.Dot(original*Vector3.right,b.HandRotation*Vector3.right)<0f)
                        b.HandRotation*=Quaternion.AngleAxis(180f,Vector3.up);
                    PreserveTwist(b,original,Vector3.right);
                }
                else if(id!="GEAR_Firestriker") PreserveTwist(b,original,Vector3.right,14f);
                break;
            case ContactStyle.Page:
                // Distance from the original contact to its edge measures the
                // bite of the fingers. Transfer this depth even to a short edge.
                // Posters are authored in XY, the other flat covers in XZ.
                bool poster=b.Gear.name is "GEAR_CougarPoster1" or "GEAR_CougarPoster2";
                int height=poster?1:2, depth=poster?2:1;
                Vector3 normal=poster?Vector3.forward:Vector3.up;
                Vector3 vertical=poster?Vector3.up:Vector3.forward;
                if (world[depth]>Mathf.Min(world.x,world[height]) || world.x<.012f || world[height]<.012f)break;
                var r=hit-center;var a=seat-center;
                bool oldX=world.x-Mathf.Abs(a.x*s.x)<world[height]-Mathf.Abs(a[height]*s[height]);
                bool newX=world.x-Mathf.Abs(r.x*s.x)<world[height]-Mathf.Abs(r[height]*s[height]);
                int oldAxis=oldX?0:height, target=newX?0:height, along=newX?height:0;
                var priorSide=(oldX?Vector3.right:vertical)*Mathf.Sign(a[oldAxis]);
                var nextSide=(newX?Vector3.right:vertical)*Mathf.Sign(r[target]);
                float bite=Mathf.Clamp(world[oldAxis]-Mathf.Abs(a[oldAxis]*s[oldAxis]),.009f,.035f);
                r[target]=Mathf.Sign(r[target])*Mathf.Max(0,world[target]-bite)/s[target];
                float span=Mathf.Max(0,world[along]-.026f)/s[along];
                r[along]=Mathf.Clamp(r[along],-span,span);
                r[depth]=a[depth];
                b.ItemCentre=center+r;
                b.HandRotation*=Quaternion.AngleAxis(Vector3.SignedAngle(nextSide,priorSide,normal),normal);
                Face(nextSide);
                PreserveTwist(b,original,normal,16f);
                break;
            case ContactStyle.Rim:
                // The three wedge meshes have a straight crust, not a circular bowl rim.
                if (b.Gear.name is "GEAR_CookedPieForagers" or "GEAR_CookedPiePeach" or "GEAR_CookedPieRoseHip"){
                    b.ItemCentre.x+=Mathf.Clamp((hit.x-center.x)*.18f,-.012f/s.x,.012f/s.x);
                    PreserveTwist(b,original,Vector3.up,12f);
                    break;
                }
                Vector3 from=Vector3.ProjectOnPlane(hit-center,Vector3.up);
                Vector3 to=Vector3.ProjectOnPlane(seat-center,Vector3.up);
                if (from.magnitude<.003f || to.magnitude<.003f)break;
                if(Mathf.Min(e.x,e.z)<.83f*Mathf.Max(e.x,e.z)) {PreserveTwist(b,original,Vector3.up,15f);break;}
                b.ItemCentre=center+from.normalized*to.magnitude;
                b.ItemCentre.y=seat.y;
                b.HandRotation*=Quaternion.AngleAxis(Vector3.SignedAngle(from,to,Vector3.up),Vector3.up);
                break;
            case ContactStyle.Round:
                // Slide over the useful circumference. Keep the cap and base clear.
                if(world.y>=Mathf.Max(world.x,world.z)*.84f){longest=1;axis=Vector3.up;}
                Slide(Mathf.Min(.046f,.64f*world[longest]),.116f);
                // A surface grab must not undo the exposed upper rim.
                // Keep the remaining travel on the lower part of the can.
                if (longest==1 && CanWithRim(b.Gear.name))
                    b.ItemCentre.y=Mathf.Min(seat.y,b.ItemCentre.y);
                PreserveTwist(b,original,axis);
                break;
            case ContactStyle.Snack:
                // The top third stays available at the mouth.
                float reach=Mathf.Max(0,world[longest]-.020f);
                float sign=Mathf.Sign(seat[longest]-center[longest]);
                float distance=Mathf.Clamp(sign*(hit[longest]-center[longest])*s[longest],.36f*reach,reach);
                b.ItemCentre[longest]=center[longest]+sign*distance/Mathf.Max(.001f,s[longest]);
                Face(axis);
                break;
            case ContactStyle.Pack:
                if(edge){
                    // Slide across a sealed seam, never through the middle of the packet.
                    // Flat packs gripped near a corner have different amounts of
                    // usable edge in the two directions. A symmetric limit based
                    // on the nearer corner pinned even long seams in one hand.
                    int seam=b.Gear.name switch {
                        "GEAR_BottleCaffeine"=>1,
                        "GEAR_WaterPurificationTablets" or "GEAR_CashBundle" or "GEAR_SewingKit"=>2,
                        _=>-1
                    };
                    if(seam>=0){
                        float margin=Mathf.Max(0,world[seam]-.009f)/s[seam];
                        float desired=Mathf.Clamp(hit[seam]-center[seam],-margin,margin)+center[seam];
                        float reachAlong=.052f/s[seam];
                        b.ItemCentre[seam]+=Mathf.Clamp(desired-seat[seam],-reachAlong,reachAlong);
                        PreserveTwist(b,original,axis,9f);
                        break;
                    }
                    int tangent=-1;
                    float length=0;
                    for(int j=0;j<3;j++){
                        float left=world[j]-Mathf.Abs(seat[j]-center[j])*s[j];
                        if(left>length && left>.014f){length=left;tangent=j;}
                    }
                    if(tangent>=0){
                        float travel=Mathf.Min(.042f,length-.009f)/s[tangent];
                        b.ItemCentre[tangent]+=Mathf.Clamp(hit[tangent]-seat[tangent],-travel,travel);
                    }
                    PreserveTwist(b,original,axis,9f);
                    break;
                }
                Slide(Mathf.Min(.037f,.70f*world[longest]),.049f);
                Face(axis);
                PreserveTwist(b,original,axis,10f);
                break;
            case ContactStyle.Wood:
                Slide(.041f,b.Gear.name=="GEAR_Carrot"?.034f:.109f);
                Face(axis==Vector3.up ? Vector3.right : Vector3.up);
                PreserveTwist(b,original,axis,37f);
                break;
        }
    }
}
