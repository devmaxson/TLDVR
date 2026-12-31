#if !WINTERMUTE
using System.Collections.Generic;
using UnityEngine;
using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // During pickup there is a gap between hiding the world animal and allowing
    // the held prop. Keep the last actual pose. No copied AI, colliders or gear.
    private GameObject liftPreview;
    private readonly List<Mesh> liftMeshes=new();
    private readonly List<Renderer> hiddenAnimalParts=new();
    private Vector3 animalGroundDirection;
    private float previewUntil;
    private bool pickupScanned;
    private void EndLiftPreview()
    {
        previewUntil=0;
        foreach(var part in hiddenAnimalParts)
            try{if(part)part.forceRenderingOff=false;}catch{}
        hiddenAnimalParts.Clear();
        if(liftPreview){
            liftPreview.SetActive(false);
            UnityEngine.Object.Destroy(liftPreview);
        }
        liftPreview=null;
        foreach(var mesh in liftMeshes)if(mesh)UnityEngine.Object.Destroy(mesh);
        liftMeshes.Clear();
    }

    private void BeginLiftPreview(BaseAi actor,Vector3 palm)
    {
        pickupScanned=false;animalGroundDirection=Vector3.zero;
        try{
            liftPreview=new GameObject("TLDVR-Lift-Wildlife"){hideFlags=HideFlags.HideAndDontSave};
            liftPreview.SetActive(false);
            liftPreview.transform.position=animalStart;
            foreach(var skin in actor.GetComponentsInChildren<SkinnedMeshRenderer>(false)){
                if(!skin || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh ||
                    skin.sharedMesh.vertexCount==0 || liftMeshes.Count>=12)continue;
                var mesh=new Mesh{hideFlags=HideFlags.HideAndDontSave};
                liftMeshes.Add(mesh);
                skin.BakeMesh(mesh,false);
                try{if(!animalSeat.Measured && WildlifeContact.Read(skin,mesh,palm,out var site)){
                    animalSeat=site;
                    animalGroundDirection=site.Forward;
                }}catch{animalSeat=default;}
                var part=new GameObject("Lift-"+skin.name){layer=MotionHandsLayer,hideFlags=HideFlags.HideAndDontSave};
                part.transform.SetParent(liftPreview.transform,false);
                part.transform.SetPositionAndRotation(skin.transform.position,skin.transform.rotation);
                part.transform.localScale=skin.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                var output=part.AddComponent<MeshRenderer>();
                output.sharedMaterials=skin.sharedMaterials;
                output.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                if(animalGroundDirection!=Vector3.zero)continue;
                foreach(var bone in skin.bones){
                    if(!bone || !bone.name.EndsWith("head",System.StringComparison.OrdinalIgnoreCase) ||
                       bone.name.StartsWith("capsule",System.StringComparison.OrdinalIgnoreCase))continue;
                    var delta=bone.position-animalStart;
                    if(delta.sqrMagnitude>.0016f && delta.sqrMagnitude<.25f)animalGroundDirection=delta;
                    break;
                }
            }
            if(liftMeshes.Count==0){EndLiftPreview();return;}
            previewUntil=Time.unscaledTime+.55f;
        }catch{EndLiftPreview();}
    }

    private void ShowLiftPreview()
    {
        if(!liftPreview)return;
        if(!rescuedAnimal || liveView || Time.unscaledTime>previewUntil || animalViewFault || !_sessionFocused){
            EndLiftPreview();return;
        }
        if(pickupScanned)return;
        var root=_motionPlayerAnimation?.m_Root;
        if(!root)return;
        pickupScanned=true;
        liftPreview.SetActive(true);
        foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
            if(!skin || skin.forceRenderingOff || !skin.sharedMesh)continue;
            var id=(skin.name+" "+skin.sharedMesh.name).ToLowerInvariant();
            if(!id.Contains("rabbit") && !id.Contains("ptarmigan") && !id.Contains("bunny") &&
               !id.Contains("hare_") && skin.name!="mesh_eyes")continue;
            hiddenAnimalParts.Add(skin);
            skin.forceRenderingOff=true;
        }
    }
}
#endif
