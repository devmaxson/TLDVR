using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Signed visible-geometry conversion only for the two proved installed
    // prefab pairs. AABB centre is not a muzzle/cap landmark. Unknown assets
    // retain the existing release conversion; no global half-turn rule.
    private static bool TryP5VisibleReleaseOffset(PhysicalHandGrabState hand,
        GameObject detached,out Quaternion offset)
    {
        offset=Quaternion.identity;
        try
        {
            var gear=hand.NativeEquippedItem;
            if(gear==null||detached==null)return false;
            if(gear.m_GunItem?.m_GunType==GunType.FlareGun)
                return TryP5FlareGunVisibleRelease(hand,detached,out offset);
            var filters=detached.GetComponentsInChildren<MeshFilter>(true);
            if(gear.m_GunItem?.m_GunType==GunType.Rifle)
            {
                var held=filters.FirstOrDefault(f=>f.sharedMesh!=null&&f.name.EndsWith("-mesh_rifle",StringComparison.Ordinal));
                var worldParts=gear.GetComponentsInChildren<MeshFilter>(true);
                var world=worldParts.FirstOrDefault(f=>f.sharedMesh?.name=="HuntingRifleMesh");
                if(world==null){
                    world=worldParts.Where(f=>f && f.sharedMesh && f.sharedMesh.isReadable &&
                            TryP5RifleBarrelAxis(f.sharedMesh,out _))
                        .OrderByDescending(f=>f.sharedMesh.bounds.size.z*f.transform.lossyScale.z).FirstOrDefault();
                }
                if(held==null||world==null||!TryP5RifleBarrelAxis(held.sharedMesh,out var hf)
                    ||!TryP5RifleBarrelAxis(world.sharedMesh,out var wf))return false;
                var heldFrame=Quaternion.LookRotation(detached.transform.InverseTransformDirection(held.transform.TransformDirection(hf)),
                    detached.transform.InverseTransformDirection(held.transform.up));
                var worldFrame=Quaternion.LookRotation(gear.transform.InverseTransformDirection(world.transform.TransformDirection(wf)),
                    gear.transform.InverseTransformDirection(world.transform.up));
                offset=heldFrame*Quaternion.Inverse(worldFrame);
                return true;
            }
            if(gear.name!="GEAR_FlareA"||gear.m_FlareItem==null)return false;
            var body=filters.FirstOrDefault(f=>f.sharedMesh!=null&&f.name.EndsWith("-UncappedFlareMesh",StringComparison.Ordinal));
            var worldBody=gear.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.sharedMesh?.name=="UncappedFlareMesh");
            // The FPS FX group origin is NOT the authored visible burn tip.
            // The measured, unique Core renderer is that tip for this prefab.
            var heldTips=detached.GetComponentsInChildren<Renderer>(true).Where(r=>r.name=="Core").ToArray();
            var heldFx=heldTips.Length==1?heldTips[0].gameObject:null;
            // Same measured distinction on the world prefab: FX group origin
            // lies inside the tube; its Core child is at the authored burn end.
            var worldTips=gear.m_FlareItem.m_FXGameObject?.GetComponentsInChildren<Renderer>(true).Where(r=>r.name=="Core").ToArray();
            var worldFx=worldTips?.Length==1?worldTips[0].gameObject:null;
            if(body==null||worldBody==null||heldFx==null||worldFx==null)return false;
            if(!TryP5FlareTipAxis(body,heldFx.transform.position,out var heldAxis)
                ||!TryP5FlareTipAxis(worldBody,worldFx.transform.position,out var worldAxis))return false;
            heldAxis=detached.transform.InverseTransformDirection(body.transform.TransformDirection(heldAxis)).normalized;
            worldAxis=gear.transform.InverseTransformDirection(worldBody.transform.TransformDirection(worldAxis)).normalized;
            // The cylindrical flare has no gun sight/up frame. Preserve axial
            // roll by the minimal rotation between the genuine authored FX tips.
            offset=Quaternion.FromToRotation(worldAxis,heldAxis);
            return true;
        }
        catch{return false;}
    }

    private static bool TryP5FlareTipAxis(MeshFilter body,Vector3 tip,out Vector3 axis)
    {
        axis=Vector3.zero;
        // Imported/reused Mesh.bounds can carry a different authored basis.
        // Reduce the actual vertices used by this visible renderer once at bind.
        var vertices=body.sharedMesh.vertices;
        if(vertices==null||vertices.Length<8||vertices.Length>20000)return false;
        var min=vertices.Aggregate(Vector3.positiveInfinity,Vector3.Min);
        var max=vertices.Aggregate(Vector3.negativeInfinity,Vector3.Max);
        var b=new Bounds((min+max)*.5f,max-min);var s=b.size;
        var i=s.x>s.y?(s.x>s.z?0:2):(s.y>s.z?1:2);
        if(s[i]<.05f||s[i]<3f*Mathf.Max(s[(i+1)%3],s[(i+2)%3]))return false;
        var d=body.transform.InverseTransformPoint(tip)-b.center;
        if(Mathf.Abs(d[i])<b.extents[i]*.5f)return false;
        axis[i]=Mathf.Sign(d[i]);return true;
    }

    private static bool TryP5RifleBarrelAxis(Mesh mesh,out Vector3 axis)
    {
        axis=Vector3.zero;var b=mesh.bounds;
        if(b.size.z<3f*Mathf.Max(b.size.x,b.size.y)||mesh.vertexCount>20000)return false;
        var vertices=mesh.vertices;if(vertices==null||vertices.Length<32)return false;
        float Width(bool positive)
        {
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);var count=0;
            var threshold=positive?b.max.z-b.size.z*.2f:b.min.z+b.size.z*.2f;
            foreach(var v in vertices){if(positive?v.z<threshold:v.z>threshold)continue;
                min=Vector2.Min(min,new Vector2(v.x,v.y));max=Vector2.Max(max,new Vector2(v.x,v.y));count++;}
            return count<8?0f:(max-min).sqrMagnitude;
        }
        var negative=Width(false);var positive=Width(true);
        if(negative<=0f||positive<=0f||Mathf.Max(negative,positive)<Mathf.Min(negative,positive)*1.5f)return false;
        axis=positive<negative?Vector3.forward:Vector3.back;return true;
    }
}
