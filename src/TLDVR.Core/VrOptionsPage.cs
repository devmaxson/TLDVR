using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // All decoration comes from the user's loaded NGUI panel. No texture
    // export, external fonts, copied behaviours or stock options callbacks.
    private readonly Dictionary<string,UIWidget> vrWidgets=new();
    private UIAtlas vrAtlas;
    private UILabel vrNameFont,vrValueFont,vrHeaderFont;
    private string VrNative(string key,string fallback)
    {
        var s=Localization.Get(key);
        return vrWords.Upper(string.IsNullOrWhiteSpace(s)||s==key?fallback:s);
    }
    private bool vrImperial;
    // Read the applied game preference once on open. The title menu may still be loading.
    private bool ReadVrImperial()
    {
        try {
            var menu=InterfaceManager.GetPanel<Panel_OptionsMenu>();
            var state=menu ? menu.State : null;
            if(state!=null)return state.m_Units==Il2CppTLD.SaveState.MeasurementUnits.Imperial;
        }catch(Exception e){LoggerInstance.Warning("VR-OPTIONS units "+e.Message);}
        return false;
    }
    private string VrValue(int k)=>k>=11 ? ExtraValue(k) : k==10 ? (vrDraft[k]==1?ClassicText(vrWords.Tag).follow:ClassicText(vrWords.Tag).free) :
        vrWords.Value(k,vrDraft[k],vrImperial);

    private GameObject VrChild(string key,float x,float y)
    {
        var obj=new GameObject("VR-"+key){layer=vrSurface.layer};
        obj.transform.SetParent(vrSurface.transform,false);
        obj.transform.localPosition=new Vector3(x-640,360-y,0);
        return obj;
    }
    private UISprite VrSprite(string key,string name,float x,float y,int w,int h,int depth,Color color)
    {
        var a=VrChild(key,x,y).AddComponent<UISprite>();
        a.atlas=vrAtlas;a.spriteName=name;a.pivot=UIWidget.Pivot.Center;
        a.width=w;a.height=h;a.depth=depth;a.color=color;
        vrWidgets[key]=a;return a;
    }
    private UILabel VrLabel(string key,UILabel src,string text,float x,float y,int width,int size,bool center=false,int height=40)
    {
        var a=VrChild(key,x,y).AddComponent<UILabel>();
        if(src.bitmapFont)a.bitmapFont=src.bitmapFont;
        else a.trueTypeFont=src.trueTypeFont;
        a.pivot=center?UIWidget.Pivot.Center:height>60?UIWidget.Pivot.TopLeft:UIWidget.Pivot.Left;
        a.alignment=center?NGUIText.Alignment.Center:NGUIText.Alignment.Left;
        a.overflowMethod=UILabel.Overflow.ShrinkContent;
        a.fontSize=size;a.width=width;a.height=height;a.depth=30;
        a.text=text;a.color=Color.white;
        // NGUI keeps the previous bounds when changing the pivot. Anchor the final label.
        a.transform.localPosition=new Vector3(x-640,360-y,0);
        vrWidgets[key]=a;return a;
    }
    private void CreateVrBoard()
    {
        var p=InterfaceManager.GetPanel<Panel_OptionsMenu>();
        if(!p || !p.m_InteractionTypePopupList)throw new InvalidOperationException("options template not loaded");
        var source=p.m_InteractionTypePopupList;
        vrNameFont=source.m_LableName;
        vrValueFont=source.m_LableValue;
        vrHeaderFont=p.m_MainMenuItem_OptionsHeader.GetComponent<UILabel>();
        if(!vrHeaderFont)vrHeaderFont=vrNameFont;
        vrAtlas=source.m_ButtonIncrease.GetComponentInChildren<UISprite>(true).atlas;
        var owner=vrOwner.GetComponent<UIPanel>();
        var camera=NGUITools.FindCameraForLayer(vrOwner.gameObject.layer);
        if(!camera)throw new InvalidOperationException("no NGUI camera");
        vrSurface=new GameObject("TLDVR-Options"){layer=vrOwner.gameObject.layer};
        vrSurface.transform.SetParent(vrOwner,false);
        var t=vrSurface.transform;
        var plane=camera.WorldToViewportPoint(vrOwner.position).z;
        Vector3 Local(float x,float y)=>vrOwner.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(x,y,plane)));
        var size=Local(1,1)-Local(0,0);
        t.localPosition=Local(.5f,.5f);t.localScale=new Vector3(size.x/1280,size.y/720,1);
        var layer=vrSurface.AddComponent<UIPanel>();
        layer.depth=(owner?owner.depth:0)+40;
        VrSprite("bg","whiteSquare",640,360,1286,724,1,new Color(.017f,.018f,.022f,1f));
        VrSprite("brush","bg_texture1",386,393,912,775,2,new Color(.166f,.213f,.206f,1));
        VrSprite("vignette","vignetteFullscreen",640,360,1286,724,3,new Color(0,0,0,.74f));
        VrSprite("header","backHeader",157,80,254,175,5,Color.white);
        VrLabel("top",vrHeaderFont,VrNative("GAMEPLAY_Options","Options"),98,80,158,29);
        VrSprite("arrow","arrow_nav3",264,79,38,38,6,new Color(1,1,1,.6f));
        VrLabel("page",vrHeaderFont,"VR",289,80,240,29);
        VrLabel("help",p.m_OptionDescriptionLabel?p.m_OptionDescriptionLabel:vrNameFont,"",861,151,350,19,false,215);
        for(int id=5;id<=7;id++){
            int y=id==5?408:id==6?479:550;
            VrSprite("edge"+id,"menuButtonBack_outer",1036,y,360,78,12,Color.white);
            VrSprite("box"+id,"menuButtonBack_fill",1036,y,329,42,13,Color.black);
            VrLabel("button"+id,vrNameFont,"",1036,y,316,19,true);
        }
        VrLabel("notice",vrValueFont,"",572,674,665,18,true,54);
        void Footer(int id,int x,int width,string label){
            VrSprite("edge"+id,"menuButtonBack_outer",x,VrPreferences.FooterY,VrPreferences.FooterWidth(width),VrPreferences.FooterHeight,12,Color.white);
            VrSprite("box"+id,"menuButtonBack_fill",x,673,width,33,13,Color.black);
            VrLabel("button"+id,vrNameFont,label,x,674,width-14,16,true);
        }
        VrSprite("previousPage","arrow_nav2",564,80,45,45,22,Color.white);
        VrSprite("nextPage","arrow_nav3",716,80,45,45,22,Color.white);
        VrLabel("pageNumber",vrNameFont,"",640,80,86,20,true);
        Footer(2,156,204,vrWords.Upper(vrWords.Defaults));
        Footer(3,1026,162,vrWords.Upper(vrWords.Apply));
        Footer(4,1185,132,VrNative("GAMEPLAY_ButtonBack","Back"));
        for(int k=0;k<VrPreferences.Steps.Length;k++){
            VrLabel("key"+k,vrNameFont,vrWords.Upper(k>=11?ExtraLabel(k):k==10?ClassicControlText(vrWords.Tag).head:vrWords.Labels[k]),144,0,308,20);
            bool slider=vrDraft.IsSlider(k);
            VrLabel("value"+k,vrValueFont,"",slider?794:627,0,slider?98:232,20,true);
            if(!slider){
                VrSprite("less"+k,"arrow_nav2",487,0,45,45,22,Color.white);
                VrSprite("more"+k,"arrow_nav3",767,0,45,45,22,Color.white);
            }else{
                VrSprite("rail"+k,"progressbar_horizontal1",627,0,259,42,18,new Color(.7f,.7f,.7f,.8f));
                VrSprite("bar"+k,"whiteSquare_small",627,0,226,4,19,new Color(.42f,.42f,.42f,1));
                VrSprite("thumb"+k,"scrollbar_thumb",627,0,13,25,23,Color.white);
            }
        }
        LayoutVrRows();PaintVrOptions();
        LoggerInstance.Msg($"VR-OPTIONS native sz={size} layer={vrSurface.layer} depth={layer.depth} font={vrNameFont.fontSize} atlas={vrAtlas.name}");
    }
    private void LayoutVrRows()
    {
        vrRows=vrDraft.Rows(vrMore);
        for(int k=0;k<VrPreferences.Steps.Length;k++){
            int i=Array.IndexOf(vrRows,k);
            void Place(string name){
                if(!vrWidgets.TryGetValue(name+k,out var a))return;
                a.gameObject.SetActive(i>=0);
                if(i>=0)a.transform.localPosition=new Vector3(a.transform.localPosition.x,360-VrPreferences.First-i*VrPreferences.Pitch,0);
            }
            Place("key");Place("value");Place("more");Place("less");Place("rail");Place("bar");Place("thumb");
        }
        vrDrawDirty=true;
    }
    private void PaintVrOptions()
    {
        vrDrawDirty=false;
        int focus=vrDrag>=0?vrDrag:vrHover-10;
        foreach(int k in vrRows){
            bool hot=focus==k;
            vrWidgets["key"+k].color=hot?Color.white:new Color(.65f,.73f,.71f);
            var label=(UILabel)vrWidgets["value"+k];
            label.text=VrValue(k);
            if(vrDraft.IsSlider(k)){
                var h=vrWidgets["thumb"+k].transform;
                float f=(float)vrDraft.Index(k)/(VrPreferences.Steps[k].Length-1);
                h.localPosition=new Vector3(VrPreferences.Center-640+(f-.5f)*VrPreferences.Span,h.localPosition.y,0);
            }else{
                vrWidgets["less"+k].color=hot && vrX<551?Color.white:new Color(.75f,.75f,.75f);
                vrWidgets["more"+k].color=hot && vrX>=551?Color.white:new Color(.75f,.75f,.75f);
            }
        }
        var seat=VrStanceText();
        ((UILabel)vrWidgets["button5"]).text=seat[vrDraft.Seated?1:0];
        ((UILabel)vrWidgets["button6"]).text=seat[2]+(vrDraft.ReferenceMm>0?"  ·  "+vrWords.Distance((vrDraft.ReferenceMm+5)/10,vrImperial):"");
        var control=ClassicControlText(vrWords.Tag);
        ((UILabel)vrWidgets["button7"]).text=vrDraft.ViewOnly?control.classic:control.motion;
        ((UILabel)vrWidgets["pageNumber"]).text=vrMore?"2 / 2":"1 / 2";
        var disabled=new Color(.32f,.35f,.35f);
        vrWidgets["previousPage"].color=!vrMore?disabled:vrHover==9?Color.white:new Color(.8f,.8f,.8f);
        vrWidgets["nextPage"].color=vrMore?disabled:vrHover==8?Color.white:new Color(.8f,.8f,.8f);
        for(int id=2;id<=7;id++){
            bool hot=vrHover==id;
            vrWidgets["edge"+id].color=hot?Color.white:new Color(1,1,1,.55f);
            vrWidgets["button"+id].color=hot?Color.white:new Color(.80f,.80f,.80f);
        }
        PaintOptionsKey();
        ((UILabel)vrWidgets["help"]).text=focus==6 && _titleActive ? seat[4] : focus>=11?ExtraHelp(focus):focus==10?ClassicDescription(vrWords):focus>=0?vrWords.Hints[focus]:
            vrHover==7?control.help:vrHover is 5 or 6?seat[3]:vrHover==2?vrWords.ResetHelp:vrHover==4?vrWords.BackHelp:"";
        ((UILabel)vrWidgets["notice"]).text=vrHeightError?HudWords[VrLocale.Text.Floor]:vrSaveError?vrWords.Failed:
            vrDraft.ViewOnly!=viewOnly || (!_titleActive && vrDraft[6]!=VrRoom())?vrWords.Restart:vrPrefs.Same(vrDraft)?"":vrWords.Dirty;
    }
}
