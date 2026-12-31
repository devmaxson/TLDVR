using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // The desktop gun and the hands share one authored lens, with a much
    // narrower field than the world lens. Do not send the shoulder, sleeve
    // ends or the back of the hand through the OpenXR near plane.
    private Camera armsPass;
    private GameObject armsLayer;
    private RenderTexture armsImage;
    private Material armsMaterial;
    private float armsLast;
    private float revolverRest;
    private bool armsFault;
    private int armsFrame=-1;
    private void PresentClassicArms(){
        if(armsFrame==Time.frameCount && armsLayer && armsLayer.activeSelf && _xrWeaponCamera && armsImage && armsImage.IsCreated())
            _xrWeaponCamera.cullingMask=1<<VrUiLayer;
        else if(armsLayer && armsLayer.activeSelf)HideClassicArms();
    }
    private void HideClassicArms()
    {
        armsFrame=-1;
        revolverRest=0;
        if(armsLayer && armsLayer.activeSelf)armsLayer.SetActive(false);
        if(armsPass && armsPass.enabled)armsPass.enabled=false;
        if(_xrWeaponCamera && _weaponCamera && viewOnly && _xrWeaponCamera.cullingMask==(1<<VrUiLayer))
            _xrWeaponCamera.cullingMask=_weaponCamera.cullingMask | (1<<VrUiLayer);
    }
    private void ReleaseClassicArms()
    {
        try {
            HideClassicArms();
            if(armsPass){armsPass.targetTexture=null;Object.Destroy(armsPass.gameObject);}
            if(armsLayer)Object.Destroy(armsLayer);
            if(armsMaterial)Object.Destroy(armsMaterial);
            if(armsImage){armsImage.Release();Object.Destroy(armsImage);}
        }catch{}
        armsLayer=null;armsPass=null;armsMaterial=null;armsImage=null;armsLast=0;
    }
    private void FaultClassicArms(){armsFault=true;ReleaseClassicArms();}

    private void ClassicArms()
    {
        if(armsFault)return;
        armsFrame=-1;
        var source=_weaponCamera;
        var output=_xrWeaponCamera;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!_titleActive && !_p5LoadingPresentationActive && !afterLife && !classicFight &&
            _sessionFocused && source && output && output!=source && output.enabled && pm &&
            !pm.IsInspectModeActive() && source.cullingMask==(1<<23))
        {
            var item=pm.m_ItemInHands;
            if(item && (item.m_GunItem || item.m_KeroseneLampItem))
                armsLast=Time.unscaledTime+1f;
            else if(item || Time.unscaledTime>=armsLast){armsLast=0;HideClassicArms();return;}
        }else{armsLast=0;HideClassicArms();return;}

        if(!armsPass || !armsImage || !armsLayer || !armsMaterial){
            float until=armsLast;
            ReleaseClassicArms();
            armsLast=until;
            var shader=Shader.Find("UI/Default")??Shader.Find("Unlit/Transparent");
            if(!shader){FaultClassicArms();return;}
            armsImage=new RenderTexture(1600,1344,24,RenderTextureFormat.ARGB32){name="TLDVR-FirstPerson"};
            if(!armsImage.Create()){FaultClassicArms();return;}
            armsPass=new GameObject("TLDVR-FirstPerson").AddComponent<Camera>();
            armsPass.enabled=false;
            armsLayer=GameObject.CreatePrimitive(PrimitiveType.Quad);
            armsLayer.name="TLDVR-FirstPerson-Layer";
            armsLayer.layer=VrUiLayer;
            var col=armsLayer.GetComponent<Collider>();
            if(col){col.enabled=false;Object.Destroy(col);}
            armsMaterial=new Material(shader){mainTexture=armsImage,renderQueue=3500};
            armsMaterial.SetVector("_TextureSampleAdd",Vector4.zero);
            armsMaterial.SetInt("unity_GUIZTestMode",8);
            armsLayer.GetComponent<MeshRenderer>().sharedMaterial=armsMaterial;
        }
        if(!armsImage.IsCreated() && !armsImage.Create()){FaultClassicArms();return;}
        var p=source.transform.position;
        var rot=source.transform.rotation;
        var fov=source.fieldOfView;
        armsPass.transform.SetPositionAndRotation(p,rot);

        // Keep the original camera's current rendering path. Sample before
        // the next animation step, while props and skin still agree, and
        // reset the copied view before drawing into our own isolated target.
        armsPass.CopyFrom(source);
        armsPass.enabled=false;
        armsPass.stereoTargetEye=StereoTargetEyeMask.None;
        armsPass.targetTexture=armsImage;
        armsPass.ResetWorldToCameraMatrix();
        armsPass.clearFlags=CameraClearFlags.SolidColor;
        armsPass.backgroundColor=Color.clear;
        armsPass.cullingMask=source.cullingMask;
        armsPass.aspect=armsImage.width/(float)armsImage.height;
        // Extend the source aperture so no desktop rectangle cuts the sleeves.
        float sight=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(13f,34f,fov));
        bool lamp=pm.m_ItemInHands && pm.m_ItemInHands.m_KeroseneLampItem;
        float gain=lamp ? 1.24f : Mathf.Lerp(.64f,.455f,sight)/Mathf.Tan(Mathf.Clamp(fov,10,90)*Mathf.Deg2Rad*.5f);
        const float span=1.83f;
        armsPass.fieldOfView=2f*Mathf.Rad2Deg*Mathf.Atan(span/gain);
        armsPass.ResetProjectionMatrix();
        var previous=RenderTexture.active;
        try{armsPass.Render();}
        finally{RenderTexture.active=previous;}
        float distance=Mathf.Lerp(.95f,7f,sight);
        float height=distance*span*2;
        // The unzoomed revolver starts at the right edge of the desktop
        // lens. In the left eye only the barrel was visible. Reframe the
        // whole hand and weapon together. The revolver keeps its regular
        // FOV while aiming, so use the native aiming state for this blend.
        var gun=pm.m_ItemInHands?.m_GunItem;
        bool revolver=gun && gun.m_GunType==GunType.Revolver;
        if(revolver){
            float rest=gun.IsAiming()?0f:1f;
            revolverRest=Mathf.MoveTowards(revolverRest,rest,Time.unscaledDeltaTime*7f);
        }else if(pm.m_ItemInHands)revolverRest=0;
        var offset=new Vector3(-.42f*revolverRest,0,1)*distance;
        armsLayer.transform.SetPositionAndRotation(p+rot*offset,rot);
        armsLayer.transform.localScale=new Vector3(height*armsPass.aspect,height,1);
        if(!armsLayer.activeSelf)armsLayer.SetActive(true);
        armsFrame=Time.frameCount;
    }
}
