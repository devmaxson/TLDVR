using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private P5HudText saveTimeLabel;
    private float saveTimeCheck;
    private string saveTimeText;

    private void ClearSaveTime()
    {
        if(saveTimeLabel?.Root)UnityEngine.Object.Destroy(saveTimeLabel.Root);
        saveTimeLabel=null;
        saveTimeText=null;
        saveTimeCheck=0;
    }

    private void ShowSaveTime()
    {
        if(!_menuQuad || !_menuQuad.activeInHierarchy || _titleActive ||
            !_sessionFocused || vrOpen || _p5LoadingPresentationActive || afterLife ||
            InterfaceManager.GetPanel<Panel_PauseMenu>()?.IsEnabled()!=true){
            if(saveTimeLabel?.Root && saveTimeLabel.Root.activeSelf)saveTimeLabel.Root.SetActive(false);
            saveTimeCheck=0;
            return;
        }
        if(Time.unscaledTime<saveTimeCheck)return;
        saveTimeCheck=Time.unscaledTime+1f;
        var name=SaveGameSystem.GetCurrentSaveName();
        if(string.IsNullOrEmpty(name) || SaveGameSlots.GetSaveSlotFromName(name)==null){
            ClearSaveTime();
            return;
        }
        var stamp=SaveGameSlots.GetTimestampForSlot(name);
        if(stamp.Year<2000){ClearSaveTime();return;}
        var prefix=Localization.Language=="German"?"Zuletzt gespeichert":"Last saved";
        var text=prefix+"  "+stamp.ToString("yyyy-MM-dd  HH:mm:ss");
        var pause=InterfaceManager.GetPanel<Panel_PauseMenu>();
        if(saveTimeLabel?.Root==null || saveTimeLabel.Root.transform.parent!=pause.transform){
            ClearSaveTime();
            var hud=InterfaceManager.GetPanel<Panel_HUD>();
            if(!hud || !hud.m_Label_Message || !_desktopUiCamera)return;
            saveTimeLabel=CreateP5HudText("TLDVR-Save-Time",560,52,25,hud.m_Label_Message);
            if(saveTimeLabel==null)return;
            var root=saveTimeLabel.Root;
            root.layer=pause.gameObject.layer;
            root.transform.SetParent(pause.transform,false);
            var panel=root.GetComponent<UIPanel>();
            var owner=pause.GetComponent<UIPanel>();
            panel.depth=(owner?owner.depth:0)+40;
        }
        var t=saveTimeLabel.Root.transform;
        var camera=_desktopUiCamera;
        var depth=camera.WorldToViewportPoint(pause.transform.position).z;
        Vector3 Local(float u,float v)=>pause.transform.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(u,v,depth)));
        var size=Local(1,1)-Local(0,0);
        t.localPosition=Local(.72f,.13f);
        t.localScale=new Vector3(size.x/1280f,size.y/720f,1);
        if(saveTimeText!=text){
            saveTimeText=text;
            saveTimeLabel.Label.text=text;
        }
        saveTimeLabel.Root.SetActive(true);
    }
}
