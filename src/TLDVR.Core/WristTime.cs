using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One independent display per HUD. The shared widget is reparented
    // by the native Map, Actions and radial screens and must stay there.
    private GameObject wristTimeRoot;
    private UIPanel wristTimePanel;
    private TimeWidget wristDial;
    private float nextDialTick;
    private bool wristTimeFault;
    private float nextWristTimeTry;

    private void ClearWristTime()
    {
        try {
            if(wristTimeRoot){
                wristTimeRoot.SetActive(false);
                UnityEngine.Object.Destroy(wristTimeRoot);
            }
        }catch{}
        ReleaseCuffDraw();
        cuffClock=null;cuffFailed=false;
        wristTimeRoot=null;
        wristTimePanel=null;
        wristDial=null;
        nextDialTick=0;
        wristTimeFault=false;
        nextWristTimeTry=0;
    }

    private void ShowWristTime(bool show)
    {
        if(wristTimeFault)return;
        try {
            if(!show){
                if(wristTimeRoot && wristTimeRoot.activeSelf)wristTimeRoot.SetActive(false);
                return;
            }
            if(!wristTimeRoot){
                if(Time.unscaledTime<nextWristTimeTry)return;
                nextWristTimeTry=Time.unscaledTime+1f;
                var manager=InterfaceManager.GetInstance();
                if(!manager || !manager.m_TimeWidgetPrefab)return;
                MakeWristTime(manager.m_TimeWidgetPrefab);
            }
            if(!wristTimeRoot.activeSelf || Time.unscaledTime>=nextDialTick){
                // TimeWidget expects an upright NGUI plane. Its native
                // world axes otherwise tilt the sun and change the fill
                // fraction as the player turns their hand.
                var t=wristTimeRoot.transform;
                var scale=t.localScale;
                try{
                    t.localScale=Vector3.one;
                    t.rotation=Quaternion.identity;
                    if(!wristDial.m_Initialized)wristDial.Start();
                    wristDial.Update();
                }finally{
                    t.localRotation=Quaternion.identity;
                    t.localScale=scale;
                }
                nextDialTick=Time.unscaledTime+.20f;
            }
            if(wristTimePanel.alpha!=_wristOpacity)wristTimePanel.alpha=_wristOpacity;
            if(!wristTimeRoot.activeSelf)wristTimeRoot.SetActive(true);
        }catch(Exception e){
            ClearWristTime();
            wristTimeFault=true;
            LoggerInstance.Warning("Wrist time unavailable: "+e.Message);
        }
    }

    private void MakeWristTime(GameObject prefab)
    {
        var root=wristTimeRoot=new GameObject("TLDVR-Wrist-Time");
        root.SetActive(false);
        root.hideFlags=HideFlags.HideAndDontSave;
        root.layer=VrUiLayer;
        root.transform.SetParent(_p5NativeWristAnchor.transform,false);
        root.transform.localPosition=new Vector3(WristStatusLayout.ClockX,WristStatusLayout.ClockY,0f);
        var panel=wristTimePanel=root.AddComponent(Il2CppType.Of<UIPanel>()).TryCast<UIPanel>();
        panel.depth=1090;
        panel.clipping=UIDrawCall.Clipping.None;
        var face=UnityEngine.Object.Instantiate(prefab,root.transform,false);
        face.transform.localPosition=Vector3.zero;
        face.transform.localRotation=Quaternion.identity;
        face.transform.localScale=Vector3.one;
        SetLayerRecursively(face.transform,VrUiLayer);
        var time=wristDial=face.GetComponentInChildren<TimeWidget>(true);
        if(!time || !time.m_ArrowSprite || !time.m_MoonSprite || !time.m_SunSprite)
            throw new InvalidOperationException("missing native time markers");
        foreach(var b in face.GetComponentsInChildren<Behaviour>(true)){
            if(!b.TryCast<UIWidget>())b.enabled=false;
        }
        foreach(var collider in face.GetComponentsInChildren<Collider>(true))collider.enabled=false;
        // Centre on the dial origin. Moving celestial markers must never
        // change the size or move the clock as the day advances.
        // Keep the game's horizon, but give it a readable dark ground
        // against snow and pale gloves. Only this instance is styled.
        float radius=0;
        foreach(var w in face.GetComponentsInChildren<UIWidget>(true)){
            w.RemoveFromPanel();
            w.leftAnchor.target=w.rightAnchor.target=w.topAnchor.target=w.bottomAnchor.target=null;
            w.panel=panel;
            panel.AddWidget(w);
            if(w.TryCast<UISprite>() is not {} sprite || !sprite)continue;
            if(sprite.spriteName=="bg_texture1"){
                sprite.width=114;
                sprite.height=114;
                sprite.transform.localPosition=Vector3.zero;
                sprite.color=new Color(.025f,.033f,.042f,.84f);
            }
            if(sprite.spriteName=="ico_ToD_horizon")sprite.color=Color.white;
            foreach(var corner in w.worldCorners){
                var p=face.transform.InverseTransformPoint(corner);
                radius=Mathf.Max(radius,Mathf.Max(Mathf.Abs(p.x),Mathf.Abs(p.y)));
            }
        }
        if(!float.IsFinite(radius) || radius<=0)throw new InvalidOperationException("empty time dial");
        root.transform.localScale=Vector3.one*(WristStatusLayout.ClockBox/(2*radius));
        var atlas=time.m_SunSprite.atlas;
        if(atlas && atlas.GetSprite("whiteSquare")!=null){
            var horizon=new GameObject("Wrist horizon"){layer=VrUiLayer};
            horizon.transform.SetParent(face.transform,false);
            var line=horizon.AddComponent<UISprite>();
            line.atlas=atlas;line.spriteName="whiteSquare";
            line.pivot=UIWidget.Pivot.Center;
            line.width=88;line.height=4;line.depth=time.m_SunSprite.depth-1;
            line.color=new Color(.94f,.95f,.95f,.82f);
            line.panel=panel;
            panel.AddWidget(line);
        }
        face.SetActive(true);
        cuffClock=face.GetComponentsInChildren<UIWidget>(true).ToArray();
    }
}
