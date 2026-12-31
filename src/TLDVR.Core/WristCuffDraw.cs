using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Private NGUI draw calls can fall behind the cuff when the forearm
    // crosses the chest. Draw them again only on the visible coat or the sheathed forearm knife.
    // The normal depth-tested pass stays in place. No atlas, hand, world or
    // clothing material is changed, and the normal HUD works without this pass.
    private Camera cuffCamera;
    private CommandBuffer cuffBuffer;
    private HandRadialCompositor cuffMask;
    private Transform cuffRig;
    private object cuffOutfit;
    private SkinnedMeshRenderer[] cuffSources;
    private UIWidget[] cuffClock;
    private bool cuffFailed;
    private readonly Dictionary<int,Material> cuffInk=new();
    private readonly List<(Renderer source, Material ink)> cuffBatch=new(12);
    private readonly HashSet<int> cuffSeen=new();

    private void ReleaseCuffDraw()
    {
        try{
            cuffBuffer?.Clear();
            if(cuffCamera && cuffBuffer!=null)cuffCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,cuffBuffer);
            cuffBuffer?.Release();
        }catch{}
        cuffCamera=null;
        cuffBuffer=null;
        try{cuffMask?.Dispose();}catch{}
        cuffMask=null;
        cuffRig=null;cuffOutfit=null;cuffSources=null;
        cuffBatch.Clear();cuffSeen.Clear();
        foreach(var material in cuffInk.Values)try{if(material)Object.Destroy(material);}catch{}
        cuffInk.Clear();
    }

    private void CollectCuffInk(UIPanel panel,UIWidget[] widgets)
    {
        if(!panel || !panel.isActiveAndEnabled || widgets==null)return;
        foreach(var w in widgets){
            if(!w || !w.isActiveAndEnabled || w.alpha<=.0001f)continue;
            var draw=w.drawCall;
            if(!draw || draw.manager!=panel)continue;
            var r=draw.mRenderer;
            if(!r || !r.enabled || !r.gameObject.activeInHierarchy || !cuffSeen.Add(r.GetInstanceID()))continue;
            var atlas=r.sharedMaterial?.mainTexture;
            if(!atlas)continue;
            if(!cuffInk.TryGetValue(atlas.GetInstanceID(),out var ink)){
                var shader=Shader.Find("UI/Default");
                if(!shader || !shader.isSupported)throw new InvalidOperationException("No wrist shader");
                ink=new Material(shader){hideFlags=HideFlags.HideAndDontSave,mainTexture=atlas};
                cuffInk.Add(atlas.GetInstanceID(),ink);
                SetMaterialAlwaysOnTop(ink);
                HandRadialCompositor.OnlyOnPlayer(ink);
            }
            cuffBatch.Add((r,ink));
        }
    }

    private void PaintWristOnCuff(bool visible)
    {
        if(cuffFailed)return;
        try{
            cuffBuffer?.Clear();
            bool sheath=wristKnife && wristKnife.activeInHierarchy && wristRenderers!=null;
            if(!visible || !_xrWorldCamera || (!trialFull && !sheath) || trialFault || !wristTimeRoot ||
                !wristTimeRoot.activeInHierarchy || _wristOpacity<.01f ||
                (_blinkQuad && _blinkQuad.activeInHierarchy && _blinkMaterial && _blinkMaterial.color.a>.01f))return;
            if(cuffCamera!=_xrWorldCamera)ReleaseCuffDraw();
            var rig=trialFull?trialRig?.Root:null;
            if(!rig && !sheath)return;
            if(cuffRig!=rig || !ReferenceEquals(cuffOutfit,trialDraftSelection)){
                cuffRig=rig;cuffOutfit=trialDraftSelection;
                cuffSources=rig ? trialRig.EncounterSleeves().ToArray() : Array.Empty<SkinnedMeshRenderer>();
            }
            if(!sheath && (cuffSources==null || cuffSources.Length==0))return;
            cuffBatch.Clear();cuffSeen.Clear();
            CollectCuffInk(wristTimePanel,cuffClock);
            foreach(var piece in _p5NativeWristPieces){
                if(piece.Name!="Sprint")CollectCuffInk(piece.DisplayPanel,piece.Widgets);
            }
            if(cuffBatch.Count==0)return;
            if(cuffBuffer==null){
                cuffMask=new HandRadialCompositor(null);
                cuffBuffer=new CommandBuffer{name="TLDVR wrist at sleeve"};
                cuffCamera=_xrWorldCamera;
                cuffCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha,cuffBuffer);
            }
            foreach(var item in cuffBatch)cuffMask.WriteNotice(cuffBuffer,item.source,false);
            if(rig && cuffSources!=null)foreach(var sleeve in cuffSources)DrawHandRadialMask(sleeve,cuffMask,cuffBuffer);
            if(sheath)foreach(var part in wristRenderers)DrawHandRadialMask(part,cuffMask,cuffBuffer);
            foreach(var item in cuffBatch)cuffBuffer.DrawRenderer(item.source,item.ink,0,0);
            foreach(var item in cuffBatch)cuffMask.WriteNotice(cuffBuffer,item.source,true);
        }catch(Exception ex){
            cuffFailed=true;ReleaseCuffDraw();
            LoggerInstance.Warning("Wrist fallback to native depth. "+ex.Message);
        }
    }
}
