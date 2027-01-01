using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // A real Survival spawn has two different clocks. At the quote TLD has
    // not rolled the starting gear yet. Accepting the invitation acknowledges
    // that quote once. Retain the existing stereo cover across the handoff.
    private bool guideAccepted,guideContinue,guidePlanned;
    private float guideScale,guideHeartbeat,guideAcceptedAt;
    private int guideInventoryFrame;
    private void AcceptTrailGuide(float now){
        guideAccepted=guideContinue=true;
        // A deflected tutorial stick must return to neutral before walking
        // or turning. Native input can be polled even at a time scale of 0.
        _p5WalkArmedGeneration=_p5LookArmedGeneration=int.MinValue;
        guideAcceptedAt=guideHeartbeat=now;
        guideInventoryFrame=-1;
        guideSlot=SaveGameSystem.GetCurrentSaveName();
        // Keep the NGUI surface in the same capture camera when the original
        // loading panel deactivates. Never keep the panel itself enabled.
        guideRoot.transform.SetParent(guideOwner.transform.parent,true);
        guideIndex.gameObject.SetActive(false);
        guidePages.Plan(false,false,false);
        LoggerInstance.Msg("Survival invitation accepted on native quote");
    }

    private void ReleaseGuideClock(){
        float scale=guideScale;
        guideScale=0;
        if(scale>0 && GameManager.m_GlobalTimeScale==0)
            GameManager.m_GlobalTimeScale=scale;
    }

    private void CheckGuideClock(){
        if(!guideAccepted)return;
        float now=Time.realtimeSinceStartup;
        if(!_sessionStarted || !guideRoot || !_xrWorldCamera || !_menuQuad ||
           now-guideHeartbeat>3f || now-guideAcceptedAt>300f ||
           (guidePlanned && guideClosing<0 && (GameManager.m_IsPaused || GameManager.m_GlobalTimeScale!=0))){
            LoggerInstance.Warning($"Survival guide released on interruption, session={_sessionStarted}, capture={guideRoot && _menuQuad && _xrWorldCamera}, paused={GameManager.m_IsPaused}, global={GameManager.m_GlobalTimeScale}, scale={Time.timeScale}, age={now-guideHeartbeat}");
            EndP5LoadingPresentation();
        }
    }

    private void EndPractice(){
        if(guideAccepted)EndP5LoadingPresentation();
        EndFind();
    }

    private bool StartGearReady(float now,Transform view){
        if(guidePlanned)return true;
        if(guideInventoryFrame<0){
            guideInventoryFrame=Time.frameCount;
            guideAcceptedAt=now;
            var yaw=Quaternion.Euler(0,view.eulerAngles.y,0);
            _menuQuad.transform.SetPositionAndRotation(view.position+yaw*Vector3.forward*1.6f,yaw);
            if(groundMist)groundMist.SetVector("_Origin",view.position-Vector3.up*1.52f);
        }
        // Give the native PlayerManager.Update its normal first tick even if
        // this scene's Panel_Loading closed late. Never create or move gear.
        if(SaveGameSystem.GetCurrentSaveName()!=guideSlot || now-guideAcceptedAt>8f){
            EndP5LoadingPresentation();
            return false;
        }
        if(GameManager.m_IsPaused || Time.timeScale<=0 || Time.frameCount<=guideInventoryFrame)return false;
        var inv=GameManager.GetInventoryComponent();
        if((!inv || inv.m_Items==null || inv.m_Items.Count==0) && now-guideAcceptedAt<1.5f)return false;
        ReadTrailInventory();
        guideIndex.gameObject.SetActive(true);
        guideIndex.text=guidePages.Index+"  /  "+guidePages.Length;
        // Survival and its hazards must not advance behind the opaque guide.
        // Release this lease on every exit including lost camera or scene.
        // UpdateNotPaused reconciles Unity's time scale against the
        // game setting. Do not compete with it by editing Time.timeScale.
        guideScale=GameManager.m_GlobalTimeScale;
        if(!float.IsFinite(guideScale) || guideScale<=0){
            guideScale=0;EndP5LoadingPresentation();return false;
        }
        GameManager.m_GlobalTimeScale=0;
        guidePlanned=true;
        guideChange=now;
        rehearsal=default;
        return true;
    }

    private void FadeFromGuide(float elapsed){
        float a=Mathf.SmoothStep(1,0,elapsed*4);
        guideHeading.alpha=guideIndex.alpha=guideBody.alpha=a;
        guideSign.alpha=Mathf.Min(a,guideSign.alpha);
        guideMotion.alpha=Mathf.Min(a,guideMotion.alpha);
        guideKey.alpha=Mathf.Min(a,guideKey.alpha);
        guideDisc.alpha=Mathf.Min(a,guideDisc.alpha);
        foreach(var k in keyImages)if(k)k.alpha=Mathf.Min(k.alpha,a);
        foreach(var k in figure)if(k)k.alpha=Mathf.Min(k.alpha,a);
        foreach(var k in spokes)if(k)k.alpha=Mathf.Min(k.alpha,a);
        foreach(var k in guideFallback)if(k)k.alpha=Mathf.Min(k.alpha,a);
        if(elapsed<.26f)return;
        _menuQuad.SetActive(false);
        if(groundMist)groundMist.SetVector("_Surface",new Vector4(0,Mathf.SmoothStep(1,0,(elapsed-.26f)*5),0,0));
        if(elapsed<.47f)return;
        ReleaseGuideClock();
        var material=_p5LoadingBackdropMaterial;
        _p5LoadingBackdrop.GetComponent<MeshRenderer>().sharedMaterial=material;
        material.color=new Color(0,0,0,Mathf.SmoothStep(1,0,(elapsed-.47f)*1.8f));
        if(elapsed<1.05f)return;
        bool startFind=SaveGameSystem.GetCurrentSaveName()==guideSlot;
        EndP5LoadingPresentation();
        if(startFind)BeginFirstFind();
        LoggerInstance.Msg($"Survival guide finished, field hints={startFind} scale={Time.timeScale}");
    }
}