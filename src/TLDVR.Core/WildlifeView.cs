using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Do not disable native culling, enable renderers directly or change
    // distance settings on a prefab. Only lend the visible range to a
    // native LOD decision for a live animal actually in either XR eye.
    private const float NearbyWildlifeRange=100f;
    private bool wildlifeInstalled,wildlifeFault;
    private int wildlifeFrame=-1;
    private Camera wildlifeCamera;
    private Matrix4x4 wildlifeLeft,wildlifeRight;
    private Vector3 wildlifeOrigin;

    private void InstallWildlifeView()
    {
        if(wildlifeInstalled)return;
        wildlifeInstalled=true;
        try
        {
            _harmony.Patch(AccessTools.Method(typeof(BaseAi),"MaybeImposter",Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(BeforeWildlifeView)),
                finalizer:new HarmonyMethod(typeof(CoreMod),nameof(AfterWildlifeView)));
        }
        catch(Exception ex){DisableWildlifeView(ex);}
    }

    private void DisableWildlifeView(Exception ex)
    {
        if(wildlifeFault)return;
        wildlifeFault=true;
        try{LoggerInstance.Warning("VR wildlife view unavailable: "+ex.Message);}catch{}
    }

    private static bool InsideWildlifeEye(in Matrix4x4 m,Vector4 point,float radius)
    {
        var p=m*point;
        if(!(p.w>.05f))return false;
        return WildlifeEdge.Touches(p.w+p.x,m.m30+m.m00,m.m31+m.m01,m.m32+m.m02,radius) &&
            WildlifeEdge.Touches(p.w-p.x,m.m30-m.m00,m.m31-m.m01,m.m32-m.m02,radius) &&
            WildlifeEdge.Touches(p.w+p.y,m.m30+m.m10,m.m31+m.m11,m.m32+m.m12,radius) &&
            WildlifeEdge.Touches(p.w-p.y,m.m30-m.m10,m.m31-m.m11,m.m32-m.m12,radius);
    }

    private bool VisibleInHeadset(BaseAi animal,float cutoff,float limit)
    {
        var cam=_xrWorldCamera;
        if(!cam || !cam.isActiveAndEnabled || !cam.stereoEnabled)return false;
        int now=Time.frameCount;
        if(now!=wildlifeFrame || cam!=wildlifeCamera)
        {
            wildlifeOrigin=cam.transform.position;
            wildlifeLeft=cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left)*
                cam.GetStereoViewMatrix(Camera.StereoscopicEye.Left);
            wildlifeRight=cam.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right)*
                cam.GetStereoViewMatrix(Camera.StereoscopicEye.Right);
            wildlifeCamera=cam;
            wildlifeFrame=now;
        }
        var p=animal.transform.position;
        float d=(p-wildlifeOrigin).sqrMagnitude;
        if(d<=cutoff*cutoff || d>=limit*limit)return false;
        // The root often leaves an eye several frames before the snout.
#if !WINTERMUTE
        bool large=animal.BaseDeer;
#else
        bool large=animal.m_AiSubType==AiSubType.Stag;
#endif
        float radius=large?.87f:.58f;
        p.y+=large?.86f:.56f;
        var axis=animal.transform.forward*(large?.67f:.55f);
        for(int i=0;i<3;i++){
            Vector4 point=p+(i==0?Vector3.zero:i==1?axis:-axis);
            point.w=1;
            if(InsideWildlifeEye(wildlifeLeft,point,radius) || InsideWildlifeEye(wildlifeRight,point,radius))return true;
        }
        return false;
    }

    private static void BeforeWildlifeView(BaseAi __instance,out float __state)
    {
        __state=0f;
        var c=Instance;
        if(c==null || c.wildlifeFault || !c._sessionStarted || !c._sessionFocused ||
            c._titleActive || c.afterLife || c._p5LoadingPresentationActive)return;
        try
        {
            if(!__instance || !__instance.gameObject.activeInHierarchy || __instance.m_CurrentHP<=0 ||
#if !WINTERMUTE
                (!__instance.BaseDeer && !__instance.NormalWolf))return;
#else
                (__instance.m_AiSubType!=AiSubType.Stag && (__instance.m_AiSubType!=AiSubType.Wolf || __instance.IsTimberwolf())))return;
#endif
            float old=__instance.m_ImposterDistanceOffScreen;
            float visible=Mathf.Min(NearbyWildlifeRange,__instance.m_ImposterDistanceOnScreen);
            if(!(old>0 && old<visible) || !c.VisibleInHeadset(__instance,old,visible))return;
            __state=old;
            __instance.m_ImposterDistanceOffScreen=visible;
        }
        catch(Exception ex){c.DisableWildlifeView(ex);}
    }

    private static Exception AfterWildlifeView(BaseAi __instance,float __state,Exception __exception)
    {
        try { if(__state>0 && __instance)__instance.m_ImposterDistanceOffScreen=__state; }
        catch(Exception ex){Instance?.DisableWildlifeView(ex);}
        return __exception;
    }
}
