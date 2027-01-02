using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // A real Survival spawn has two different clocks. At the quote TLD has
    // not rolled the starting gear yet. Accepting the invitation acknowledges
    // that quote once. Retain the existing stereo cover across the handoff.
    private bool guideAccepted,guideContinue,guidePlanned;
    private float guideScale,guideHeartbeat,guideAcceptedAt,guideBeganAt;
    private int guideInventoryFrame;
    private void AcceptTrailGuide(float now){
        guideAccepted=guideContinue=true;
        // A deflected tutorial stick must return to neutral before walking
        // or turning. Native input can be polled even at a time scale of 0.
        _p5WalkArmedGeneration=_p5LookArmedGeneration=int.MinValue;
        guideBeganAt=guideAcceptedAt=guideHeartbeat=now;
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
           now-guideHeartbeat>3f || now-guideBeganAt>=TrailTraining.Limit ||
           (guidePlanned && guideClosing<0 && (GameManager.m_IsPaused || GameManager.m_GlobalTimeScale!=0))){
            LoggerInstance.Warning($"Survival guide released on interruption, session={_sessionStarted}, capture={guideRoot && _menuQuad && _xrWorldCamera}, paused={GameManager.m_IsPaused}, global={GameManager.m_GlobalTimeScale}, scale={Time.timeScale}, heartbeat={now-guideHeartbeat} elapsed={now-guideBeganAt}");
            EndP5LoadingPresentation();
        }
    }

    private void EndPractice(){
        if(guideAccepted)EndP5LoadingPresentation();
        EndFind();
    }

    private Vector3 guideLocalOrigin,guideOrigin;
    private Quaternion guideYaw;
    private bool guideHasBase;

    // TLD may lower the player onto terrain several frames after giving
    // starting gear. Follow the world base, never the tracked head motion.
    private void PlacePractice(Transform view,bool first){
        if(first){
            guideHasBase=false;
            guideYaw=Quaternion.Euler(0,view.eulerAngles.y,0);
        }
        var point=view.position;
        if(_trackingOriginCaptured && _p0LateWorldBaseFrame>=Time.frameCount-1){
            if(!guideHasBase){
                guideLocalOrigin=_p0LateWorldBaseRotation*(Quaternion.Inverse(_trackingOriginRotation)*
                    (_p5LastViewHeadPosition-_trackingOriginPosition));
                guideHasBase=true;
            }
            point=_p0LateWorldBasePosition+guideLocalOrigin;
        }else if(!first)return;
        if(!float.IsFinite(point.sqrMagnitude))return;
        if(!first && (point-guideOrigin).sqrMagnitude<.0001f)return;
        guideOrigin=point;
        _menuQuad.transform.SetPositionAndRotation(point+guideYaw*Vector3.forward*1.6f,guideYaw);
        if(groundMist)groundMist.SetVector("_Origin",point-Vector3.up*1.52f);
    }

    private float feedbackUntil,previewHeading;
    private Vector2 walkVector;
    // Rotate only the projected lesson around the tracked origin. The actual
    // save faces its original direction on release, even at a cliff spawn.
    private void PreviewMotion(float now){
        float dt=Mathf.Min(.075f,Time.unscaledDeltaTime);
        float hold=feedbackUntil>0?Mathf.SmoothStep(0,1,(feedbackUntil-now)/.37f):1;
        if(_sessionFocused && rehearsal.Walked && _leftControllerTracked && feedbackUntil==0){
            walkVector=Vector2.ClampMagnitude(walkVector+ApplyControllerDeadzone(_leftControllerStick,.16f)*dt*1.6f,1);
        }
        if(_sessionFocused && rehearsal.Turned && _rightControllerTracked){
            float turn=ApplyControllerDeadzone(_rightControllerStick,.18f).x;
            previewHeading=Mathf.Clamp(previewHeading+turn*dt*56,-13,13);
        }
        var facing=guideYaw*Quaternion.Euler(0,-hold*previewHeading,0);
        var delta=new Vector3(walkVector.x,0,walkVector.y)*hold;
        var center=guideOrigin-guideYaw*(delta*.185f);
        _menuQuad.transform.SetPositionAndRotation(center+facing*Vector3.forward*1.6f,facing);
        if(groundMist)groundMist.SetVector("_Origin",guideOrigin-Vector3.up*1.52f-guideYaw*(delta*.56f));
    }

    private bool StartGearReady(float now,Transform view){
        PlacePractice(view,guideInventoryFrame<0);
        if(guidePlanned)return true;
        if(guideInventoryFrame<0){
            guideInventoryFrame=Time.frameCount;
            guideAcceptedAt=now;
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
        float a=Mathf.SmoothStep(1,0,elapsed/.42f);
        guideHeading.alpha=guideIndex.alpha=guideBody.alpha=a;
        if(marker)marker.alpha=Mathf.Min(a,marker.alpha);
        if(holdArc)holdArc.alpha=Mathf.Min(a,holdArc.alpha);
        if(exitCaption)exitCaption.alpha=Mathf.Min(a,exitCaption.alpha);
        guideSign.alpha=Mathf.Min(a,guideSign.alpha);
        guideMotion.alpha=Mathf.Min(a,guideMotion.alpha);
        guideKey.alpha=Mathf.Min(a,guideKey.alpha);
        guideDisc.alpha=Mathf.Min(a,guideDisc.alpha);
        foreach(var k in keyImages)if(k)k.alpha=Mathf.Min(k.alpha,a);
        foreach(var k in figure)if(k)k.alpha=Mathf.Min(k.alpha,a);
        HidePracticeWheel(a);
        foreach(var k in guideFallback)if(k)k.alpha=Mathf.Min(k.alpha,a);
        if(elapsed<.43f)return;
        _menuQuad.SetActive(false);
        // Hand the clock back first. The same save owns CameraFade and its
        // delay. Only dissolve our floor into black while TLD is still dark.
        ReleaseGuideClock();
        float cover=Mathf.SmoothStep(1,0,(elapsed-.43f)/1.12f);
        if(groundMist)groundMist.SetVector("_Surface",new Vector4(
            Time.realtimeSinceStartup-guideStarted,cover*CameraFade.CurrentAlpha,0,0));
        if(cover>0 && CameraFade.CurrentAlpha>=.998f)return;
        bool startFind=!guideCancelled && SaveGameSystem.GetCurrentSaveName()==guideSlot;
        EndP5LoadingPresentation();
        if(startFind)BeginFirstFind();
        LoggerInstance.Msg($"Survival guide finished, field hints={startFind} scale={Time.timeScale}");
    }
}