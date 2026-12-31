using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Only re-submit draw calls belonging to our private panels. Keep
    // the original NGUI draw intact as fallback and never patch the atlas.
    private CommandBuffer _encounterDraw;
    private Camera _encounterCamera;
    private readonly Dictionary<int,Material> _encounterInk = new();
    private readonly Dictionary<int,Material> foodMeterInk = new();
    private readonly HashSet<int> _encounterSeen = new();
    private bool _encounterOverlayFault;
    private HandRadialCompositor _noticeMask;
    private readonly List<(Renderer source, Material ink)> noticeBatch = new(16);
    private Transform _noticeRig;
    private object _noticeOutfit;
    private Renderer[] _noticeBody;

    private void PaintNotices()
    {
        if (noticeBatch.Count==0) return;
        _noticeMask ??= new HandRadialCompositor(null);
        foreach (var item in noticeBatch) _noticeMask.WriteNotice(_encounterDraw,item.source,false);
        foreach(var visual in _motionHandVisuals)
            DrawHandRadialMask(visual.PoseRenderer,_noticeMask,_encounterDraw);
        var rig=trialRig?.Root;
        if(rig!=_noticeRig || !ReferenceEquals(_noticeOutfit,trialDraftSelection)){
            _noticeRig=rig;
            _noticeOutfit=trialDraftSelection;
            _noticeBody=rig?rig.GetComponentsInChildren<Renderer>(true).ToArray():null;
        }
        if(rig && _noticeBody!=null)
            foreach(var r in _noticeBody)DrawHandRadialMask(r,_noticeMask,_encounterDraw);
        foreach (var item in noticeBatch) _encounterDraw.DrawRenderer(item.source,item.ink,0,0);
        foreach (var item in noticeBatch) _noticeMask.WriteNotice(_encounterDraw,item.source,true);
        noticeBatch.Clear();
    }

    private P5NativeHudPiece _weightNotice;
    private void BindWeightNotice(Transform pack,Il2Cpp.UILabel label)
    {
        // Isolate only the original inventory-status subtree. The sprite
        // may include decoration or inactive helpers as well as the text.
        // Never repeat a draw call from the shared HUD over the world.
        if(pack==null || !label.transform.IsChildOf(pack))return;
        try{
            var group=pack.GetComponentsInChildren<Il2Cpp.UIWidget>(true).ToArray();
            if(group.Length==0 || pack.GetComponent<Il2Cpp.UIWidget>()==null)return;
            _weightNotice=new P5NativeHudPiece{Name="Inspect load",Source=pack,SourceWidgets=group};
            BindP5NativeSourcePanel(_weightNotice);
            RestoreP5NativePiece(_weightNotice);
        }catch(Exception ex){
            ReleaseWeightNotice();
            LoggerInstance.Warning("Inspect weight kept in normal depth pass: "+ex.Message);
        }
    }

    private void ReleaseWeightNotice()
    {
        var old=_weightNotice;
        _weightNotice=null;
        if(old!=null)DestroyP5NativePiece(old);
    }

    private void RefreshEncounterOverlay()
    {
        if (_encounterOverlayFault) return;
        try
        {
            if (_encounterCamera!=_xrWorldCamera) ReleaseEncounterOverlay();
            if (_xrWorldCamera==null) return;
            bool notices=false;
            foreach(var text in _p5NoticeLabels)if(text.Root && text.Root.activeInHierarchy){notices=true;break;}
            bool damage=_damagePanel && _damagePanel.isActiveAndEnabled && _damageSlots.Exists(row=>row!=null);
            bool load=_weightNotice?.SourcePanel!=null && _weightNotice.Source!=null &&
                _weightNotice.Source.gameObject.activeInHierarchy;
            bool warnings=false;
            foreach(var w in worldWarnings)if(w?.Root!=null && w.Root.activeInHierarchy){warnings=true;break;}
            // The target point and its text already have a surface-aligned NGUI panel.
            // Avoid a second character stencil pass for every frame that has a target.
            var foodMeter = (_p5MouthHand!=null && !_p5MouthMedical) || HeldTinOnMealPanel() ? _p5NativeMouthProgressPiece :
                pendingTin is {Started:true,Research:false,OpeningFinished:false} ? iceProgress : null;
            bool showFoodMeter=foodMeter?.Root && foodMeter.Root.activeInHierarchy;
            if(!_struggleDisplayPlaced && !notices && !damage && !load && !warnings && !showFoodMeter){
                _encounterDraw?.Clear();
                return;
            }
            if (_encounterDraw==null)
            {
                _encounterDraw=new CommandBuffer { name="TLDVR encounter hints" };
                _encounterCamera=_xrWorldCamera;
                _encounterCamera.AddCommandBuffer(CameraEvent.AfterForwardAlpha,_encounterDraw);
            }
            _encounterDraw.Clear();
            _encounterSeen.Clear();
            // This command buffer runs after the transparent world fade. Keep
            // the player mask through both ramps and reproduce its black level.
            float fade=_blinkQuad && _blinkQuad.activeInHierarchy && _blinkMaterial
                ? Mathf.Clamp01(_blinkMaterial.color.a):0f;
            if(fade>=.999f)return;
            noticeBrightness=1f-fade;
            // An active NGUI root can contain only invisible widgets. Defer the
            // stereo stencil and avatar passes until there is ink to draw.
            noticeBatch.Clear();
            if(_struggleDisplayPlaced){
                DrawEncounterPanel(_struggleBarDisplay);
                DrawEncounterPanel(_struggleCaptionDisplay);
                DrawEncounterPanel(_encounterAction);
            }
            if(notices)foreach(var text in _p5NoticeLabels)
                if(text.Root && text.Root.activeInHierarchy)DrawPrivateHudWidget(text.Root,text.Label,true);
            
            if(warnings)foreach(var w in worldWarnings)DrawEncounterPanel(w);
            if(load)
                foreach(var widget in _weightNotice.SourceWidgets)
                    DrawPrivateHudWidget(_weightNotice.SourcePanel.gameObject,widget,true);
            if(damage)
                foreach(var row in _damageSlots)
                    if(row?.Widgets!=null)
                        foreach(var widget in row.Widgets)DrawPrivateHudWidget(_damagePanel.gameObject,widget,true);
            PaintNotices();
            // The held food and fingers can cover the centre in only one eye.
            // The notice material requires a stencil footprint. The meter
            // has its own materials and can draw over a hand in either eye.
            if(showFoodMeter){
                foreach(var widget in foodMeter.Widgets)
                    DrawPrivateHudWidget(foodMeter.Root,widget,true,true);
                foreach(var item in noticeBatch)_encounterDraw.DrawRenderer(item.source,item.ink,0,0);
                noticeBatch.Clear();
            }
        }
        catch (System.Exception ex)
        {
            _encounterOverlayFault=true;
            ReleaseEncounterOverlay();
            LoggerInstance.Warning("Encounter draw fallback. "+ex.Message);
        }
    }

    private void DrawEncounterPanel(P5NativeHudPiece piece)
    {
        if (piece?.Root==null || !piece.Root.activeInHierarchy) return;
        foreach (var widget in piece.Widgets)
            DrawPrivateHudWidget(piece.Root,widget,piece!=_struggleBarDisplay);
    }

    private float noticeBrightness=1f;
    private void DrawPrivateHudWidget(GameObject panel,Il2Cpp.UIWidget widget,bool font,bool food=false)
    {
            if (widget==null || !widget.isActiveAndEnabled || widget.alpha<=.0001f) return;
            var draw=widget.drawCall;
            if (draw==null || draw.manager==null) return;
            if(draw.manager.gameObject!=panel)return;
            var renderer=draw.mRenderer;
            if (renderer==null || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                || !_encounterSeen.Add(renderer.GetInstanceID())) return;
            var atlas=renderer.sharedMaterial?.mainTexture;
            if (atlas==null) return;
            var materials=food ? foodMeterInk : _encounterInk;
            if (!materials.TryGetValue(atlas.GetInstanceID(),out var ink))
            {
                var shader=Shader.Find("UI/Default");
                if (shader==null || !shader.isSupported) throw new System.InvalidOperationException("No UI shader");
                ink=new Material(shader) { hideFlags=HideFlags.HideAndDontSave, mainTexture=atlas };
                materials.Add(atlas.GetInstanceID(),ink);
                // Outside Canvas, Unity does not initialise the alpha-only
                // font sampler. Keep NGUI's vertex colours and outline.
                if (font && widget.TryCast<Il2Cpp.UILabel>()!=null)
                    ink.SetVector("_TextureSampleAdd",new Vector4(1f,1f,1f,0f));
                SetMaterialAlwaysOnTop(ink);
                if(food)ink.SetInt("_StencilComp",(int)CompareFunction.Always);
                else HandRadialCompositor.ExcludePlayer(ink);
            }
            var tint=new Color(noticeBrightness,noticeBrightness,noticeBrightness,1f);
        if(ink.color!=tint)ink.color=tint;
        noticeBatch.Add((renderer,ink));
    }

    private void ReleaseEncounterOverlay()
    {
        if (_encounterDraw==null) return;
        try
        {
            _encounterDraw.Clear();
            if (_encounterCamera!=null)
                _encounterCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha,_encounterDraw);
            _encounterDraw.Release();
        }
        catch (System.Exception ex) { LoggerInstance.Warning("Encounter draw cleanup. "+ex.Message); }
        _encounterCamera=null;
        _encounterDraw=null;
        foreach(var material in _encounterInk.Values) if(material!=null) UnityEngine.Object.Destroy(material);
        _noticeMask?.Dispose();
        _noticeMask=null;
        noticeBatch.Clear();
        _noticeBody=null;_noticeOutfit=null;_noticeRig=null;
        _encounterInk.Clear();
        foreach(var material in foodMeterInk.Values)if(material)UnityEngine.Object.Destroy(material);
        foodMeterInk.Clear();
        _encounterSeen.Clear();
    }
}
