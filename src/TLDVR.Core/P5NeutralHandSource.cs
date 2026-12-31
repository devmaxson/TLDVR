using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5NeutralHandSource
    {
        public GameObject Root;
        public SkinnedMeshRenderer Renderer,Original;
        public Transform Left,Right;
        public string Asset;
    }
    private AssetBundle _p5NeutralHandBundle;
    private string[] _p5NeutralHandAssetNames;
    private readonly Dictionary<(int,bool),GameObject> _p5NeutralHandTemplates=new();
    private readonly Dictionary<(int,bool),string> _p5NeutralHandTemplatePaths=new();
    private readonly Dictionary<int,P5NeutralHandSource> _p5NeutralHandSources=new();
    private readonly HashSet<int> _p5NeutralHandSourceWarnings=new();
    private GameObject FindP5NeutralHandTemplate(SkinnedMeshRenderer original,out string asset)
    {
        asset=null;var mesh=original.sharedMesh;if(mesh==null)return null;
        // Shared meshes can be present in more than one neutral rig. A change of
        // character in the same process must not retain the last actor's wrist.
#if WINTERMUTE
        var key=(mesh.GetInstanceID(),TLDVR.Core.WintermutePlayer.CurrentVoice==Il2Cpp.VoicePersona.Female);
#else
        var key=(mesh.GetInstanceID(),Il2Cpp.PlayerManager.m_VoicePersona==Il2Cpp.VoicePersona.Female);
#endif
        if(_p5NeutralHandTemplates.TryGetValue(key,out var cached)&&cached!=null){asset=_p5NeutralHandTemplatePaths[key];return cached;}
        AssetBundle source;
        string[] paths;
#if !WINTERMUTE
        // The DLC hand is not part of the base hand bundle. Its mesh uses
        // this spelling, while the actual prefab and gear use Tactical.
        // Look only on a hand rebuild, and only in the already loaded DLC.
        if (trialEnabled && mesh.name == "TackticalGlovesMesh")
        {
            source = null;
            var loaded = AssetBundle.GetAllLoadedAssetBundles().Cast<Il2CppSystem.Collections.IEnumerable>().GetEnumerator();
            while (loaded.MoveNext())
            {
                var bundle = loaded.Current.TryCast<AssetBundle>();
                if (bundle != null && bundle.name == "eb0176cf6f11295c865d1621cbf764fb.bundle")
                {
                    source = bundle;
                    break;
                }
            }
            if (source == null) return null;
            paths = new[] { "Assets/ArtAssets/Characters/FP_Rig/Clothes/Hands/FPH_TacticalGloves_M.prefab" };
        }
        else
#endif
        {
            if(_p5NeutralHandBundle==null){
                var iterator=AssetBundle.GetAllLoadedAssetBundles().Cast<Il2CppSystem.Collections.IEnumerable>().GetEnumerator();
                while(iterator.MoveNext()){
                    var bundle=iterator.Current.TryCast<AssetBundle>();
                    if(bundle!=null&&bundle.name=="029767cd12cbc49bc622d37589ffb3ec.bundle"){
                        _p5NeutralHandBundle=bundle;break;
                    }
                }
                _p5NeutralHandAssetNames=null;
            }
            if(_p5NeutralHandBundle==null)return null;
            _p5NeutralHandAssetNames??=_p5NeutralHandBundle.GetAllAssetNames().Where(p=>
                p.StartsWith("assets/artassets/characters/fp_rig/clothes/hands/",StringComparison.OrdinalIgnoreCase)
                &&p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).ToArray();
            source = _p5NeutralHandBundle;
            paths = _p5NeutralHandAssetNames;
        }
        if(paths.Length>64)throw new InvalidOperationException("Native hand asset set outside inspected bounded source");
        string preferred = trialEnabled ? mesh.name switch
        {
            "BareHand_M" => "/fph_barehands_m.prefab",
            "Hands_F" => "/fph_barehands_f.prefab",
            "FleeceMittens" => key.Item2 ? "/fph_fleecemittens_f.prefab" : "/fph_fleecemittens_m.prefab",
#if WINTERMUTE
            "BasicGloves" => TLDVR.Core.WintermutePlayer.CurrentVoice == Il2Cpp.VoicePersona.Female
#else
            "BasicGloves" => Il2Cpp.PlayerManager.m_VoicePersona == Il2Cpp.VoicePersona.Female
#endif
                ? "/fph_basicgloves_f.prefab" : "/fph_basicgloves_m.prefab",
            _ => null
        } : null;
        int first = preferred == null ? -1 : Array.FindIndex(paths,
            path => path.EndsWith(preferred, StringComparison.OrdinalIgnoreCase));
        for (int entry = first < 0 ? 0 : -1; entry < paths.Length; entry++)
        {
            if (entry == first) continue;
            var path = paths[entry < 0 ? first : entry];
            var prefab=source.LoadAsset(path,Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
            if(prefab==null||prefab.scene.IsValid())continue;
            var skins=prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if(skins.Length!=1||skins[0].sharedMesh!=mesh)continue;
            var native=skins[0];var bones=native.bones;var actual=original.bones;
            if(bones.Length!=actual.Length||bones.Length==0||bones.Length>128)continue;
            bool same=true;for(int i=0;i<bones.Length;i++)same&=bones[i]!=null&&actual[i]!=null&&bones[i].name==actual[i].name;
            if(!same)continue;
            var nodes=prefab.GetComponentsInChildren<Transform>(true);
            if(nodes.Length>256||nodes.Count(t=>t.name=="left_prop_point")!=1||nodes.Count(t=>t.name=="right_prop_point")!=1)continue;
            // Validate the original serialized pose in WORLD metres. Mittens
            // uses centimetre mesh units and a0.01 renderer; a raw matrix-entry
            // threshold would incorrectly reject its qualified rest graph.
            var bind=mesh.bindposes;var bounds=mesh.bounds;float error=0;
            if(bind.Length!=bones.Length)continue;
            var toWorld=native.transform.localToWorldMatrix;
            for(int b=0;b<bones.Length;b++){
                var skin=native.transform.worldToLocalMatrix*bones[b].localToWorldMatrix*bind[b];
                for(int corner=0;corner<8;corner++){
                    var sign=new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1);
                    var p=bounds.center+Vector3.Scale(bounds.extents,sign);
                    error=Mathf.Max(error,toWorld.MultiplyVector(skin.MultiplyPoint3x4(p)-p).magnitude);
                }
            }
            if(!float.IsFinite(error)||error>1e-5f)continue;
            _p5NeutralHandTemplates[key]=prefab;_p5NeutralHandTemplatePaths[key]=path;asset=path;return prefab;
        }
        return null;
    }
    private P5NeutralHandSource CreateP5NeutralHandSource(SkinnedMeshRenderer original)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        GameObject root=null;
        try{
            var prefab=FindP5NeutralHandTemplate(original,out var asset);
            if(prefab==null)throw new InvalidOperationException("Mesh-identical immutable native hand prefab unavailable");
            root=new GameObject("TLDVR-NeutralHandSource-"+original.sharedMesh.name){hideFlags=HideFlags.HideAndDontSave};
            var map=new Dictionary<int,Transform>();
            Transform Copy(Transform source,Transform parent){
                if(map.Count>=256)throw new InvalidOperationException("Native hand graph outside bounded source");
                var go=new GameObject(source.name){hideFlags=HideFlags.HideAndDontSave,layer=MotionHandsLayer};
                var t=go.transform;t.SetParent(parent,false);t.localPosition=source.localPosition;t.localRotation=source.localRotation;t.localScale=source.localScale;
                map.Add(source.GetInstanceID(),t);
                for(int i=0;i<source.childCount;i++)Copy(source.GetChild(i),t);
                return t;
            }
            Copy(prefab.transform,root.transform);
            var native=prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)[0];
            var proxy=map[native.transform.GetInstanceID()].gameObject.AddComponent<SkinnedMeshRenderer>();
            proxy.sharedMesh=original.sharedMesh;
            proxy.bones=new Il2CppReferenceArray<Transform>(native.bones.Select(t=>map[t.GetInstanceID()]).ToArray());
            proxy.rootBone=map[native.rootBone.GetInstanceID()];proxy.sharedMaterials=original.sharedMaterials;
            proxy.shadowCastingMode=original.shadowCastingMode;proxy.receiveShadows=original.receiveShadows;
            proxy.enabled=false;proxy.updateWhenOffscreen=false;
            var result=new P5NeutralHandSource{Root=root,Renderer=proxy,Original=original,Asset=asset,
                Left=map.Values.Single(t=>t.name=="left_prop_point"),Right=map.Values.Single(t=>t.name=="right_prop_point")};
            _p5NeutralHandSources.Add(proxy.GetInstanceID(),result);
            LoggerInstance.Msg($"P5-HAND-NEUTRAL created mesh={original.sharedMesh.name} nodes={map.Count} asset={asset} originalBoneWrites=False calibrationUnchanged=True");
            if (trialEnabled)
            {
                double elapsed = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - started)
                    / System.Diagnostics.Stopwatch.Frequency;
                LoggerInstance.Msg($"FB155 hand rebuild mesh={original.sharedMesh.name} neutralMs={elapsed:F2}");
            }
            return result;
        }catch(Exception e){
            if(root!=null)UnityEngine.Object.Destroy(root);
            if(original?.sharedMesh!=null&&_p5NeutralHandSourceWarnings.Add(original.sharedMesh.GetInstanceID()))
                LoggerInstance.Warning($"P5-HAND-NEUTRAL existing source retained: {e.GetType().Name}:{e.Message}");
            return null;
        }
    }
    private P5NeutralHandSource P5NeutralSource(Renderer renderer)
        =>renderer!=null&&_p5NeutralHandSources.TryGetValue(renderer.GetInstanceID(),out var source)?source:null;
    private void ReleaseP5NeutralHandSources(bool all=false)
    {
        foreach(var pair in _p5NeutralHandSources.ToArray()){
            var source=pair.Value;
            if(!all&&source.Root!=null&&source.Renderer!=null&&(_motionHandVisuals.Any(v=>v.SkinSource?.Source==source.Renderer)||TrialParkedOwnsSource(source.Renderer)))continue;
            if(source.Root!=null)UnityEngine.Object.Destroy(source.Root);
            _p5NeutralHandSources.Remove(pair.Key);
        }
    }
}
