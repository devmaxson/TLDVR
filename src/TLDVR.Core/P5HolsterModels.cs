using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private void DestroyP5SlotModel(P5WeaponSlot slot)
    {
        if(slot.Model!=null){slot.Model.SetActive(false);UnityEngine.Object.Destroy(slot.Model);}
        foreach(var mesh in slot.ModelMeshes)if(mesh!=null)UnityEngine.Object.Destroy(mesh);
        slot.ContactDepth=null;slot.ModelMeshes.Clear();slot.Model=null;slot.ModelGear=null;slot.ModelContact=null;
    }
    private void BuildP5SlotModel(P5WeaponSlot slot)
    {
        DestroyP5SlotModel(slot);
        var gear=slot.Gear;if(!P5OwnsInventoryGear(gear)||(!slot.Pocket && !SlotAcceptsGear(slot,gear)))return;
        var filters=gear.GetComponentsInChildren<MeshFilter>(true);
        if(filters.Length>48)throw new InvalidOperationException("Unexpected native firearm world render hierarchy");
        var lod0=new HashSet<int>();var lowerLods=new HashSet<int>();
        foreach(var group in gear.GetComponentsInChildren<LODGroup>(true)){
            var levels=group.GetLODs();
            for(int i=0;i<levels.Length;i++)foreach(var renderer in levels[i].renderers)if(renderer!=null)
                (i==0?lod0:lowerLods).Add(renderer.GetInstanceID());
        }
        var root=new GameObject("TLDVR-Native-Holstered-"+(slot.Pocket ? SafeGearName(gear,null) : slot.Type.ToString()));
        root.hideFlags=HideFlags.HideAndDontSave;root.layer=MotionHandsLayer;root.SetActive(false);
        slot.Model=root;slot.ModelGear=gear;
        var triangles=new List<P5SupportTriangle>();var bounds=new Bounds();bool any=false;
        int nativeOnlyParts = 0;
        foreach(var f in filters){
            var renderer=f.GetComponent<MeshRenderer>();var native=f.sharedMesh;
            if(renderer==null||native==null||native.vertexCount==0||native.vertexCount>20000
                ||!IsActiveRelativeToRoot(f.transform,gear.transform))continue;
            int id=renderer.GetInstanceID();if(lowerLods.Contains(id)&&!lod0.Contains(id))continue;
            var basis=gear.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            if (!native.isReadable)
            {
                // The two DLC knife meshes render natively but do not expose
                // CPU triangles. Keep their unmodified mesh, material and local
                // transform. Their forearm draw already uses the fitted socket.
                bool nativeForearm = slot.Pocket && f.transform.parent == gear.transform
                    && (gear.name, native.name) is (("GEAR_CougarClawKnife", "CougarClawKnifeMesh")
                        or ("GEAR_SurvivalKnife", "SurvivalKnifeMesh"));
                if (!nativeForearm) continue;
                var renderPart = new GameObject(f.name) { hideFlags = HideFlags.HideAndDontSave, layer = MotionHandsLayer };
                renderPart.transform.SetParent(root.transform, false);
                renderPart.transform.localPosition = f.transform.localPosition;
                renderPart.transform.localRotation = f.transform.localRotation;
                renderPart.transform.localScale = f.transform.localScale;
                renderPart.AddComponent<MeshFilter>().sharedMesh = native;
                renderPart.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                nativeOnlyParts++;
                var sourceBounds = native.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = basis.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? sourceBounds.min.x : sourceBounds.max.x,
                        (corner & 2) == 0 ? sourceBounds.min.y : sourceBounds.max.y,
                        (corner & 4) == 0 ? sourceBounds.min.z : sourceBounds.max.z));
                    if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                    else bounds.Encapsulate(point);
                }
                continue;
            }
            var normalsBasis=basis.inverse.transpose;
            var vertices=native.vertices.Select(v=>basis.MultiplyPoint3x4(v)).ToArray();
            var mesh=UnityEngine.Object.Instantiate(native);slot.ModelMeshes.Add(mesh);
            mesh.name="TLDVR-Holster-"+native.name;mesh.hideFlags=HideFlags.HideAndDontSave;
            mesh.vertices=vertices;
            if(native.normals?.Length==vertices.Length)mesh.normals=native.normals.Select(v=>normalsBasis.MultiplyVector(v).normalized).ToArray();
            mesh.RecalculateBounds();
            var child=new GameObject(f.name);child.hideFlags=HideFlags.HideAndDontSave;child.layer=MotionHandsLayer;
            child.transform.SetParent(root.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh=mesh;
            child.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            foreach(var v in vertices){if(!any){bounds=new Bounds(v,Vector3.zero);any=true;}else bounds.Encapsulate(v);}
            var indices=mesh.triangles;
            for(int i=0;i+2<indices.Length;i+=3){
                var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];
                var box=new Bounds(a,Vector3.zero);box.Encapsulate(b);box.Encapsulate(c);
                triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=box});
            }
        }
        if(!any || (triangles.Count==0 && nativeOnlyParts==0)){DestroyP5SlotModel(slot);return;}
        slot.ModelBounds=bounds;slot.ModelRotationBasis=Quaternion.Inverse(CreateBoundsBasis(bounds));
        // Authored world model and scale only. No GearItem, Collider, physics,
        // animator, native script, ammo payload or second inventory is cloned.
        root.transform.localScale=gear.transform.lossyScale;
        if (triangles.Count > 0)
        {
            var surface = triangles.ToArray();
            slot.ModelContact = new P5RifleSupport { Visual = root.transform, ContactTriangles = surface, ContactIndex = new P5SurfaceIndex(surface) };
        }
        LoggerInstance.Msg($"P5-HOLSTER native-model type={slot.Type} gear={SafeInstanceId(gear)} renderers={slot.ModelMeshes.Count + nativeOnlyParts} nativeScale={root.transform.localScale} duplicateGear=False");
    }
    private void UpdateP5SlotModel(P5WeaponSlot slot,bool visible)
    {
        if(slot.ModelGear!=slot.Gear){DestroyP5SlotModel(slot);}
        if(visible&&slot.Model==null)BuildP5SlotModel(slot);
        if(slot.Model==null)return;
        if (Mounted(GearMount(slot),out var surface)) {
            PlaceSlotOnFabric(slot,surface); slot.Model.SetActive(visible); return;
        }
        var native=Quaternion.LookRotation(Vector3.down,slot.BodyRotation*Vector3.forward)*slot.ModelRotationBasis;
        var rotation=slot.BodyRotation*P5SlotRotation(P5WeaponSlotKey(slot))*Quaternion.Inverse(slot.BodyRotation)*native;
        slot.Model.transform.SetPositionAndRotation(slot.Position-rotation*Vector3.Scale(slot.ModelBounds.center,slot.Model.transform.localScale),rotation);
        slot.Model.SetActive(visible);
    }
}
