using HarmonyLib;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // DownsampleAurora lives on the environment manager. It owns the native
    // renderer list, shaders and command lifetime. Only mirror its attachment
    // while the camera it selected is the disabled desktop world camera.
    private DownsampleAurora skyOwner;
    private Camera skyEye;
    private CommandBuffer skyDraw;
    private CameraEvent skyEvent;
    private bool skyInstalled,skyFault;
    private float skyCheck;

    private void InstallAuroraView()
    {
        if(skyInstalled)return;
        skyInstalled=true;
        try
        {
            foreach(var method in new[]{"DetachCommandBuffer","OnDisable"})
                _harmony.Patch(AccessTools.Method(typeof(DownsampleAurora),method,Type.EmptyTypes),
                    prefix:new HarmonyMethod(typeof(CoreMod),nameof(BeforeAuroraDetach)));
            _harmony.Patch(AccessTools.Method(typeof(DownsampleAurora),"Update",Type.EmptyTypes),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(AfterAuroraUpdate)));
        }
        catch(Exception ex){DisableAuroraView(ex);}
    }

    private void DisableAuroraView(Exception ex)
    {
        if(skyFault)return;
        skyFault=true;
        ReleaseAuroraView();
        try { LoggerInstance.Warning("VR aurora unavailable: "+ex.Message); } catch { }
    }

    private static void BeforeAuroraDetach(DownsampleAurora __instance)
    {
        var c=Instance;
        if(c==null || c.skyFault)return;
        try { if(c.skyOwner==__instance)c.ReleaseAuroraView(); }
        catch(Exception ex){c.DisableAuroraView(ex);}
    }

    private void ReleaseAuroraView()
    {
        var old=skyEye;
        var cmd=skyDraw;
        skyOwner=null;
        skyEye=null;
        skyDraw=null;
        skyCheck=0;
        // Never dispose TLD's buffer or touch the original camera.
        try { if(old && cmd!=null && cmd.m_Ptr!=IntPtr.Zero)old.RemoveCommandBuffer(skyEvent,cmd); }
        catch(Exception ex){DisableAuroraView(ex);}
    }

    private static void AfterAuroraUpdate(DownsampleAurora __instance)
    {
        var c=Instance;
        if(c==null || c.skyFault)return;
        try { c.SyncAuroraView(__instance); }
        catch(Exception ex){c.DisableAuroraView(ex);}
    }

    private void SyncAuroraView(DownsampleAurora sky)
    {
        if(!sky || !sky.isActiveAndEnabled)return;
        if(skyOwner && skyOwner!=sky)return;
        if(skyDraw==null && Time.unscaledTime<skyCheck)return;
        skyCheck=Time.unscaledTime+.25f;
        var eye=_xrWorldCamera;
        if(!_sessionStarted || !eye || !eye.isActiveAndEnabled || !_worldCamera ||
            _worldCamera.isActiveAndEnabled || sky.m_Camera!=_worldCamera ||
            !sky.m_Initialized || !sky.IsCommandBufferActive())
        {
            if(skyDraw!=null)ReleaseAuroraView();
            return;
        }
        var cmd=sky.m_CommandBuffer;
        var evt=sky.m_LastRenderOrder;
        if(skyDraw!=null && skyEye==eye && skyEvent==evt && cmd!=null &&
            skyDraw.m_Ptr==cmd.m_Ptr && cmd.m_Ptr!=IntPtr.Zero)return;
        if(skyDraw!=null)ReleaseAuroraView();
        if(skyFault || cmd==null || cmd.m_Ptr==IntPtr.Zero)return;
        // Wrappers returned by GetCommandBuffers can differ for one buffer.
        if(!_worldCamera.GetCommandBuffers(evt).Any(b=>b.m_Ptr==cmd.m_Ptr) ||
            eye.GetCommandBuffers(evt).Any(b=>b.m_Ptr==cmd.m_Ptr))return;
        skyOwner=sky;
        skyEye=eye;
        skyDraw=cmd;
        skyEvent=evt;
        eye.AddCommandBuffer(evt,cmd);
        SupportNote("aurora: XR world attached");
    }
}
