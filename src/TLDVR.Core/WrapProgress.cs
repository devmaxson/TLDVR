using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // This is the display-only copy used by the spatial HUD. The inactive
    // native slider and all its callbacks stay untouched until actual use.
    // Leave the final sector for the actual first aid timer. Only the
    // display changes. An interrupted or unrelated action starts at zero.
    private const float WrapShare=.84f;
    private IntPtr windingTreatment;
    private P5NativeHudPiece winding;
    private UISprite windingFill;
    private bool windingFault;
    private void EndWinding(){
        var view=winding;
        winding=null;windingFill=null;windingFault=false;
        if(view?.Root){
            view.Root.SetActive(false);
            UnityEngine.Object.Destroy(view.Root);
        }
    }

    private void ShowWinding(){
        if(windingFault)return;
        try{
            var panel=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
            if(!panel || panel.IsEnabled() || !_xrWorldCamera || _menuWasOpen || !_sessionFocused){
                EndWinding();return;
            }
            if(!windingFill || winding?.Root==null || !winding.Source){
                EndWinding();
                var slider=panel.m_Slider;
                if(!slider || !slider.foregroundWidget)return;
                winding=BindP5NativePiece("Bandage turns",slider.transform,Vector2.zero,HeldFoodProgressWidth);
                if(winding==null){windingFault=true;return;}
                for(int i=0;i<winding.Widgets.Length;i++){
                    var widget=winding.Widgets[i];
                    if(winding.SourceWidgets[i]==slider.foregroundWidget)windingFill=widget.TryCast<UISprite>();
                    var label=widget.TryCast<UILabel>();
                    if(label)label.text=Localization.Get("GAMEPLAY_ApplyingBandage");
                    widget.enabled=true;
                    widget.alpha=1;
                    widget.gameObject.SetActive(true);
                }
                if(!windingFill)throw new InvalidOperationException("Missing bandage fill");
                LoggerInstance.Msg("Bandage wrap display "+windingFill.spriteName);
                winding.Root.SetActive(true);
            }
            var head=_xrWorldCamera.transform;
            float scale=HeldFoodProgressWidth/winding.Width;
            windingFill.fillAmount=WrapShare*wrap.Progress;
            winding.Transform.localScale=Vector3.one*scale;
            winding.Transform.SetPositionAndRotation(HeldFoodProgressPoint(head)-head.rotation*(winding.BoundsCentre*scale),head.rotation);
        }catch(Exception e){
            EndWinding();windingFault=true;
            LoggerInstance.Warning("Bandage display skipped: "+e.Message);
        }
    }
}