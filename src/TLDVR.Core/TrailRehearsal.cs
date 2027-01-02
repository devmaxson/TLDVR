using UnityEngine;
using Il2Cpp;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private TrailActions rehearsal;
    private Quaternion wheelProjection;
    private float guideDraw;
    private readonly UITexture[] spokes=new UITexture[8];
    private Texture2D dotInk;

    // Keep XR triggers away from the quote while an exercise owns input.
    // The opening invitation and the final native continue remain available.
    private bool PractisingAtQuote=>guideOwner && guidePage && guidePage.activeInHierarchy &&
        guideAccepted;

    private TrailActions.Input ReadRehearsal(bool focus,bool left,bool right,float now){
        int topic=guidePages.Topic;
        if(topic==11 && lessonStick!=vrPrefs.RadialStick){
            rehearsal=default;SetWheelButton();
        }
        if(!focus){adjustment=default;rehearsal=default;return TrailActions.Input.Wait;}
        if(topic==0)return TrailActions.Input.Wait;
        TryGetPresentationHeadPose(out var head,out var orientation);
        var flat=Quaternion.Inverse(Quaternion.Euler(0,orientation.eulerAngles.y,0));
        if(!rehearsal.Open)wheelProjection=flat;
        var wheel=wheelProjection*_leftControllerLocalPosition;
        var l=flat*(_leftControllerLocalPosition-head);
        var r=flat*(_rightControllerLocalPosition-head);
        if(topic==3)return RehearseAdjustment(l,r,left,right,now)?TrailActions.Input.Completed:TrailActions.Input.Wait;
        float depth=topic==9 || (topic==10 && (rehearsal.Grasped?rehearsal.RightHand:right))?r.z:l.z;
        guideDraw=Mathf.SmoothStep(0,1,Mathf.InverseLerp(topic==10?.13f:-.11f,topic==10?.37f:.18f,depth));
        var stick=_leftControllerStick.normalized*vrPrefs.StickMagnitude(_leftControllerStick.magnitude,topic==1?.16f:.22f);
        return rehearsal.Read(topic,focus,_leftControllerTracked,_rightControllerTracked,
            left,right,_leftSecondaryButton.Held,_leftTriggerHeld,vrPrefs.RadialStick,
            stick.x,stick.y,_rightControllerStick.x,wheel.x,wheel.y,l.y,r.y,now,
            l.x,l.z,r.x,r.z);
    }

    // The primary arms belong to the game. Panel_ActionsRadial.Enable takes
    // input, clears the active stack and can consume gear. During loading use
    // its actual arm prefabs and hover logic with no callbacks or hitboxes.
    private GameObject lessonRadial;
    private readonly RadialMenuArm[] lessonArms=new RadialMenuArm[8];
    private float nativeRadius;
    private int litArm=-1;
    private bool lessonStick;
    private void DropLessonArms(){
        if(lessonRadial){
            lessonRadial.SetActive(false);
            UnityEngine.Object.Destroy(lessonRadial);
        }
        lessonRadial=null;
        Array.Clear(lessonArms,0,lessonArms.Length);
        litArm=-1;
    }

    private bool TryLessonArms(){
        var panel=InterfaceManager.GetPanel<Panel_ActionsRadial>();
        if(!panel || panel.m_RadialArms==null || panel.m_PrimaryRadial==null ||
           panel.m_RadialArms.Length<8 || panel.m_PrimaryRadial.Length<8)return false;
        int layer=guidePage.layer;
        lessonRadial=new GameObject("Survival practice primary"){layer=layer};
        lessonRadial.SetActive(false);
        var root=lessonRadial.transform;
        root.SetParent(guidePage.transform,false);
        root.localPosition=new Vector3(0,-95,0);
        var origin=new Vector3[8];
        var names=new string[8];
        for(int i=0;i<8;i++){
            var source=panel.m_RadialArms[i];
            var row=panel.m_PrimaryRadial[i];
            if(!source || row==null || !source.m_BG || !source.m_Sprite || source.m_IsCenterButton)
                throw new InvalidOperationException("Missing radial segment "+i);
            var part=UnityEngine.Object.Instantiate(source.gameObject,root,false);
            var arm=lessonArms[i]=part.GetComponent<RadialMenuArm>();
            if(!arm || !arm.m_BG.transform.IsChildOf(root) || !arm.m_Sprite.transform.IsChildOf(root)
               || arm.m_GlowSprite && !arm.m_GlowSprite.transform.IsChildOf(root)
               || arm.m_Texture && !arm.m_Texture.transform.IsChildOf(root)
               || arm.m_StackLabel && !arm.m_StackLabel.transform.IsChildOf(root)
               || arm.m_NewItemHighlightAnim && !arm.m_NewItemHighlightAnim.transform.IsChildOf(root))
                throw new InvalidOperationException("Detached radial segment "+i);
            foreach(var child in part.GetComponentsInChildren<Transform>(true))child.gameObject.layer=layer;
            foreach(var collider in part.GetComponentsInChildren<Collider>(true))collider.enabled=false;
            arm.m_ActionsRadial=panel;
            arm.m_GearCallback=null;
            arm.SetRadialInfo(row,null,false,false);
            arm.SetHoverColor(false);
            part.SetActive(true);
            foreach(var w in part.GetComponentsInChildren<UIWidget>(true))
                w.depth=w==arm.m_BG?4:w==arm.m_GlowSprite?5:6;
            origin[i]=root.InverseTransformPoint(arm.m_Sprite.transform.position);
            names[i]=row.m_SpriteName;
        }
        // Keep the native radius, wedges, rotations and spacing. Only scale
        // their common parent to the dimensions of the loading card.
        Vector3 mean=Vector3.zero;
        foreach(var point in origin)mean+=point/8;
        nativeRadius=0;
        for(int i=0;i<8;i++){
            var pos=origin[i]-mean;
            nativeRadius+=pos.magnitude/8;
            lessonArms[i].transform.localPosition-=mean;
        }
        if(!float.IsFinite(nativeRadius) || nativeRadius<1)throw new InvalidOperationException("Invalid wheel radius");
        LoggerInstance.Msg("Survival practice wheel categories=8 native arms r="+nativeRadius+" "+string.Join(",",names));
        return true;
    }

    private void ShowLessonArms(float amount,float pulse,float fade){
        bool visible=amount>.002f;
        if(lessonRadial.activeSelf!=visible)lessonRadial.SetActive(visible);
        lessonRadial.transform.localScale=Vector3.one*(Mathf.Max(.001f,amount)*137/nativeRadius);
        int next=rehearsal.Sector;
        if(litArm!=next){
            if(litArm>=0)lessonArms[litArm].SetHoverColor(false);
            if(next>=0)lessonArms[next].SetHoverColor(true);
            litArm=next;
        }
        guideDisc.transform.localScale=guideKey.transform.localScale=Vector3.one*(1-.64f*amount);
        guideDisc.alpha=guideKey.alpha=fade*pulse*(1-amount);
    }

    // Atlas-only fallback for installations lacking a complete panel hierarchy.
    private readonly UISprite[] lessonIcons=new UISprite[8];
    private readonly string[] idleIcon=new string[8],hotIcon=new string[8];
    private UITexture wheelPointer;
    private float wheelAmount;
    private bool lessonArtTried;
    private void BuildPracticeWheel(){
        const int size=144;
        var pixels=new Color32[size*size];
        for(int i=0;i<pixels.Length;i++){
            float x=i%size-71.5f,y=i/size-71.5f;
            float radius=Mathf.Sqrt(x*x+y*y);
            float a=Mathf.Clamp01(71f-radius);
            float line=Mathf.Clamp01(2.5f-Mathf.Abs(68-radius));
            var v=(byte)(255*Mathf.Lerp(.22f,1f,line));
            pixels[i]=new Color32(v,v,v,(byte)(a*255));
        }
        dotInk=new Texture2D(size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        dotInk.SetPixels32(pixels);dotInk.Apply(false,true);
        wheelPointer=GuideLayer("Direction",4,45,5);
        wheelPointer.mainTexture=Texture2D.whiteTexture;
        wheelPointer.color=new Color(1f,.77f,.47f);
        for(int i=0;i<8;i++){
            var disc=spokes[i]=GuideLayer("Choice "+i,84,84,4);
            disc.mainTexture=dotInk;
        }
        int count=0;
        try{
            var panel=InterfaceManager.GetPanel<Panel_ActionsRadial>();
            var arms=panel?panel.m_RadialArms:null;
            var primary=panel?panel.m_PrimaryRadial:null;
            if(arms!=null && primary!=null){
                for(int i=0;i<8 && i<primary.Length && i<arms.Length;i++){
                    var row=primary[i];
                    var arm=arms[i];
                    var atlas=arm && arm.m_Sprite?arm.m_Sprite.atlas:null;
                    if(row==null || !atlas || string.IsNullOrEmpty(row.m_SpriteName) ||
                        atlas.GetSprite(row.m_SpriteName)==null)continue;
                    var obj=new GameObject("Category "+i){layer=guidePage.layer};
                    obj.transform.SetParent(guidePage.transform,false);
                    var sprite=lessonIcons[i]=obj.AddComponent<UISprite>();
                    sprite.alpha=0;
                    sprite.atlas=atlas;
                    sprite.spriteName=idleIcon[i]=row.m_SpriteName;
                    hotIcon[i]=!string.IsNullOrEmpty(row.m_SpriteNameHover) && atlas.GetSprite(row.m_SpriteNameHover)!=null?
                        row.m_SpriteNameHover:idleIcon[i];
                    var span=row.m_PixelSize;
                    float ratio=span.y>0?Mathf.Clamp(span.x/span.y,.45f,2f):1;
                    sprite.width=Mathf.RoundToInt(68*Mathf.Min(1,ratio));
                    sprite.height=Mathf.RoundToInt(68*Mathf.Min(1,1/ratio));
                    sprite.pivot=UIWidget.Pivot.Center;sprite.depth=7;
                    count++;
                }
            }
        }catch(Exception e){LoggerInstance.Warning("Practice wheel artwork: "+e.Message);}
        LoggerInstance.Msg("Survival practice wheel categories="+count+" "+string.Join(",",idleIcon));
    }

    private void HidePracticeWheel(float cap){
        if(cap<=0 && lessonRadial)lessonRadial.SetActive(false);
        foreach(var k in spokes)if(k)k.alpha=Mathf.Min(k.alpha,cap);
        foreach(var k in lessonIcons)if(k)k.alpha=Mathf.Min(k.alpha,cap);
        if(wheelPointer)wheelPointer.alpha=Mathf.Min(wheelPointer.alpha,cap);
    }

    private void PaintWheel(float fade,float pulse){
        if(Time.unscaledTime>=guideBindingRead)SetWheelButton();
        KeyCue(0,1,0);KeyCue(1,1,0);
        if(!lessonArtTried){
            lessonArtTried=true;
            try{if(!TryLessonArms())BuildPracticeWheel();}
            catch(Exception e){
                DropLessonArms();
                LoggerInstance.Warning("Practice arm fallback: "+e.Message);
                BuildPracticeWheel();
            }
        }
        float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
        wheelAmount=Mathf.MoveTowards(wheelAmount,rehearsal.Open?1:0,dt*7);
        float shown=Mathf.SmoothStep(0,1,wheelAmount);
        if(lessonRadial){
            try{ShowLessonArms(shown,pulse,fade);return;}
            catch(Exception e){
                DropLessonArms();LoggerInstance.Warning("Practice hover fallback: "+e.Message);
                BuildPracticeWheel();
            }
        }
        float button=1-shown*.61f;
        guideDisc.transform.localScale=Vector3.one*button;
        guideDisc.alpha=fade*(rehearsal.Open?.85f:pulse);
        guideKey.transform.localScale=Vector3.one*button;
        guideKey.alpha=fade*pulse;
        Vector3 center=new(0,-95,0);
        guideDisc.transform.localPosition=guideKey.transform.localPosition=center;
        wheelPointer.alpha=0;
        for(int i=0;i<8;i++){
            float angle=HandRadialSelection.Angle(i)*Mathf.Deg2Rad;
            var axis=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            bool selected=i==rehearsal.Sector;
            var disc=spokes[i];
            var point=center+axis*(87+54*shown);
            float scale=shown*(selected?1.18f:1);
            disc.transform.localPosition=point;
            disc.transform.localScale=Vector3.one*scale;
            disc.color=selected?new Color(1f,.76f,.41f):new Color(.57f,.69f,.76f);
            disc.alpha=shown*fade*(selected?1:.64f);
            var icon=lessonIcons[i];
            if(icon){
                var name=selected?hotIcon[i]:idleIcon[i];
                if(icon.spriteName!=name)icon.spriteName=name;
                icon.transform.localPosition=point;
                icon.transform.localScale=Vector3.one*scale;
                icon.color=selected?new Color(1,.83f,.54f):Color.white;
                icon.alpha=shown*fade*(selected?1:.88f);
            }
            if(selected){
                wheelPointer.transform.localRotation=Quaternion.Euler(0,0,HandRadialSelection.Angle(i)-90);
                wheelPointer.transform.localPosition=center+axis*68;
                wheelPointer.alpha=shown*fade;
            }
        }
    }
}
