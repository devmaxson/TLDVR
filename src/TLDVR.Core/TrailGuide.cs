using Il2Cpp;
using UnityEngine;
using HarmonyLib;
using Object=UnityEngine.Object;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrailPages guidePages;
    private GameObject guideRoot,guidePage;
    private UITexture guideSign,guideMotion;

    private bool guideOpening,guideSkip;
    private TrailInvitation invitation;
    private UITexture choiceLine;
    private float guidePhase, guideMotionAt;
    private UILabel guideHeading,guideIndex,guideBody,startPrompt,guideCue;
    private Transform enlarged;
    private Vector3 nativeSize;
    private readonly Texture2D[] guideArt=new Texture2D[12];
    private float guideUntil,guideStarted,guideChange;
    private string guideSlot;
    private bool guideBlocked;
    private Material groundMist;
    private Panel_Loading guideOwner;

#if !STORY
    private void InstallTrailGuide()
    {
        if(!handTrial || viewOnly)return;
        // Only the confirmed name dialog in Survival invokes this callback.
        // OnClickNew would also run on a cancelled character creation.
        _harmony.Patch(AccessTools.Method(typeof(Panel_MainMenu),"OnRenameNewSandboxComplete"),
            prefix:new HarmonyMethod(typeof(CoreMod),nameof(StartTrailGuide)));
        try{
            _harmony.Patch(AccessTools.Method(typeof(Il2CppTLD.Gear.StartGear),"AddAllToInventory"),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(StartLoadoutGranted)));
        }catch(Exception e){LoggerInstance.Warning("Start gear hook unavailable: "+e.Message);}
    }
#endif

    private static void StartTrailGuide()
    {
        var c=Instance;
        if(c==null || !c.handTrial || !c._sessionStarted || c.viewOnly)return;
        try{
            c.EndPractice();
            c.RemoveTrailGuide();
            c.guideSlot=SaveGameSystem.GetCurrentSaveName();
            c.guideUntil=Time.realtimeSinceStartup+300;
            c.startLoadoutUntil=c.guideUntil;
            c.guideBlocked=false;
            c.LoggerInstance.Msg("Survival guide armed on confirmed new game");
        }catch(Exception e){c.LoggerInstance.Warning("Guide setup skipped: "+e.Message);}
    }

    private UILabel skipPrompt;
    private readonly UILabel[] guideFallback=new UILabel[2];
    private UITexture guideCurtain;
    private float guideClosing=-1;
    private readonly Texture2D[] guideLayers=new Texture2D[20];
    private int shownPage;
    private void SetTrailText()
    {
        int page=guidePages.Topic;
        guideChange=Time.realtimeSinceStartup;
        guideCue.gameObject.SetActive(page==0);
        var w=guideWords;
        guidePage.SetActive(true);
        if(!guideOpening && page==0){
            guideClosing=guideChange;
            guideCue.gameObject.SetActive(false);
            guideCue.transform.localPosition=Vector3.up*246;
            return;
        }
        shownPage=page;
        adjustment=default;
        rehearsal=default;
        HidePracticeWheel(0);
        wheelAmount=0;feedbackUntil=0;
        if(page==1){previewHeading=0;walkVector=Vector2.zero;}
        for(int i=0;i<2;i++)keyColumns[i]=KeyColumn(i==1);
        foreach(var part in figure)if(part)part.alpha=0;
        guideMotion.transform.localScale=Vector3.one;
        if(!enlarged){
            enlarged=_menuQuad.transform;
            nativeSize=enlarged.localScale;
            enlarged.localScale=new Vector3(nativeSize.x*1.52f,nativeSize.y*1.52f,nativeSize.z);
        }
        guideHeading.text=page==0?"":page==3?fittingWords[0]:w[page];
        guideBody.text=page==3?fittingWords[1]:page==11?"":w[12+page];
        guideCue.text=w[26];
        guideCue.fontSize=49;
        guideCue.height=72;
        guideCue.transform.localPosition=Vector3.up*231;
        guideBody.transform.localPosition=Vector3.up*(page==0?139:152);
        guideBody.fontSize=page==3?36:38;
        guideBody.height=page==3?141:109;
        guideMotionAt=guideChange;
        guidePhase=0;
        choiceLine.gameObject.SetActive(page==0);
        guideIndex.text=page==0?"":guidePages.Index+"  /  "+guidePages.Length;
        bool wheel=page==11;
        guideDisc.gameObject.SetActive(false);
        guideKey.gameObject.SetActive(wheel);
        guideSign.gameObject.SetActive(page==1);
        guideMotion.gameObject.SetActive(page is 4 or 9 or 10);
        if(page==3)SetupFitting();
        else if(wheel)SetWheelButton();
        else if(page==1){
            if(!guideArt[page])guideArt[page]=TrailSign(page);
            guideSign.mainTexture=guideArt[page];
        }
        skipPrompt.gameObject.SetActive(page==0);
        startPrompt.gameObject.SetActive(page==0);
        if(page==0){
            skipPrompt.text=w[27];startPrompt.text=w[30];
            skipPrompt.transform.localPosition=new Vector3(-322,-72,0);
            startPrompt.transform.localPosition=new Vector3(322,-72,0);
            invitation=default;guideSkip=false;
            var key=BoundKey(true,true,true);
            guideBody.text=w[12].Replace("@",string.IsNullOrWhiteSpace(key)?w[0]:key);
            guideBody.height=141;guideBody.fontSize=36;
        }
        guideMotion.alpha=0;
        foreach(var k in guideFallback)if(k)k.alpha=0;
    }

    private void CreateTrailGuide(Panel_Loading panel)
    {
        var src=panel.m_ContinueLabel;
        var camera=_desktopUiCamera;
        if(!src || (!src.bitmapFont && !src.trueTypeFont) || (!camera))throw new InvalidOperationException("No loading font/camera");
        int layer=MenuCaptureLayer;
        guideRoot=new GameObject("TLDVR-Survival-Guide"){layer=layer};
        var t=guideRoot.transform;
        {
            var owner=panel.transform;
            t.SetParent(owner,false);
            float z=camera.WorldToViewportPoint(owner.position).z;
            Vector3 Local(float x,float y)=>owner.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(x,y,z)));
            var size=Local(1,1)-Local(0,0);
            t.localPosition=Local(.5f,.5f);t.localScale=new Vector3(size.x/1280,size.y/720,1);
        }
        var root=guideRoot.AddComponent<UIPanel>();
        root.depth=(src.panel?src.panel.depth:0)+80;
        GameObject Child(Transform parent,string name,float y){
            var obj=new GameObject(name){layer=layer};
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition=Vector3.up*y;
            return obj;
        }
        UILabel Words(Transform parent,string name,int size,int y,int h,Color ink){
            var label=Child(parent,name,y).AddComponent<UILabel>();
            if(src.bitmapFont)label.bitmapFont=src.bitmapFont;else label.trueTypeFont=src.trueTypeFont;
            label.fontSize=size;label.pivot=UIWidget.Pivot.Center;
            label.alignment=NGUIText.Alignment.Center;label.maxLineCount=3;
            label.overflowMethod=UILabel.Overflow.ShrinkContent;
            label.width=1180;label.height=h;label.color=ink;label.depth=9;
            label.transform.localPosition=Vector3.up*y;
            return label;
        }
        UITexture Picture(Transform parent,string name,int width,int h,int y,int order){
            var art=Child(parent,name,y).AddComponent<UITexture>();
            art.mainTexture=Texture2D.whiteTexture;art.pivot=UIWidget.Pivot.Center;
            art.width=width;art.height=h;art.depth=order;
            art.transform.localPosition=Vector3.up*y;
            return art;
        }
        guideWords=TrailText.For(Localization.Language);
        var snow=new Color(.90f,.945f,.97f);
        var amber=new Color(1f,.77f,.47f);
        guideCue=Words(t,"Guide",28,298,54,amber);
        guidePage=Child(t,"Instructions",0);
        var card=guidePage.transform;
        guideCurtain=Picture(card,"Night",1288,728,0,1);
        guideCurtain.color=Color.black;
        guideIndex=Words(card,"Step",26,311,42,amber);
        fittingWords=TrailText.Adjust(Localization.Language);
        exitCaption=Words(card,"Leave practice",24,-332,38,amber);
        exitCaption.text=fittingWords[6];exitCaption.alpha=0;
        guideHeading=Words(card,"Heading",49,245,65,snow);
        guideSign=Picture(card,"Illustration",944,384,-106,3);
        guideBody=Words(card,"Instructions",38,152,109,snow);
        skipPrompt=Words(card,"Skip guide",44,-72,81,snow);skipPrompt.width=402;
        choiceLine=Picture(card,"Look progress",235,4,-117,8);
        choiceLine.color=amber;choiceLine.alpha=0;
        startPrompt=Words(card,"Start guide",44,-72,81,snow);startPrompt.width=402;
        guideKey=Words(card,"Wheel key",60,-86,104,amber);guideKey.width=290;
        guideDisc=Picture(card,"Wheel button",130,130,-86,6);
        guideMotion=Picture(card,"Movement",284,284,-106,6);
        for(int i=0;i<2;i++){
            guideFallback[i]=Words(card,i==0?"Left action":"Right action",34,-104,80,amber);
            guideFallback[i].width=266;
        }
        StartIllustrations();
        guideOpening=true;
        SetTrailText();
        LoggerInstance.Msg("Survival guide available on native hold");
    }

    private int LookAtInvitation(Transform eye,bool focused,float age){
        if(!eye || !_menuQuad || guideSkip)return 0;
        // Project both choice centres through the real anchored loading quad.
        // The labels themselves live in the desktop capture camera.
        float Angle(UILabel label){
            var v=_desktopUiCamera.WorldToViewportPoint(label.transform.position);
            var position=_menuQuad.transform.TransformPoint(new Vector3(v.x-.5f,v.y-.5f,0));
            return Vector3.Angle(eye.forward,position-eye.position);
        }
        var stick=ApplyControllerDeadzone(_rightControllerStick,.18f);
        var pick=invitation.Read(Angle(skipPrompt),Angle(startPrompt),Time.unscaledDeltaTime,
            focused && age>.45f,_rightControllerTracked && _rightPrimaryButton.Held,
            _rightControllerTracked && _rightPrimaryButton.PressedThisFrame,
            stick.x,stick.y,_rightControllerTracked && _p5LookStickReadable);
        float v=invitation.Progress,t=invitation.Directional && invitation.Target!=0?1f:v*(.35f+.65f*v);
        void Paint(UILabel label,int side){
            bool selected=side==invitation.Target;
            label.color=Color.Lerp(new Color(.94f,.96f,.98f),
                selected?new Color(1,.90f,.67f):new Color(.83f,.87f,.88f),t);
            label.transform.localScale=Vector3.one*(1+(selected?.19f*t:0f));
        }
        Paint(startPrompt,1);Paint(skipPrompt,-1);
        choiceLine.transform.localPosition=new Vector3(invitation.Target*322,-119,0);
        choiceLine.transform.localScale=new Vector3(Mathf.Max(.002f,v),1,1);
        choiceLine.alpha=v>0?.95f:0;
        if(pick!=0)LoggerInstance.Msg("Survival invitation "+(invitation.Directional?"stick ":"gaze ")+(pick>0?"practice":"play")+" dwell="+v);
        return pick;
    }

    private void ShowTrailGuide(Panel_Loading panel,Transform eye)
    {
        if(!handTrial || guideBlocked || (!guideAccepted && guideOwner==null && guideUntil<=0))return;
        try{
            float now=Time.realtimeSinceStartup;
            if(!guideAccepted && guideOwner==null){
                if(now>guideUntil){RemoveTrailGuide();return;}
                if(!_p5LoadingAnchored || !panel.m_HoldScreenAfterLoad || panel.HasPendingSceneLoads)return;
                string slot=SaveGameSystem.GetCurrentSaveName();
                if(string.IsNullOrEmpty(slot))return;
                if(!string.IsNullOrEmpty(guideSlot) && slot!=guideSlot){
                    LoggerInstance.Msg("Survival guide skipped on different save");
                    RemoveTrailGuide();return;
                }
                guideOwner=panel;
                guideStarted=now;
                var shader=TitleRoom.PresentationShader;
                if(shader && shader.isSupported){
                    groundMist=new Material(shader){renderQueue=3998};
                    groundMist.SetFloat("_Kind",33);
                    groundMist.SetFloat("_Test",8);
                    groundMist.SetFloat("_Faces",0);
                    groundMist.SetFloat("_Write",0);
                    groundMist.SetVector("_Origin",eye.position-Vector3.up*1.52f);
                    _p5LoadingBackdrop.GetComponent<MeshRenderer>().sharedMaterial=groundMist;
                }
            }
            bool holding=panel && panel.gameObject.activeInHierarchy && panel.IsEnabled();
            if(!guideAccepted && (panel!=guideOwner || !holding || panel.m_ContinueToGame || !panel.m_HoldScreenAfterLoad)){
                RemoveTrailGuide();return;
            }
            if(groundMist)groundMist.SetVector("_Surface",new Vector4(now-guideStarted,Mathf.SmoothStep(0,1,(now-guideStarted)*1.6f),0,0));
            bool ready=guideAccepted || (panel.m_ContinueLabel?.gameObject.activeInHierarchy==true && !panel.HasPendingSceneLoads);
            if(ready && !guideRoot)CreateTrailGuide(panel);
            if(!guideRoot)return;
            guideRoot.SetActive(ready);
            if(!ready){invitation=default;rehearsal=default;return;}
            SampleMotionControllerInput();
            bool left=_leftControllerTracked && _leftGripButton.Held;
            bool right=_rightControllerTracked && _rightGripButton.Held;
            int previousPage=guidePages.Index;
            if(guideAccepted){
                guideHeartbeat=now;
                if(guideClosing>=0){FadeFromGuide(now-guideClosing);return;}
                if(holding || !StartGearReady(now,eye)){
                    if(guideRoot && guidePage){
                        guideSign.alpha=guideHeading.alpha=guideBody.alpha=Mathf.SmoothStep(.18f,1f,(now-guideChange)*5);
                        AnimateGuide(now-guideChange);
                    }
                    return;
                }
            }
            if(guidePages.Finished)return;
            bool focused=_sessionFocused && (_leftControllerTracked || _rightControllerTracked);
            int choice=guideOpening?LookAtInvitation(eye,focused,now-guideChange):0;
            if(choice<0){guideSkip=true;return;}
            if(guideAccepted && guideExit.Cancel(focused,_leftControllerTracked && _rightControllerTracked,
                _leftTriggerHeld,_rightTriggerHeld,now)){
                guideCancelled=true;guideClosing=now;
                LoggerInstance.Msg("Survival practice ended by both triggers");
                return;
            }
            if(guideAccepted)exitCaption.alpha=guideExit.Progress>0?1:Mathf.SmoothStep(0,.82f,(now-guideChange-10)*2);
            bool cancelling=_leftTriggerHeld && _rightTriggerHeld;
            if(cancelling){adjustment=default;rehearsal=default;}
            var input=cancelling?TrailActions.Input.Wait:feedbackUntil>0?TrailActions.Input.Completed:ReadRehearsal(focused,left,right,now);
            bool success=input==TrailActions.Input.Completed;
            if(success && shownPage is 1 or 11 or 4 or 3){
                // Even a quick flick should leave visible feedback before the next exercise.
                if(feedbackUntil==0)feedbackUntil=now+(shownPage==1?.86f:shownPage==4?.64f:.48f);
                success=now>=feedbackUntil;
            }
            if(shownPage==1 && guidePlanned)PreviewMotion(now);
            bool pulseRight=previousPage==0?right:
                guidePages.Topic==3?guideSite!=PracticeSite.LeftHip:
                guidePages.Topic==1?Mathf.Abs(_rightControllerStick.x)>=.4f:rehearsal.RightHand;
            if(guidePages.Step(focused,choice>0,Time.frameCount,success)){
                if(guideOpening)AcceptTrailGuide(now);
                guideOpening=false;
                if(guidePages.Finished)LoggerInstance.Msg("Survival guide exercises complete");
                guideCurtain.alpha=1;
                SetTrailText();
                if(guideClosing>=0){rehearsal=default;guideCue.alpha=0;return;}
                PulseControllerHaptics(pulseRight,.12f,.025f);
                LoggerInstance.Msg($"Survival guide step {guidePages.Index} input={input}");
            }
            float age=now-guideChange;
            // The native quote remains below the black tutorial card. Fading
            // the entire panel would flash the old landscape on every step.
            float fade=Mathf.SmoothStep(.18f,1f,age*5);
            guideSign.alpha=guideHeading.alpha=guideIndex.alpha=skipPrompt.alpha=startPrompt.alpha=guideBody.alpha=guideCue.alpha=fade;
            if(guidePage.activeSelf)AnimateGuide(age);
        }catch(Exception ex){
            guideBlocked=true;
            LoggerInstance.Warning("Survival guide returned to native quote: "+ex.Message);
            if(guideAccepted)EndP5LoadingPresentation();else RemoveTrailGuide();
        }
    }

    private void MotionArt(int id){
        if(!guideLayers[id])guideLayers[id]=TrailSign(id,true);
        if(guideMotion.mainTexture!=guideLayers[id])guideMotion.mainTexture=guideLayers[id];
    }

    private void AnimateGuide(float age){
        float phase=Mathf.Repeat(Mathf.Max(0,age-.13f),3.05f);
        float t=Mathf.SmoothStep(0,1,(phase-.28f)/1.69f);
        float pulse=.78f-.22f*Mathf.Cos(age*5.15f);
        if(shownPage==3){
            PaintFitting(guideSign.alpha,pulse);
            return;
        }
        if(shownPage==11){
            PaintWheel(guideSign.alpha,pulse);
            return;
        }
        var a=guideSign.alpha;
        bool carrying=shownPage is 4 or 9 or 10;
        bool right=shownPage is 9 or 10;
        KeyCue(0,shownPage==1?4:1,shownPage==1?a*(rehearsal.Walked?.46f:1):carrying && !right?a:0);
        KeyCue(1,shownPage==1?4:1,shownPage==1?a*(rehearsal.Turned?.46f:1):carrying && right?a:0);
        if(carrying){
            // Rest, draw, rest, return. Never teleport a pack to the shoulder
            // on a loop boundary. Follow the actual grip during the attempt.
            float cycle=Mathf.Repeat(age,5.6f);
            float demo=Mathf.SmoothStep(0,1,(cycle-.45f)/1.62f)*
                       Mathf.SmoothStep(1,0,(cycle-3.27f)/1.7f);
            bool release=rehearsal.Grasped?rehearsal.Drawn:cycle>=2.8f && cycle<5.12f;
            float delta=Mathf.Clamp(age+guideChange-guideMotionAt,0,.1f);
            guideMotionAt=age+guideChange;
            float goal=rehearsal.Grasped?guideDraw:demo;
            guidePhase=Mathf.MoveTowards(guidePhase,goal,delta*(shownPage==10?4:2.55f));
            t=guidePhase;
            int id=shownPage==4?(release?11:4):shownPage==10?(release?14:10):
                release?(shoulderArt==13?9:shoulderArt+1):shoulderArt;
            MotionArt(id);
            int depth=shownPage!=10 && t<.46f?2:6;
            if(guideMotion.depth!=depth)guideMotion.depth=depth;
            guideMotion.alpha=a*pulse;
        }
        try{GuideFigure(shownPage,t,a);}
        catch(Exception e){FigureFallback(e);}
    }

    private void RemoveTrailGuide()
    {
        ReleaseGuideClock();
        ClearFitting();
        guideAccepted=guideContinue=guidePlanned=false;
        if(_p5LoadingBackdropMaterial)_p5LoadingBackdropMaterial.color=Color.black;
        if(enlarged){enlarged.localScale=nativeSize;enlarged=null;}
        guideUntil=0;guideSlot=null;guideOwner=null;guidePages=default;
        rehearsal=default;
        DropLessonArms();
        Array.Clear(spokes,0,spokes.Length);
        Array.Clear(lessonIcons,0,lessonIcons.Length);
        Array.Clear(idleIcon,0,idleIcon.Length);
        wheelPointer=null;lessonArtTried=false;
        if(dotInk)Object.Destroy(dotInk);
        dotInk=null;
        ReleaseIllustrations();
        if(guideRoot){guideRoot.SetActive(false);Object.Destroy(guideRoot);}
        guideRoot=null;guidePage=null;
        if(guideButton)Object.Destroy(guideButton);
        guideButton=null;guideButtonName=null;guideKey=null;guideDisc=null;
        guideOpening=guideSkip=false;choiceLine=null;invitation=default;guideMotion=null;
        guideClosing=-1;guideCurtain=null;skipPrompt=null;
        for(int i=0;i<guideLayers.Length;i++){if(guideLayers[i])Object.Destroy(guideLayers[i]);guideLayers[i]=null;}
        guideSign=null;guideHeading=guideBody=startPrompt=guideIndex=guideCue=null;
        for(int i=0;i<guideArt.Length;i++){if(guideArt[i])Object.Destroy(guideArt[i]);guideArt[i]=null;}
        if(groundMist){
            if(_p5LoadingBackdrop)_p5LoadingBackdrop.GetComponent<MeshRenderer>().sharedMaterial=_p5LoadingBackdropMaterial;
            Object.Destroy(groundMist);groundMist=null;
        }
    }
}
