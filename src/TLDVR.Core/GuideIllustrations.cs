#if !WINTERMUTE
using Il2Cpp;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using System.Runtime.InteropServices;
using Object=UnityEngine.Object;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One session-local atlas shared by both hands. The profile belongs to
    // the controller, not to the HMD (e.g. Index controllers with a Pimax).
    private Texture2D keyAtlas;
    private readonly UITexture[] keyImages=new UITexture[2];
    private readonly int[] keyColumns=new int[2];
    private readonly List<AsyncOperationHandle<Texture2D>> figureSources=new();
    private readonly UITexture[] figure=new UITexture[5];
    private bool guideWoman,figureFailed;
    private int figureRows;
    private UITexture GuideLayer(string name,int sizeX,int sizeY,int depth){
        var go=new GameObject(name){layer=guidePage.layer};
        go.transform.SetParent(guidePage.transform,false);
        var image=go.AddComponent<UITexture>();
        image.pivot=UIWidget.Pivot.Center;image.width=sizeX;image.height=sizeY;
        image.depth=depth;image.alpha=0;
        return image;
    }
    private int KeyColumn(bool right){
        string id="";
        try{
            if(HintPath(right?"/user/hand/right":"/user/hand/left",out var hand) &&
               HintProfile(hand,out var key) && key!=0 && HintProfileName(key,out var text) && text!=IntPtr.Zero)
                id=Marshal.PtrToStringAnsi(text)??"";
        }catch{}
        if(id.Contains("index_controller"))return 1;
        if(id.Contains("vive_controller"))return 3;
        if(id.Contains("motion_controller") || id.Contains("odyssey_controller") || id.Contains("reverb_g2"))return 2;
        if(id.Contains("touch_controller") || id.Contains("mixed_reality_controller"))return 0;
        return -1;
    }
    private void StartIllustrations(){
        try{
            keyAtlas=TrailSign(12);
            for(int i=0;i<2;i++){
                var image=keyImages[i]=GuideLayer(i==0?"Left control":"Right control",150,195,6);
                image.mainTexture=keyAtlas;
                image.transform.localScale=new Vector3(i==0?-1:1,1,1);
            }
        }catch(Exception e){LoggerInstance.Warning("Guide controls: "+e.Message);}
        try{
            guideWoman=PlayerManager.m_VoicePersona==VoicePersona.Female;
            // Addressables use short primary keys for inventory clothing.
            // Full .png internal IDs are not valid lookup keys.
            foreach(var key in new[]{"PaperDoll_Fullbody","CLTH_LEG_BlueJeans","CLTH_SHO_Hiking_boots","CLTH_TOR_Mackinaw_Jacket"})
                figureSources.Add(Addressables.LoadAssetAsync<Texture2D>(key+(guideWoman?"_F":"")));
        }catch(Exception e){FigureFallback(e);}
    }
    private void KeyCue(int slot,int row,float alpha){
        var image=keyImages[slot];
        int col=keyColumns[slot];
        var fallback=guideFallback[slot];
        if(!image || col<0){
            if(image)image.alpha=0;
            fallback.alpha=alpha;
            if(alpha>0){
                fallback.text=row==1?guideWords[47]:row==2?guideWords[48]:slot==0?"↑ ↓":"← →";
                fallback.transform.localPosition=new Vector3((slot==0?-1:1)*327,-111,0);
            }
            return;
        }
        fallback.alpha=0;
        image.uvRect=new Rect(col*.25f,(5-row)/6f,.25f,1f/6f);
        image.transform.localPosition=new Vector3((slot==0?-1:1)*(shownPage==0?362:306),shownPage==0?-144:-102,0);
        image.alpha=alpha;
    }
    private void FigureFallback(Exception e){
        if(!figureFailed)LoggerInstance.Warning("Guide paper doll: "+e.Message);
        figureFailed=true;
        foreach(var part in figure)if(part)part.alpha=0;
    }
    private void ReleaseIllustrations(){
        if(keyAtlas)Object.Destroy(keyAtlas);
        keyAtlas=null;
        Array.Clear(keyImages,0,keyImages.Length);
        foreach(var part in figure)if(part && part.mainTexture)Object.Destroy(part.mainTexture);
        Array.Clear(figure,0,figure.Length);
        foreach(var h in figureSources)try{if(h.IsValid())Addressables.Release<Texture2D>(h);}catch{}
        figureSources.Clear();figureFailed=false;figureRows=0;
    }

    // Flatten the four original inventory layers once, entirely in memory.
    // Split on the inside sleeve edge and overlap at the two rotating joints.
    // No files are extracted and the source textures stay read-only.
    private void BuildFigure(){
        if(figureFailed || figureRows!=0 || figureSources.Count!=4 || figureSources.Any(h=>!h.IsDone))return;
        const int W=256,H=512;
        var last=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        Texture2D reader=null;
        try{
            reader=new Texture2D(W,H,TextureFormat.RGBA32,false);
            var paint=new Color32[W*H];
            foreach(var h in figureSources){
                if(!h.Result)throw new InvalidOperationException("missing inventory layer "+figureSources.IndexOf(h));
                Graphics.Blit(h.Result,rt);
                RenderTexture.active=rt;
                reader.ReadPixels(new Rect(0,0,W,H),0,0,false);
                var buf=reader.GetPixels32().AsSpan();
                for(int i=0;i<paint.Length;i++){
                    var a=buf[i];if(a.a==0)continue;
                    var b=paint[i];
                    int sa=255*a.a,sb=(255-a.a)*b.a,total=sa+sb;
                    paint[i]=new Color32((byte)((sa*a.r+sb*b.r)/total),(byte)((sa*a.g+sb*b.g)/total),
                        (byte)((sa*a.b+sb*b.b)/total),(byte)((total+127)/255));
                }
            }
            int top=guideWoman?119:99,elbow=guideWoman?196:183;
            for(int part=0;part<5;part++){
                var pixels=new Color32[W*H];
                int sign=part>=3?1:-1;
                for(int i=0;i<pixels.Length;i++){
                    int y=H-1-i/W,x=i%W-128;
                    if(paint[i].a==0)continue;
                    int d=Math.Abs(x);
                    float seam=Mathf.Lerp(50,62,Mathf.InverseLerp(top+23,elbow,y))+(guideWoman?-4:0);
                    if(part==0){
                        if(y<top-12 || y>elbow+114 || d<=seam+1)pixels[i]=paint[i];
                    }else if(x*sign>seam-8 && y>=top-12 && y<elbow+114 &&
                             ((part&1)==1?y<=elbow+11:y>=elbow-11)){
                        // Don't pick up the outside edge of the trousers.
                        if(y<elbow+6 || d>=Mathf.Lerp(61,74,Mathf.InverseLerp(elbow,elbow+55,y)))
                            pixels[i]=paint[i];
                    }
                }
                var image=figure[part]=GuideLayer("Inventory layer "+part,192,384,part==0?4:(part&1)==1?5:7);
                var map=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                image.mainTexture=map;map.SetPixels32(pixels);map.Apply(false,true);
            }
            figureRows=5;
            LoggerInstance.Msg("Survival guide inventory "+(guideWoman?"Astrid":"Mackenzie")+" controls "+keyColumns[0]+"/"+keyColumns[1]);
        }finally{
            RenderTexture.active=last;
            RenderTexture.ReleaseTemporary(rt);
            if(reader)Object.Destroy(reader);
        }
    }

    private void GuideFigure(int page,float t,float visibility){
        bool active=page is 0 or 1 or 4 or 7 or 9 or 10;
        if(!active || figureFailed){
            foreach(var p in figure)if(p)p.alpha=0;
            return;
        }
        BuildFigure();
        if(figureRows==0)return;
        Vector3 centre=new(0,page==0?-102:-94,0);
        float k=page==0?.63f:.75f;
        void Pose(int index,Vector3 original,Vector3 target,Quaternion r){
            var image=figure[index];
            image.alpha=visibility;
            image.transform.localScale=Vector3.one*(k/.75f);
            image.transform.localRotation=r;
            image.transform.localPosition=centre+k*(target-r*original);
        }
        Pose(0,Vector3.zero,Vector3.zero,Quaternion.identity);
        for(int side=-1;side<=1;side+=2){
            int index=side<0?1:3;
            Vector3 shoulder=new(side*53,guideWoman?126:147,0);
            Vector3 elbow=new(side*78,guideWoman?60:73,0);
            Vector3 palm=new(side*86,guideWoman?-29:-14,0);
            // Joint rotations in the inventory figure's own plane. The handle
            // and hand share one endpoint in both directions of travel.
            float arm=0,fore=0;
            bool pack=page==4 && side>0,axe=page==9 && side<0,light=page==10 && side>0;
            if(pack){arm=Mathf.Lerp(50,34,t);fore=Mathf.Lerp(-142,-44,t)+Mathf.Sin(t*Mathf.PI)*8;}
            if(axe){arm=Mathf.Lerp(55,39,t);fore=Mathf.Lerp(-133,-20,t);}
            if(light){arm=Mathf.Lerp(37,51,t);fore=Mathf.Lerp(-113,-42,t);}
            if(page==7 && side<0){arm=13;fore=Mathf.Lerp(-36,-99,t);}
            var upper=Quaternion.Euler(0,0,arm*side);
            var lower=Quaternion.Euler(0,0,fore*side);
            var hinge=shoulder+upper*(elbow-shoulder);
            Pose(index,shoulder,shoulder,upper);
            Pose(index+1,elbow,hinge,lower);
            if(pack || axe || light || (page==7 && side<0)){
                var tip=centre+k*(hinge+lower*(palm-elbow));
                var angle=pack?10*(1-t):axe?Mathf.Lerp(-187,-27,t):light?16:0;
                var r=Quaternion.Euler(0,0,angle);
                float scale=axe?.91f:pack?.93f:light?.77f:1;
                guideMotion.transform.localScale=Vector3.one*scale;
                guideMotion.transform.localRotation=r;
                guideMotion.transform.localPosition=tip+r*(Vector3.up*(pack?-58:axe?16:light?6:0)*scale);
            }
        }
    }
}
#endif
