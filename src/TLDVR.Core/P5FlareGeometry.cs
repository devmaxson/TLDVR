using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private static bool TryGetP5FlareBodyCentre(Transform root,out Vector3 worldCentre)
    {
        worldCentre=default;
        if(root==null)return false;
        try
        {
            // Positively identified genuine FlareA body on both authored meshes.
            // Exclude cap, particles and inactive visual auxiliaries. Unknown or
            // ambiguous geometry retains established generic release semantics.
            var body=root.GetComponentsInChildren<MeshFilter>(true)
                .Where(f=>f!=null&&(f.name=="UncappedFlareMesh"
                    ||f.name.EndsWith("-UncappedFlareMesh",StringComparison.Ordinal))
                    &&f.sharedMesh!=null).ToArray();
            if(body.Length!=1)return false;
            worldCentre=body[0].transform.TransformPoint(body[0].sharedMesh.bounds.center);
            return float.IsFinite(worldCentre.x)&&float.IsFinite(worldCentre.y)&&float.IsFinite(worldCentre.z);
        }
        catch{return false;}
    }
    private static bool TrySnapshotP5FlareBodyCentre(PhysicalHandGrabState hand,GearItem gear,
        out Vector3 worldCentre)
    {
        worldCentre=default;
        return gear?.m_FlareItem!=null&&gear.name=="GEAR_FlareA"
            &&hand?.HasNativeVisualPose==true&&hand.NativeDetachedWeaponRoot!=null
            &&TryGetP5FlareBodyCentre(hand.NativeDetachedWeaponRoot.transform,out worldCentre);
    }
}
