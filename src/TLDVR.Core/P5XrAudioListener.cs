using HarmonyLib;
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private readonly Dictionary<IntPtr,AkAudioListener> _p5AudioListeners=new();
    private bool _xrAudioPending=true;
    private float _xrAudioCheck;
    private int _xrAudioReports;
    private bool RealXrAudio() => _sessionStarted && _sessionFocused &&
        !(Environment.GetEnvironmentVariable("XR_RUNTIME_JSON")??"").Contains("simulator",StringComparison.OrdinalIgnoreCase);
    // Keep only the real game's focus path awake while the headset owns input.
    // Time scaling, mixer sliders, devices and player-requested pauses stay native.
    private static void PreserveP5AudioFocus(ref bool __0){
        var mod=Instance;
        if(mod==null||!mod.RealXrAudio())return;
        if(!__0){__0=true;mod._xrAudioPending=true;}
    }
    private void CheckP5Audio(){
        if(P5OutputProbe.Results.TryDequeue(out var result))LoggerInstance.Msg("P5-XR-OUTPUT "+result);
        if(_sessionStarted && _sessionFocused && (_titleActive ? audioStarted : !string.IsNullOrEmpty(_p1CurrentGameplayScene))){
            try{ P5OutputProbe.Begin(_titleActive); }catch(Exception e){LoggerInstance.Warning("Optional output check: "+e.Message);}
        }
        if(!_sessionFocused||!_sessionStarted||Time.unscaledTime<_xrAudioCheck||(!_xrAudioPending&&_xrAudioReports>=3))return;
        _xrAudioCheck=Time.unscaledTime+5f;
        try{
            if(!AkSoundEngine.IsInitialized())return;
            bool lost=GameManager.m_PausedWhenFocusLost;
            var resume="unchanged";
            if(_xrAudioPending && RealXrAudio()){
                if(lost && GameAudioManager.AudioIsPaused() && Time.timeScale>0f)GameAudioManager.UnPauseAudio();
                resume=AkSoundEngine.WakeupFromSuspend().ToString();
            }
            _xrAudioPending=false;
            var channels=AkSoundEngine.GetSpeakerConfiguration();
            if(++_xrAudioReports<=8)LoggerInstance.Msg($"P5-XR-AUDIO channels={channels?.uNumChannels} desktop={Application.isFocused} paused={GameAudioManager.AudioIsPaused()} lostFocus={lost} wake={resume} defaultListeners={_p5AudioListeners.Count}");
        }catch(Exception e){_xrAudioPending=false;_xrAudioReports=9;LoggerInstance.Warning("P5-XR-AUDIO optional focus check: "+e.Message);}
    }
    private void InstallP5XrAudioListener()
    {
        // Installed AkGameObj.SetPosition calls these virtual getters before
        // submitting and caching native Wwise position/forward/up. Correct only
        // the active native default listener, retaining its ID, mixing, distance
        // scaling and all original world emitters. No camera/transform writes.
        _harmony.Patch(AccessTools.Method(typeof(AkAudioListener),"OnEnable"),postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5AudioListenerEnabled)));
        _harmony.Patch(AccessTools.Method(typeof(AkAudioListener),"OnDisable"),prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5AudioListenerDisabled)));
        _harmony.Patch(AccessTools.Method(typeof(AkGameObj),"GetPosition"),prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5AudioPosition)));
        _harmony.Patch(AccessTools.Method(typeof(AkGameObj),"GetForward"),prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5AudioForward)));
        _harmony.Patch(AccessTools.Method(typeof(AkGameObj),"GetUpward"),prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5AudioUp)));
        foreach(var type in new[]{typeof(GameManager),typeof(AkSoundEngineController)})
            try{_harmony.Patch(AccessTools.Method(type,"OnApplicationFocus",new[]{typeof(bool)}),prefix:new HarmonyMethod(typeof(CoreMod),nameof(PreserveP5AudioFocus)));}
            catch(Exception e){LoggerInstance.Warning("P5-XR-AUDIO "+type.Name+" focus kept native: "+e.Message);}
        LoggerInstance.Msg("P5-XR-AUDIO native default-listener getters follow real stereo head; emitters/native camera unchanged");
    }
    private static void P5AudioListenerEnabled(AkAudioListener __instance)
    {
        var c=Instance;if(c==null||__instance==null)return;
        try{var g=__instance.GetComponent<AkGameObj>();if(g!=null)c._p5AudioListeners[g.Pointer]=__instance;
            if(c._titleActive && !c.audioStarted && __instance.isDefaultListener)c.nextAudio=0;}
        catch(Exception e){c.LoggerInstance.Warning("P5-XR-AUDIO listener registration failed open: "+e.GetType().Name);}
    }
    private static void P5AudioListenerDisabled(AkAudioListener __instance)
    {
        var c=Instance;if(c==null||__instance==null)return;
        try{var g=__instance.GetComponent<AkGameObj>();if(g!=null)c._p5AudioListeners.Remove(g.Pointer);}catch{}
    }
    private static Transform P5AudioHead(AkGameObj native)
    {
        var c=Instance;var head=c?._xrWorldCamera;
        if(native==null||c==null||!c._sessionFocused||!c._trackingOriginCaptured
            ||head==null||!head.enabled||!head.gameObject.activeInHierarchy
            ||!c._p5AudioListeners.TryGetValue(native.Pointer,out var listener))return null;
        if(listener==null){c._p5AudioListeners.Remove(native.Pointer);return null;}
        return listener.enabled&&listener.isDefaultListener&&listener.gameObject.activeInHierarchy?head.transform:null;
    }
    private static bool P5AudioPosition(AkGameObj __instance,ref Vector3 __result)
    {var head=P5AudioHead(__instance);if(head==null)return true;__result=head.position;return false;}
    private static bool P5AudioForward(AkGameObj __instance,ref Vector3 __result)
    {var head=P5AudioHead(__instance);if(head==null)return true;__result=head.forward;return false;}
    private static bool P5AudioUp(AkGameObj __instance,ref Vector3 __result)
    {var head=P5AudioHead(__instance);if(head==null)return true;__result=head.up;return false;}
}
