using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5NativeHandMetric
    {
        public float Left,Right;
        public string Asset;
    }
    private readonly Dictionary<(int Mesh,bool Female),P5NativeHandMetric> _p5NativeHandMetrics=new();
    private readonly HashSet<int> _p5NativeHandMetricWarnings=new();
    private bool TryP5NativeHandMetric(Renderer renderer,bool right,out float scale,out string asset)
    {
        scale=0;asset=null;var source=P5NeutralSource(renderer);var raw=source?.Renderer?.sharedMesh;
        if(raw==null)return false;
        try{
            var assetFemale=source.Asset.EndsWith("_F.prefab",StringComparison.OrdinalIgnoreCase);
            if(!assetFemale&&!source.Asset.EndsWith("_M.prefab",StringComparison.OrdinalIgnoreCase))return false;
            // Several original garments use the SAME male-prefab hand rig on
            // both survivors. Keep the actor's established bare-hand metric;
            // the garment's asset suffix is not the current survivor identity.
            var actor=Il2Cpp.GameManager.GetPlayerManagerComponent();
#if WINTERMUTE
            bool female=actor!=null?TLDVR.Core.WintermutePlayer.CurrentVoice==Il2Cpp.VoicePersona.Female:assetFemale;
#else
            bool female=actor!=null?Il2Cpp.PlayerManager.m_VoicePersona==Il2Cpp.VoicePersona.Female:assetFemale;
#endif
            var key=(raw.GetInstanceID(),female);
            if(!_p5NativeHandMetrics.TryGetValue(key,out var metric)){
                // Native clothing shares the original hand rig. Cuff/padding
                // extents must not shrink its bones (WorkGloves was~0.64 Bare).
                var suffix=female?"fph_barehands_f.prefab":"fph_barehands_m.prefab";
                if(_p5NeutralHandBundle==null||_p5NeutralHandAssetNames==null)return false;
                var path=_p5NeutralHandAssetNames.SingleOrDefault(p=>p.EndsWith("/"+suffix,StringComparison.OrdinalIgnoreCase));
                if(path==null)return false;
                var prefab=_p5NeutralHandBundle.LoadAsset(path,Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
                if(prefab==null||prefab.scene.IsValid())return false;
                var renderers=prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if(renderers.Length!=1)return false;
                // Reuse the qualified immutable mesh/palette/prop/bind-rest
                // validation; never bake or pose an original prefab component.
                var validated=FindP5NeutralHandTemplate(renderers[0],out var validatedPath);
                if(validated!=prefab)return false;
                var canonical=prefab.GetComponentsInChildren<Transform>(true);
                var actual=source.Root.GetComponentsInChildren<Transform>(true);
                if(canonical.Length>256||actual.Length>257)return false;
                Transform Node(string name)=>canonical.SingleOrDefault(t=>t.name==name);
                foreach(var name in new[]{"LeftWristJoint","LeftPalm","left_prop_point","RightWristJoint","RightPalm","right_prop_point"}){
                    var a=actual.SingleOrDefault(t=>t.name==name);var b=Node(name);
                    if(a==null||b==null||(a.position-b.position).sqrMagnitude>1e-10f
                        ||(a.right-b.right).sqrMagnitude>1e-10f||(a.up-b.up).sqrMagnitude>1e-10f)return false;
                }
                var skin=renderers[0];var mesh=skin.sharedMesh;
                if(mesh==null||mesh.vertexCount<32||mesh.vertexCount>20000||mesh.vertexCount%2!=0
                    ||!mesh.HasVertexAttribute(VertexAttribute.Position)
                    ||mesh.GetVertexAttributeFormat(VertexAttribute.Position)!=VertexAttributeFormat.Float32
                    ||mesh.GetVertexAttributeDimension(VertexAttribute.Position)!=3)return false;
                int stream=mesh.GetVertexAttributeStream(VertexAttribute.Position),offset=mesh.GetVertexAttributeOffset(VertexAttribute.Position),stride=mesh.GetVertexBufferStride(stream);
                var bytes=ReadP5NativeSkinStream(mesh,stream);
                if(offset<0||offset+12>stride||bytes.Length<(long)stride*mesh.vertexCount)return false;
                var left=Node("LeftPalm");var rightPalm=Node("RightPalm");
                var lo=new[]{Vector3.positiveInfinity,Vector3.positiveInfinity};
                var hi=new[]{Vector3.negativeInfinity,Vector3.negativeInfinity};var count=new int[2];
                for(int v=0;v<mesh.vertexCount;v++){
                    var p=new Vector3(BitConverter.ToSingle(bytes,offset+v*stride),BitConverter.ToSingle(bytes,offset+v*stride+4),BitConverter.ToSingle(bytes,offset+v*stride+8));
                    var world=skin.transform.TransformPoint(p);
                    if(!float.IsFinite(world.x)||!float.IsFinite(world.y)||!float.IsFinite(world.z))return false;
                    int side=(world-rightPalm.position).sqrMagnitude<(world-left.position).sqrMagnitude?1:0;
                    lo[side]=Vector3.Min(lo[side],world);hi[side]=Vector3.Max(hi[side],world);count[side]++;
                }
                // The inspected Bare source has two complete equal hand islands.
                if(count.Any(n=>n!=mesh.vertexCount/2))return false;
                float Metric(int side){var size=hi[side]-lo[side];var longest=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
                    if(!float.IsFinite(longest)||longest<=.00001f)throw new InvalidOperationException("Native Bare hand metric unavailable");
                    return .20f/longest;}
                metric=new P5NativeHandMetric{Left=Metric(0),Right=Metric(1),Asset=validatedPath};
                _p5NativeHandMetrics.Add(key,metric);
                try{LoggerInstance.Msg($"P5-HAND-METRIC source={source.Asset} actorFemale={female} reference={metric.Asset} left={metric.Left:F7} right={metric.Right:F7} originalRigUnchanged=True");}catch{}
            }
            scale=right?metric.Right:metric.Left;asset=metric.Asset;return true;
        }catch(Exception e){
            if(_p5NativeHandMetricWarnings.Add(raw.GetInstanceID()))
                try{LoggerInstance.Warning($"P5-HAND-METRIC previous bounded frame retained: {e.GetType().Name}:{e.Message}");}catch{}
            return false;
        }
    }
}
