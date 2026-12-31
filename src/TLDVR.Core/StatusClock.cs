using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Panel_Actions borrows a shared widget. Style it only while
    // owned by that panel. Other screens can immediately reuse the same clock.
    private Transform clockObject,clockParent;
    private Vector3 clockPosition,clockScale,shownPosition,shownScale;
    private UISprite statusGround;
    private Color statusOriginal, statusShown;
    private void ShadeStatusTime(GameObject go)
    {
        try {
            foreach(var s in go.GetComponentsInChildren<UISprite>(true)){
                if(!s || s.spriteName!="bg_texture1")continue;
                statusGround=s;
                statusOriginal=s.color;
                s.color=new Color(.025f,.033f,.042f,.84f);
                statusShown=s.color;
                break;
            }
        }catch{}
    }
    private bool statusOnly;
    private float clockCheckAt;
    private void RestoreStatusClock()
    {
        try {
            if(clockObject){
                if(clockObject.localScale==shownScale)clockObject.localScale=clockScale;
                if(clockObject.parent==clockParent && clockObject.localPosition==shownPosition)
                    clockObject.localPosition=clockPosition;
            }
        }catch{}
        try {
            if(statusGround && statusGround.color==statusShown)statusGround.color=statusOriginal;
        }catch{}
        statusGround=null;
        statusOnly=false;
        clockObject=clockParent=null;
    }

    private void PresentStatusClock(bool menu)
    {
        try {
            if((!menu && !viewOnly) || !_desktopUiCamera){
                if(statusOnly || clockObject)RestoreStatusClock();
                return;
            }
            if(Time.unscaledTime<clockCheckAt)return;
            clockCheckAt=Time.unscaledTime+.05f;
            // Both native InitializeAndActivateTimeWidget overloads reparent the
            // shared object preserving its world pose. Only level the outer
            // frame, never the rotating sun, moon or the wrist copy.
            var widget=InterfaceManager.m_TimeWidget;
            if(widget && widget.activeInHierarchy && widget.transform.parent && widget.GetComponentInParent<UIPanel>()){
                var root=widget.transform;
                if(Quaternion.Angle(root.localRotation,Quaternion.identity)>.05f)
                    root.localRotation=Quaternion.identity;
            }
            var panel=InterfaceManager.GetPanel<Panel_Actions>();
            if(!panel || !panel.IsEnabled() || !panel.m_TimeWidgetPos || !panel.m_TimeWidgetPos.activeInHierarchy){
                RestoreStatusClock();return;
            }
            var go=InterfaceManager.m_TimeWidget;
            if(!go || !go.activeInHierarchy || !go.transform.IsChildOf(panel.transform)){
                RestoreStatusClock();return;
            }
            var item=go.transform;
            if(item!=clockObject || item.parent!=clockParent){
                RestoreStatusClock();
                clockObject=item;clockParent=item.parent;
                clockPosition=item.localPosition;clockScale=item.localScale;
                var point=_desktopUiCamera.WorldToViewportPoint(item.position);
                point.x=.5f;point.y=.73f;
                shownPosition=clockParent.InverseTransformPoint(_desktopUiCamera.ViewportToWorldPoint(point));
                shownScale=clockScale*2.65f;
                ShadeStatusTime(go);
            }
            statusOnly=true;
            if(item.localScale!=shownScale)item.localScale=shownScale;
            if(item.localPosition!=shownPosition)item.localPosition=shownPosition;
        }catch{RestoreStatusClock();}
    }
}
