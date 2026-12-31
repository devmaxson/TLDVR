using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private GameObject looseWrap;
    private Mesh wrapPreview;
    private Material gauze;
    private Il2CppStructArray<Vector3> previewPoints;
    private bool guideFault;
    private void HideWrapCue(){
        if(looseWrap)looseWrap.SetActive(false);
    }
    private void RemoveWrapCue(){
        HideWrapCue();
        if(looseWrap)Object.Destroy(looseWrap);
        if(wrapPreview)Object.Destroy(wrapPreview);
        if(gauze)Object.Destroy(gauze);
        looseWrap=null;gauze=null;wrapPreview=null;previewPoints=null;
    }
    private void DrawWrapCue(Vector3 wrist,Vector3 axis,Vector3 u,Vector3 v,float radius,Vector3 roll){
        if(guideFault || !_xrWorldCamera)return;
        try{
            if(!wrap.Active && (roll-wrist).sqrMagnitude>.43f*.43f){HideWrapCue();return;}
            if(!wrapPreview){
                var shader=TitleRoom.PresentationShader;
                if(!shader || !shader.isSupported)return;
                Material Ink(){
                    var ink=new Material(shader){renderQueue=3060};
                    ink.SetFloat("_Kind",37);ink.SetFloat("_Src",5);ink.SetFloat("_Dst",10);
                    ink.SetFloat("_Test",4);ink.SetFloat("_Write",0);ink.SetFloat("_Faces",0);
                    return ink;
                }
                wrapPreview=new Mesh{name="Bandage guide"};wrapPreview.MarkDynamic();
                previewPoints=new Il2CppStructArray<Vector3>(2*(ClothSteps+1));
                var uv=new Vector2[previewPoints.Length];
                var strip=new int[ClothSteps*6];
                for(int i=0;i<=ClothSteps;i++){
                    int a=i*2,b=i*6;
                    float t=i*BandageTurns.Revolutions/ClothSteps;
                    uv[a]=new Vector2(0,t);uv[a+1]=new Vector2(1,t);
                    if(i==ClothSteps)break;
                    strip[b]=a;strip[b+1]=a+1;strip[b+2]=a+2;strip[b+3]=a+1;strip[b+4]=a+3;strip[b+5]=a+2;
                }
                wrapPreview.vertices=previewPoints;wrapPreview.uv=uv;wrapPreview.triangles=strip;
                wrapPreview.bounds=new Bounds(Vector3.zero,Vector3.one);
                looseWrap=new GameObject("TLDVR-SleevePreview"){layer=MotionHandsLayer};
                looseWrap.AddComponent<MeshFilter>().sharedMesh=wrapPreview;
                looseWrap.AddComponent<MeshRenderer>().sharedMaterial=gauze=Ink();
            }
            float turns=wrap.Progress*BandageTurns.Revolutions;
            float radiusNow=wrap.Active?ClothRadius(wrapDistance+turns*.021f,turns):radius;
            float tail=BandageTurns.ContactAngle(wrap.Angle,radiusNow,Vector3.ProjectOnPlane(roll-wrist,axis).magnitude);
            float start=wrap.Active?wrapDistance:.078f;
            for(int i=0;i<=ClothSteps;i++){
                float f=BandageTurns.Revolutions*i/ClothSteps;
                float phi=wrap.Phase+Mathf.Sign(wrap.Angle)*Mathf.PI*2*f;
                var ray=u*Mathf.Cos(phi)+v*Mathf.Sin(phi);
                for(int k=0;k<2;k++){
                    float along=start+f*.021f+(k==0?-.0104f:.0104f);
                    float r=wrap.Active?ClothRadius(along,f):radius+.005f;
                    previewPoints[2*i+k]=axis*along+ray*(r+.0012f);
                }
            }
            wrapPreview.vertices=previewPoints;
            looseWrap.transform.position=wrist;
            gauze.SetVector("_Surface",new Vector4(Mathf.Abs(tail)/(2*Mathf.PI),wrap.Active?.79f:.74f+.26f*Mathf.Sin(Time.unscaledTime*5),0,0));
            looseWrap.SetActive(true);
        }catch(Exception ex){guideFault=true;RemoveWrapCue();LoggerInstance.Warning("Optional bandage preview: "+ex.Message);}
    }
}
