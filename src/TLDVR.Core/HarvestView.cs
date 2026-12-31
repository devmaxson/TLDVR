using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Panel_BodyHarvest temporarily owns the native tool while comparing
    // alternatives. Keep only the visible blade, driven by its tracked grip.
    private sealed class HarvestView
    {
        internal GameObject Blade;
        internal Vector3 World,Weapon;
        internal Quaternion Head,Fist;
        internal int Generation;
        internal bool Anchored;
        internal Panel_BodyHarvest Panel;
        internal KnifeContact Contact;
        internal float Closed=-1;
#if !STORY
        internal Vector3 First,Middle,Last,Grip,Scale;
        internal Quaternion Turn;
        internal bool Original,Resolved;
        internal GearItem Selected;
        internal HarvestMotion Motion;
        internal DressingStroke Stroke;
        internal HideResponse Hide;
        internal Vector3 Resistance,PreviousMiddle;
        internal bool HasLast;
        internal int Cuts,Goal;
        internal float Speed;
        internal bool Paused,Fault;
#endif
    }
    private HarvestView cutView;
#if !STORY
    private void InstallGroundHarvest()
    {
        try {
            var init=HarmonyLib.AccessTools.Method(typeof(Panel_BodyHarvest),nameof(Panel_BodyHarvest.InitializeTimelineData),Type.EmptyTypes);
            if(init==null)throw new MissingMethodException(nameof(Panel_BodyHarvest.InitializeTimelineData));
            _harmony.Patch(init,prefix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(GroundHarvest)));
            var step=HarmonyLib.AccessTools.Method(typeof(Panel_BodyHarvest),nameof(Panel_BodyHarvest.UpdateHarvest),Type.EmptyTypes);
            if(step!=null)_harmony.Patch(step,prefix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(DrawHarvest)));
        } catch(Exception e){LoggerInstance.Warning("Ground harvest unavailable: "+e.Message);}
    }
    // TLD already supports harvesting with no hand-held timeline when
    // headroom is limited. Keep the actual carcass in that path for VR.
    private static bool GroundHarvest(Panel_BodyHarvest __instance)
    {
        try {
            var c=Instance;
            if(c==null || !c.handTrial || c.viewOnly || !c._sessionStarted || !c._sessionFocused ||
               __instance.m_BodyHarvestTimelineData!=null)return true;
            if(c.cutView==null)c.PrepareDirectHarvest(__instance);
            if(c.cutView?.Panel!=__instance || c.cutView.Contact==null ||
                !__instance.IsCurrent(c.cutView.Contact.Carcass))return true;
            c.LoggerInstance.Msg("P5-KNIFE-CUT ground model");
            return false;
        }catch{return true;}
    }
#endif

    // Only the native time-lapse vignette is a full-screen desktop asset.
    // Keep the timer and its controls alive while work is in progress.
    private UISprite harvestVignette;
    private bool hadHarvestVignette;
    private void RestoreHarvestEdges()
    {
        try{if(harvestVignette)harvestVignette.enabled=hadHarvestVignette;}
        catch{ /* scene unloaded */ }
        harvestVignette=null;
    }
    private bool HarvestInProgress()
    {
#if !STORY
        if(cutView!=null && handTrial && !viewOnly){
            try{
                if(cutView.Panel && cutView.Panel.IsEnabled() && cutView.Panel.IsHarvestingOrQuartering()){
                    var hud=_p5SpatialNativeHud;
                    var popup=hud!=null?hud.m_AccelTimePopup:null;
                    var source=popup!=null && popup.IsActive()?popup.m_Vignette:null;
                    if(harvestVignette && harvestVignette.gameObject!=source)RestoreHarvestEdges();
                    if(source && !harvestVignette){
                        var graphic=source.GetComponent<UISprite>();
                        if(graphic && graphic.spriteName=="vignetteFullscreen"){
                            harvestVignette=graphic;
                            hadHarvestVignette=graphic.enabled;
                        }
                    }
                    if(harvestVignette && harvestVignette.enabled)harvestVignette.enabled=false;
                    return true;
                }
            }catch{ /* no effect on work, tool or menu input */ }
        }
#endif
        if(harvestVignette!=null)RestoreHarvestEdges();
        return false;
    }

    private void ReleaseCutView()
    {
        RestoreHarvestEdges();
#if !STORY
        cutView?.Hide?.Close();
        try{EndDraw(cutView);}catch{ /* world unloaded */ }
#endif
        if(cutView?.Blade)FreePackObject(cutView.Blade);
        cutView=null;
    }

#if !STORY
    // Reuse the game's live slider, icon and cancel action. There is no
    // second timer. Keep the display on the same axis as the selection.
    private bool TryShowHarvestClock()
    {
        if(cutView==null || !handTrial || viewOnly || !cutView.Panel || !_menuQuad ||
           !cutView.Panel.IsEnabled() || !cutView.Panel.IsHarvestingOrQuartering() ||
           !_sessionFocused || Time.timeScale<=0f)return false;
        var timer=_p5SpatialNativeHud?.m_AccelTimePopup;
        if(timer==null || !timer.m_Active || timer.m_Slider==null ||
           !timer.m_Slider.gameObject.activeInHierarchy ||
           timer.m_activeAccelerator?.TryCast<Panel_BodyHarvest>()!=cutView.Panel)return false;
        foreach(var state in _vrMenuPanels){
            if(state.IsOpen && state.Panel && state.Panel.name!="Panel_BodyHarvest" &&
                state.Panel.name!="Panel_GenericProgressBar")return false;
        }
        var source=timer.m_Slider.transform;
        if(iceProgress==null || !iceProgress.Root || iceProgress.Source!=source){
            ReleaseIceDisplay();
            var head=_xrWorldCamera.transform;
            icePoint=head.position+_menuQuad.transform.rotation*new Vector3(0,.01f,.8f);
            iceProgress=BindP5NativePiece("Harvest progress",source,Vector2.zero,.18f);
            if(iceProgress==null)return false;
        }
        ShowIceDisplay();
        return IceOwnsDisplay;
    }
#endif

    private void PrepareCutView(KnifeContact contact,Transform anchor,Panel_BodyHarvest panel)
    {
        ReleaseCutView();
        if(!panel || !handTrial)return;
        try{
            cutView=new HarvestView{World=_p0LateWorldBasePosition,Head=_p0LateWorldBaseRotation,
                Weapon=_p0LateWeaponBasePosition,Fist=_p0LateWeaponBaseRotation,
                Anchored=_p0LateWorldBaseFrame>=Time.frameCount-1 && _p0LateWeaponBaseFrame>=Time.frameCount-1,
                Generation=_p5InteractionFocusGeneration,Panel=panel,Contact=contact};
            if(!contact.Gear)return;
            var edge=_knifeBlades[contact.Hand.Right?1:0];
#if !STORY
            cutView.First=edge.First;cutView.Middle=edge.Middle;cutView.Last=edge.Point;
#endif
            var mesh=edge.Mesh;
            if(!mesh)return;
            var filter=mesh.GetComponent<MeshFilter>();
            var source=mesh.GetComponent<MeshRenderer>();
            if(!filter || !filter.sharedMesh || !source)return;
            var proxy=cutView.Blade=new GameObject("TLDVR-HarvestTool"){layer=MotionHandsLayer};
            proxy.SetActive(false);
            proxy.transform.SetPositionAndRotation(mesh.position,mesh.rotation);
            proxy.transform.localScale=mesh.lossyScale;
            proxy.transform.SetParent(anchor,true);
#if !STORY
            cutView.Grip=proxy.transform.localPosition;cutView.Turn=proxy.transform.localRotation;
            cutView.Scale=proxy.transform.localScale;cutView.Original=true;
            cutView.Selected=contact.Gear;cutView.Resolved=true;
#endif
            proxy.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
            var renderer=proxy.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=source.sharedMaterials;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }catch{ReleaseCutView();}
    }

    private void HarvestBase(Camera output,ref Vector3 position,ref Quaternion rotation)
    {
        var view=cutView;
        if(view==null)return;
        try{
            if(!view.Panel || !_sessionFocused || _p5LoadingPresentationActive || _titleActive ||
               _p5InteractionFocusGeneration!=view.Generation || HasEncounterControl){
                ReleaseCutView();return;
            }
            bool open=view.Panel.IsEnabled();
#if !STORY
            if(open && !view.Fault && view.Contact!=null && view.Panel.IsHarvesting()){
                SelectHarvestTool(view,view.Panel.GetSelectedTool());
                if(view.Blade)view.Blade.layer=0;
            }
#endif
            if(view.Blade){
                bool visible=open && view.Contact!=null &&
                    (view.Contact.Hand.Right?_rightControllerTracked:_leftControllerTracked);
                if(visible!=view.Blade.activeSelf)view.Blade.SetActive(visible);
            }
            if(!open && view.Closed<0){
                view.Closed=Time.unscaledTime;
#if !STORY
                view.Hide?.Close();
#endif
            }
            if(!open && Time.unscaledTime-view.Closed>.34f){ReleaseCutView();return;}
            if(!view.Anchored)return;
            // Keep the VR origin stable during the native auto-crouch.
            // Tracked head translation and rotation are applied afterwards.
            if(output==_xrWorldCamera){position=view.World;rotation=view.Head;}
            if(output==_xrWeaponCamera){position=view.Weapon;rotation=view.Fist;}
        }catch{ReleaseCutView();}
    }
}