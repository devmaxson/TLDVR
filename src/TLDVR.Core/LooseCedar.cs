using Il2Cpp;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Only the loose cedar limbs. TreeDiffuse2018 renders a flat black silhouette
    // in the XR eye pass here. Keep the actual bark map and UVs, no shared edits.
    private Material looseBark;
    private readonly HashSet<int> seenLogs=new();
    private readonly Dictionary<int,(Renderer Mesh,Material Native)> limbMaterials=new();
    private Il2CppReferenceArray<Collider> nearbyLogs;
    private Vector3 checkedWood;
    private float nextBark;
    private void CheckLooseWood(){
        if(!_xrWorldCamera || _flatModeRequested || Time.unscaledTime<nextBark)return;
        nextBark=Time.unscaledTime+.55f;
        var center=_xrWorldCamera.transform.position;
#if WINTERMUTE
        try{CheckSawPine(center);}catch{sawSearches=4;}
#endif
        if((center-checkedWood).sqrMagnitude<1.6f)return;
        checkedWood=center;
        nearbyLogs??=new(80);
        int n=Physics.OverlapSphereNonAlloc(center,7f,nearbyLogs,1<<19,QueryTriggerInteraction.Collide);
        for(int i=0;i<n;i++){
            var hit=nearbyLogs[i];
            if(!hit)continue;
            var log=hit.GetComponentInParent<BreakDown>();
            if(!log || !log.name.StartsWith("INTERACTIVE_LimbA",StringComparison.Ordinal) || !seenLogs.Add(log.GetInstanceID()))continue;
            foreach(var mesh in log.GetComponentsInChildren<MeshRenderer>(true)){
                var orig=mesh.sharedMaterial;
                if(!orig || !orig.shader || orig.shader.name!="_LongDark/Nature/TLD_TreeDiffuse2018" ||
                   !mesh.name.StartsWith("TRN_BranchA_LOD",StringComparison.Ordinal) || !orig.mainTexture ||
                   orig.mainTexture.name!="TRN_TreeCedarBark_Snow_B")continue;
                if(!looseBark){
                    var shader=Shader.Find("Standard");
                    if(!shader || !shader.isSupported)return;
                    looseBark=new Material(shader){hideFlags=HideFlags.DontSave,mainTexture=orig.mainTexture,
                        mainTextureScale=orig.mainTextureScale,mainTextureOffset=orig.mainTextureOffset};
                    looseBark.SetFloat("_Glossiness",.02f);
                }
                limbMaterials[mesh.GetInstanceID()]=(mesh,orig);
                mesh.sharedMaterial=looseBark;
            }
        }
    }
    private void RestoreLooseWood(){
#if WINTERMUTE
        try{RestoreSawPine();}catch{}
#endif
        foreach(var pair in limbMaterials.Values)if(pair.Mesh && pair.Mesh.sharedMaterial==looseBark)pair.Mesh.sharedMaterial=pair.Native;
        seenLogs.Clear();limbMaterials.Clear();checkedWood=Vector3.zero;nextBark=0;
        if(looseBark)UnityEngine.Object.Destroy(looseBark);
        looseBark=null;
    }
}
