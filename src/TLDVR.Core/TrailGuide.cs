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

    private bool guideOpening;
    private UILabel guideHeading,guideIndex,guideBody,guideFooter,guideCue;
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
            c.guideBlocked=false;
            c.LoggerInstance.Msg("Survival guide armed on confirmed new game");
        }catch(Exception e){c.LoggerInstance.Warning("Guide setup skipped: "+e.Message);}
    }

    private UILabel guideLeft;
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
            guideCue.text=w[35];
            guideCue.transform.localPosition=Vector3.up*246;
            return;
        }
        shownPage=page;
        rehearsal=default;
        foreach(var icon in spokes)if(icon)icon.alpha=0;
        for(int i=0;i<2;i++)keyColumns[i]=KeyColumn(i==1);
        foreach(var part in figure)if(part)part.alpha=0;
        guideMotion.transform.localScale=Vector3.one;
        if(!fieldGuide && !enlarged){
            enlarged=_menuQuad.transform;
            nativeSize=enlarged.localScale;
            enlarged.localScale=new Vector3(nativeSize.x*1.52f,nativeSize.y*1.52f,nativeSize.z);
        }
        guideHeading.text=w[page];
        guideBody.text=page==11?"":page==2 && vrPrefs.DistanceGrab?w[23]:w[12+page];
        if(page==4 && guidePackTrigger)guideBody.text=w[34];
        guideCue.text=w[26];
        guideIndex.text=page==0?"":guidePages.Index+"  /  "+guidePages.Length;
        bool wheel=page==11;
        guideDisc.gameObject.SetActive(false);
        guideKey.gameObject.SetActive(wheel);
        guideSign.gameObject.SetActive(!wheel);
        guideMotion.gameObject.SetActive(!wheel);
        if(wheel)SetWheelButton();
        else{
            if(!guideArt[page])guideArt[page]=TrailSign(page);
            guideSign.mainTexture=guideArt[page];
            guideSign.depth=page==7?5:3;
            guideMotion.depth=6;
            MotionArt(page==3 && guideOnlyCan?19:page==8 && !guideOnlyCan?3:page);
        }
        guideLeft.text=page==0?w[27]:guidePages.Index==1?w[28]:w[29];
        guideFooter.text=page==0?w[30]:guidePages.Index==guidePages.Length?w[31]:w[32];
        float x=page==0?271:306,y=page==0?-303:-261;
        guideLeft.transform.localPosition=new Vector3(-x,y,0);
        guideFooter.transform.localPosition=new Vector3(x,y,0);

        guideMotion.alpha=0;
        foreach(var k in guideFallback)if(k)k.alpha=0;
    }

    private void CreateTrailGuide(Panel_Loading panel)
    {
        var src=fieldGuide?InterfaceManager.GetPanel<Panel_HUD>().m_InspectMode_Title:panel.m_ContinueLabel;
        var camera=_desktopUiCamera;
        if(!src || (!src.bitmapFont && !src.trueTypeFont) || (!fieldGuide && !camera))throw new InvalidOperationException("No loading font/camera");
        int layer=fieldGuide?VrUiLayer:MenuCaptureLayer;
        guideRoot=new GameObject("TLDVR-Survival-Guide"){layer=layer};
        var t=guideRoot.transform;
        if(!fieldGuide){
            var owner=panel.transform;
            t.SetParent(owner,false);
            float z=camera.WorldToViewportPoint(owner.position).z;
            Vector3 Local(float x,float y)=>owner.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(x,y,z)));
            var size=Local(1,1)-Local(0,0);
            t.localPosition=Local(.5f,.5f);t.localScale=new Vector3(size.x/1280,size.y/720,1);
        }
        var root=guideRoot.AddComponent<UIPanel>();
        root.depth=fieldGuide?1097:(src.panel?src.panel.depth:0)+80;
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
        guideHeading=Words(card,"Heading",49,245,65,snow);
        guideSign=Picture(card,"Illustration",944,384,-106,3);
        guideBody=Words(card,"Instructions",38,152,109,snow);
        guideLeft=Words(card,"Previous",31,-202,64,amber);guideLeft.width=487;
        guideFooter=Words(card,"Controls",31,-202,64,amber);guideFooter.width=487;
        guideKey=Words(card,"Wheel key",60,-86,104,amber);guideKey.width=290;
        guideDisc=Picture(card,"Wheel button",130,130,-86,6);
        guideMotion=Picture(card,"Movement",284,284,-106,6);
        for(int i=0;i<2;i++){
            guideFallback[i]=Words(card,i==0?"Left action":"Right action",34,-104,80,amber);
            guideFallback[i].width=266;
        }
        StartIllustrations();
        if(fieldGuide){
            guideLeft.gameObject.SetActive(false);
            guideFooter.gameObject.SetActive(false);
            guideIndex.gameObject.SetActive(false);
            guideCue.gameObject.SetActive(false);
            return;
        }
        guideOpening=true;
        SetTrailText();
        LoggerInstance.Msg("Survival guide available on native hold");
    }

    private void ShowTrailGuide(Panel_Loading panel,Transform eye)
    {
        if(!handTrial || guideBlocked || (guideOwner==null && guideUntil<=0))return;
        try{
            float now=Time.realtimeSinceStartup;
            if(guideOwner==null){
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
            if(panel!=guideOwner || panel.m_ContinueToGame || !panel.m_HoldScreenAfterLoad){
                RemoveTrailGuide();return;
            }
            if(groundMist)groundMist.SetVector("_Surface",new Vector4(now-guideStarted,Mathf.SmoothStep(0,1,(now-guideStarted)*1.6f),0,0));
            bool ready=panel.m_ContinueLabel?.gameObject.activeInHierarchy==true && !panel.HasPendingSceneLoads;
            if(ready && !guideRoot)CreateTrailGuide(panel);
            if(!guideRoot)return;
            guideRoot.SetActive(ready);
            if(!ready){rehearsal=default;guidePages.Step(false,false,false,Time.frameCount);return;}
            SampleMotionControllerInput();
            bool left=_leftControllerTracked && _leftGripButton.Held;
            bool right=_rightControllerTracked && _rightGripButton.Held;
            int previousPage=guidePages.Index;
            if(guideClosing>=0){
                float elapsed=now-guideClosing;
                guideSign.alpha=guideMotion.alpha=guideHeading.alpha=guideIndex.alpha=guideFooter.alpha=guideLeft.alpha=guideBody.alpha=Mathf.SmoothStep(1,0,elapsed*6);
                guideCurtain.alpha=guideCue.alpha=1;
                guideKey.alpha=guideDisc.alpha=guideSign.alpha;
                foreach(var k in guideFallback)if(k)k.alpha=Mathf.Min(k.alpha,guideSign.alpha);
                guideCue.alpha=Mathf.SmoothStep(0,1,(elapsed-.34f)*5);
                foreach(var k in keyImages)if(k)k.alpha=Mathf.Min(k.alpha,guideSign.alpha);
                foreach(var part in figure)if(part)part.alpha=Mathf.Min(part.alpha,guideSign.alpha);
                guideCurtain.alpha=Mathf.SmoothStep(1,0,(elapsed-.29f)*5);
                if(elapsed>=.51f){
                    guidePage.SetActive(false);guideClosing=-1;
                    if(enlarged){enlarged.localScale=nativeSize;enlarged=null;}
                }
                guidePages.Step(false,false,false,Time.frameCount);
                return;
            }
            bool focused=_sessionFocused && (_leftControllerTracked || _rightControllerTracked);
            var input=ReadRehearsal(focused,left,right,now);
            bool pulseRight=input==TrailActions.Input.Next
                ? guidePages.Topic==1?Mathf.Abs(_rightControllerStick.x)>=.4f:rehearsal.RightHand
                :right;
            if(input==TrailActions.Input.Next){left=false;right=true;}
            if(input==TrailActions.Input.Back){left=true;right=false;}
            if(input==TrailActions.Input.Wait){left=right=false;}
            if(guidePages.Step(focused,left,right,Time.frameCount)){
                guideOpening=false;
                if(previousPage==0){
                    if(practiceSlot!=null)EndPractice();
                    ReadTrailInventory();
                }
                if(previousPage==guidePages.Length && right && guidePages.Index==0){
                    StartPractice();
                }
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
            guideSign.alpha=guideHeading.alpha=guideIndex.alpha=guideLeft.alpha=guideFooter.alpha=guideBody.alpha=guideCue.alpha=fade;
            if(guidePage.activeSelf)AnimateGuide(age);
        }catch(Exception ex){
            guideBlocked=true;
            LoggerInstance.Warning("Survival guide returned to native quote: "+ex.Message);
            RemoveTrailGuide();
        }
    }

    private void MotionArt(int id){
        if(!guideLayers[id])guideLayers[id]=TrailSign(id,true);
        if(guideMotion.mainTexture!=guideLayers[id])guideMotion.mainTexture=guideLayers[id];
    }

    private void AnimateGuide(float age){
        float phase=Mathf.Repeat(Mathf.Max(0,age-.13f),3.05f);
        float t=Mathf.SmoothStep(0,1,(phase-.28f)/1.69f);
        float arc=Mathf.PI*t;
        float pulse=.84f-.16f*Mathf.Cos(phase*5.15f);
        if(shownPage==11){
            PaintWheel(guideSign.alpha,pulse);
            return;
        }
        bool release=Mathf.Repeat(Mathf.Max(0,age-.13f),6.1f)>3.05f;
        if(shownPage==7 && release)t=1-t;
        if(shownPage is 4 or 9 or 10){
            int id=shownPage switch{
                4=>release?11:4,10=>release?14:10,
                _=>release?(shoulderArt==13?9:shoulderArt+1):shoulderArt
            };
            MotionArt(id);
            if(release)t=1-t;
            // Keep the handle on the moving palm. The shoulder conceals
            // the start of the pull, then the forearm crosses the chest.
            int depth=shownPage!=10 && t<.24f?2:6;
            if(guideMotion.depth!=depth)guideMotion.depth=depth;
        }
        (float x,float y,float tilt)=shownPage switch{
            0=>(502,160,0),
            1=>(530,374-27*t,0),
            2=>(675-232*t,192+17*t-57*Mathf.Sin(arc),18*t),
            3=>(530,75+76*t,0),
            4=>(477-13*Mathf.Sin(arc),126+65*t,13*(1-t)),
            5=>(512+51*t+19*Mathf.Sin(6*arc),224+81*Mathf.Cos(6*arc)-22*t,22*Mathf.Sin(6*arc)),
            6=>(661,112+159*t,0),
            7=>(565+65*t,223-114*t,17*t),
            8=>(369+235*t,252+41*Mathf.Sin(arc)-133*t*t,66*(1-t*t)),
            9=>(651-54*t,178-62*t-51*Mathf.Sin(arc),33*(1-t)),
            _=>(490-68*t,152+51*t,43*t)
        };
        // Draw and return are one continuous cycle. Stop at each end
        // before reversing, so the wrist never resets in a single frame.
        var highlight=shownPage switch {1=>4,3 or 7=>2,_=>1};
        var a=guideSign.alpha;
        KeyCue(0,shownPage==0?2:highlight,shownPage==9?(fieldGuide?0:.62f*a):a);
        KeyCue(1,shownPage==0?1:highlight,shownPage is 4 or 10?(fieldGuide?0:.62f*a):a);
        var layer=guideMotion.transform;
        layer.localPosition=new Vector3((x-530)*.89f,-106+(216-y)*.89f,0);
        layer.localRotation=Quaternion.Euler(0,0,tilt);
        guideMotion.alpha=guideSign.alpha*pulse*(shownPage==0?1:Mathf.SmoothStep(0,1,phase*5)*Mathf.SmoothStep(1,0,(phase-2.51f)*2));
        try{
            GuideFigure(shownPage,t,a);
            if(figureRows==5 && (shownPage is 4 or 7 or 9 or 10))guideMotion.alpha=a*(shownPage==9?.9f+.1f*pulse:pulse);
        }catch(Exception e){FigureFallback(e);}
    }

    private void RemoveTrailGuide()
    {
        if(enlarged){enlarged.localScale=nativeSize;enlarged=null;}
        guideUntil=0;guideSlot=null;guideOwner=null;guidePages=default;
        rehearsal=default;
        Array.Clear(spokes,0,spokes.Length);
        if(dotInk)Object.Destroy(dotInk);
        dotInk=null;
        ReleaseIllustrations();
        if(guideRoot){guideRoot.SetActive(false);Object.Destroy(guideRoot);}
        guideRoot=null;guidePage=null;fieldGuide=false;
        if(guideButton)Object.Destroy(guideButton);
        guideButton=null;guideButtonName=null;guideKey=null;guideDisc=null;
        guideOpening=false;guideMotion=null;
        guideClosing=-1;guideCurtain=null;guideLeft=null;
        for(int i=0;i<guideLayers.Length;i++){if(guideLayers[i])Object.Destroy(guideLayers[i]);guideLayers[i]=null;}
        guideSign=null;guideHeading=guideBody=guideFooter=guideIndex=guideCue=null;
        for(int i=0;i<guideArt.Length;i++){if(guideArt[i])Object.Destroy(guideArt[i]);guideArt[i]=null;}
        if(groundMist){
            if(_p5LoadingBackdrop)_p5LoadingBackdrop.GetComponent<MeshRenderer>().sharedMaterial=_p5LoadingBackdropMaterial;
            Object.Destroy(groundMist);groundMist=null;
        }
    }
}
