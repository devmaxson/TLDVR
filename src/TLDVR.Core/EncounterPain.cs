using System;
using UnityEngine;
using Il2Cpp;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private float _passingPainUntil, _painTint;
    private int _lastAttackHp=-1;
    private const float HitDuration=.68f;
    private float _impactUntil, _lastRange, _returnRange;
    private BaseAi _impactActor;
    // The long animations don't necessarily drive the native camera's pain
    // scalar. Accent the approach of the visible head/forelimbs, never write
    // condition, time, hit state or the game's camera effects.
    private void ObserveContact(BaseAi actor, Vector3 shift)
    {
        if(_xrWorldCamera==null || !_encounterAttached || _fallWolf)return;
        var target=_xrWorldCamera.transform.position-Vector3.up*(_fallMoose ? 0f:.21f)-shift;
        var range=Vector3.Distance(actor.m_GameObject_Mouth?.transform?.position ?? actor.GetEyePos(),target);
        if(_frontA!=null)range=Mathf.Min(range,Vector3.Distance(_frontA.position,target));
        if(_frontB!=null)range=Mathf.Min(range,Vector3.Distance(_frontB.position,target));
        if(actor!=_impactActor){_impactActor=actor;_lastRange=_returnRange=2f;}
        if(range<(_fallMoose?1.35f:1.12f) && range<_lastRange && _returnRange-range>.105f && Time.unscaledTime>=_impactUntil)
        {
            _impactUntil=Time.unscaledTime+HitDuration;
            _returnRange=range;
        }
        if(range>_lastRange)_returnRange=Mathf.Max(_returnRange,range);
        else if(Time.unscaledTime<_impactUntil)_returnRange=Mathf.Min(_returnRange,range);
        _lastRange=range;
    }
    private GameObject _painEdge;
    private Material _painMaterial;
    private Texture2D _painMask;
    private bool _painFault;

    private GameObject _blinkQuad;
    private Material _blinkMaterial;
    private bool _blinkFault;

    private void ReleaseBlink()
    {
        if(_blinkQuad!=null){_blinkQuad.SetActive(false);Object.Destroy(_blinkQuad);}
        if(_blinkMaterial!=null)Object.Destroy(_blinkMaterial);
        _blinkQuad=null;_blinkMaterial=null;
    }

    private bool KnownEncounterFade => _fallWolf || _fallBear || _fallMoose || _fallFeline;

    private static float EncounterOpacity(UISprite layer)
    {
        if(layer==null || !layer.enabled || !layer.gameObject.activeInHierarchy ||
            layer.alpha<=0f || layer.transform.parent==null)return 0f;
        return Mathf.Clamp01(layer.finalAlpha);
    }

    // A native struggle can hand off to daze between the HUD pass and submission.
    // While the game's own fade is fully closed, a reparented or momentarily
    // disabled HUD sprite must not expose the scene for a single stereo frame.
    private void CheckEncounterFadeBeforeRender()
    {
        if (!KnownEncounterFade || _fallOwner==null || _struggleView==null || _blinkFault) return;
        try
        {
            if (CameraFade.CurrentAlpha<.999f || (_blinkQuad!=null && _blinkQuad.activeInHierarchy &&
                _blinkMaterial!=null && _blinkMaterial.color.a>=.999f)) return;
            ProjectBlink(null,null,true);
        }
        catch(Exception ex)
        {
            _blinkFault=true;
            ReleaseBlink();
            LoggerInstance.Warning("Encounter fade handed back to native HUD. "+ex.Message);
        }
    }

    private bool ProjectBlink(UISprite system,UISprite blink,bool closed=false)
    {
        if(_blinkFault)return false;
        try
        {
            var cam=_xrWorldCamera;
            if((!closed && system==null && blink==null) || cam==null){ReleaseBlink();return false;}
            // Both native layers are black. Compose opacity before moving
            // either sprite so the handoff cannot expose a second moving edge.
            float alpha=closed?1f:1f-(1f-EncounterOpacity(system))*(1f-EncounterOpacity(blink));
            if(alpha<=0f ||
                !TryGetStereoUnionProjection(cam,out var fov,out var aspect))
            {
                if(_blinkQuad!=null)_blinkQuad.SetActive(false);
                return false;
            }
            if(_blinkQuad==null)
            {
                ReleaseBlink();
                _blinkQuad=GameObject.CreatePrimitive(PrimitiveType.Quad);
                _blinkQuad.name="TLDVR Recovery blink";
                _blinkQuad.layer=VrUiLayer;
                var collider=_blinkQuad.GetComponent<Collider>();
                if(collider!=null){collider.enabled=false;Object.Destroy(collider);}
                _blinkMaterial=new Material(Shader.Find("UI/Default"))
                    {hideFlags=HideFlags.DontSave,mainTexture=Texture2D.whiteTexture};
                SetMaterialAlwaysOnTop(_blinkMaterial);
                _blinkMaterial.renderQueue=4050;
                _blinkQuad.GetComponent<MeshRenderer>().sharedMaterial=_blinkMaterial;
            }
            var t=_blinkQuad.transform;
            if(t.parent!=cam.transform)t.SetParent(cam.transform,false);
            float d=Mathf.Max(.22f,2*cam.nearClipPlane);
            t.localPosition=Vector3.forward*d;
            t.localRotation=Quaternion.identity;
            float h=2*d*Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
            t.localScale=new Vector3(h*aspect+Mathf.Abs(cam.stereoSeparation)+.18f,h+.16f,1);
            _blinkMaterial.color=new Color(0,0,0,alpha);
            _blinkQuad.SetActive(true);
            return true;
        }
        catch(Exception ex)
        {
            _blinkFault=true;
            ReleaseBlink();
            LoggerInstance.Warning("Recovery blink reverted to native layer. "+ex.Message);
            return false;
        }
    }

    private static void RecordPassHealth(out int __state)
    {
        __state=-1;
        try { __state=GameManager.GetConditionComponent().GetConditionValueForInterfaceDisplay(); }
        catch { }
    }

    private static void PassingVisualWindow(int __state)
    {
        try
        {
            var vr=Instance;
            if(vr==null || !vr._sessionStarted)return;
            vr._passingPainUntil=Time.unscaledTime+3.5f;
            if(__state>0 && GameManager.GetConditionComponent().GetConditionValueForInterfaceDisplay()<__state)
                vr._impactUntil=Time.unscaledTime+HitDuration;
        }catch { } // Only the local player's pain signal drives the effect.
    }

    private void ClearPainEdge()
    {
        if(_painEdge!=null)Object.Destroy(_painEdge);
        if(_painMaterial!=null)Object.Destroy(_painMaterial);
        if(_painMask!=null)Object.Destroy(_painMask);
        _painEdge=null;_painMaterial=null;_painMask=null;_painTint=0;
    }

    // Max-composite the native pulse and visual contact, no extra damage,
    // extra camera shake, full-screen colour wash or changes to post processing.
    private void ShowEncounterPain(bool active)
    {
        if(_painFault)return;
        try
        {
            if(active)_passingPainUntil=Time.unscaledTime+1.45f;
            var cam=_xrWorldCamera;
            // Keep the native stun visible after the paired animation is gone.
            // Neither the HMD orientation nor the user's focus is manipulated.
            var stunned=GameManager.GetPlayerStunnedComponent();
            bool recovering=stunned!=null && stunned.IsStunned();
            if(cam==null || !_sessionFocused || (!recovering && Time.unscaledTime>=_passingPainUntil))
            {
                _lastAttackHp=-1;
                if(_painEdge!=null)ClearPainEdge();
                return;
            }
            float pulse=Mathf.Clamp01(GameManager.GetCameraStatusEffects()?.m_PainAmount??0f);
            if(!active){_impactActor=null;_lastAttackHp=-1;}
            else if(GameManager.GetConditionComponent() is { } hp)
            {
                int current=hp.GetConditionValueForInterfaceDisplay();
                if(_lastAttackHp>current && Time.unscaledTime>=_impactUntil-.18f)
                    _impactUntil=Time.unscaledTime+HitDuration;
                _lastAttackHp=current;
            }
            float recovery=recovering?.08f+.19f*Mathf.Clamp01(stunned.m_BlurFraction):0f;
            float contact=Mathf.Clamp01((_impactUntil-Time.unscaledTime)/HitDuration);
            _painTint=Mathf.Max(recovery,Mathf.Max(pulse*.82f,.78f*Mathf.SmoothStep(0f,1f,contact)));
            if(_painTint<.004f)
            {
                if(_painEdge!=null)_painEdge.SetActive(false);
                return;
            }
            if(_painEdge==null)
            {
                _painMask=new Texture2D(128,128,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
                var pixels=new Color[128*128];
                for(int y=0;y<128;y++)for(int x=0;x<128;x++)
                {
                    float r=Vector2.Distance(new Vector2(x,y),new Vector2(63.5f,63.5f))/63f;
                    pixels[y*128+x]=new Color(1f,1f,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.235f,.82f,r)));
                }
                _painMask.SetPixels(pixels);_painMask.Apply(false,true);
                _painEdge=GameObject.CreatePrimitive(PrimitiveType.Quad);
                _painEdge.name="TLDVR Native pain";
                _painEdge.layer=VrUiLayer;
                var collider=_painEdge.GetComponent<Collider>();
                if(collider!=null){collider.enabled=false;Object.Destroy(collider);}
                _painMaterial=new Material(Shader.Find("UI/Default")){mainTexture=_painMask,hideFlags=HideFlags.DontSave};
                SetMaterialAlwaysOnTop(_painMaterial);
                _painMaterial.renderQueue=3995;
                _painEdge.GetComponent<MeshRenderer>().sharedMaterial=_painMaterial;
            }
            if(!TryGetStereoUnionProjection(cam,out var fov,out var aspect)){_painEdge.SetActive(false);return;}
            _painEdge.SetActive(true);
            _painMaterial.color=new Color(.69f,.035f,.023f,_painTint);
            float distance=Mathf.Max(.45f,cam.nearClipPlane*2);
            var view=cam.transform;
            var t=_painEdge.transform;
            t.SetPositionAndRotation(view.position+view.forward*distance,view.rotation);
            float h=2f*distance*Mathf.Tan(.5f*fov*Mathf.Deg2Rad);
            t.localScale=new Vector3(h*aspect+Mathf.Abs(cam.stereoSeparation)+.04f,h+.035f,1);
        }
        catch(Exception e)
        {
            _painFault=true;
            ClearPainEdge();
            LoggerInstance.Warning("Encounter pain cue unavailable. "+e.Message);
        }
    }
}
