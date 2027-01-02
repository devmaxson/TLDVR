#if !WINTERMUTE
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // TLD owns these four buffers and updates them in place in LateUpdate.
    // The disabled FPS camera keeps its bindings. Never release a native buffer.
    private readonly CommandBuffer[] trackDraw = new CommandBuffer[4];
    private Camera trackCamera;
    private SnowPatchManager trackOwner;
    private float trackCheck;
    private bool trackWarning;

    private void RemoveTrackDraws()
    {
        for (int i = trackDraw.Length - 1; i >= 0; --i)
        {
            var b = trackDraw[i];
            trackDraw[i] = null;
            try
            {
                if (trackCamera && b != null && b.m_Ptr != IntPtr.Zero)
                    trackCamera.RemoveCommandBuffer(CameraEvent.BeforeLighting, b);
            }
            catch { /* The owning camera may already be gone during unload. */ }
        }
        trackOwner = null;
        trackCamera = null;
        trackCheck = 0f;
    }

    private void PresentTracks(Camera camera)
    {
        if (!_sessionStarted || !camera || camera != _xrWorldCamera) return;
        try
        {
            if (trackCamera == camera && trackOwner && trackOwner.isActiveAndEnabled &&
                SnowPatchManager.m_Active && Time.unscaledTime < trackCheck) return;
            if (trackCamera == null && Time.unscaledTime < trackCheck) return;
            var manager = GameManager.GetSnowPatchManager();
            var fps = GameManager.GetVpFPSCamera();
            var source = fps ? fps.GetComponent<Camera>() : null;
            const CameraEvent pass = CameraEvent.BeforeLighting;
            if (!camera.stereoEnabled || !source || source.enabled || source == camera ||
                !manager || !manager.isActiveAndEnabled || !SnowPatchManager.m_Active ||
                SnowPatchManager.HEIGHT_MAP_COMMAND_BUFFER_EVENT != pass ||
                SnowPatchManager.HOLE_CUTTER_CAMERA_EVENT != pass ||
                SnowPatchManager.SNOW_PATCH_CAMERA_EVENT != pass ||
                SnowPatchManager.BUMPED_DECAL_CAMERA_EVENT != pass)
            {
                if (trackDraw[0] != null) RemoveTrackDraws();
                trackCheck = Time.unscaledTime + .45f;
                return;
            }
            var buffers = new[] { manager.m_HeightMapCommandBuffer, manager.m_MainCamCommandBuffer1,
                                  manager.m_MainCamCommandBuffer2, manager.m_MainCamCommandBuffer3 };
            var sourceDraws = source.GetCommandBuffers(pass);
            int next = 0;
            foreach (var b in sourceDraws)
            {
                if (next < buffers.Length && buffers[next] != null && b != null &&
                    b.m_Ptr != IntPtr.Zero && b.m_Ptr == buffers[next].m_Ptr) ++next;
            }
            if (next != buffers.Length)
            {
                RemoveTrackDraws();
                trackCheck = Time.unscaledTime + .5f;
                return;
            }
            var current = camera.GetCommandBuffers(pass);
            bool bound = trackCamera == camera && manager == trackOwner;
            for (int i = 0; bound && i < buffers.Length; ++i)
                bound = trackDraw[i] != null && trackDraw[i].m_Ptr == buffers[i].m_Ptr &&
                    current.Any(b => b != null && b.m_Ptr == buffers[i].m_Ptr);
            if (!bound)
            {
                RemoveTrackDraws();
                current = camera.GetCommandBuffers(pass);
                // Leave an existing renderer in charge if it shares this pass.
                if (!buffers.Any(b => current.Any(x => x != null && x.m_Ptr == b.m_Ptr)))
                {
                    trackOwner = manager;
                    trackCamera = camera;
                    for (int i = 0; i < buffers.Length; ++i)
                    {
                        camera.AddCommandBuffer(pass, buffers[i]);
                        trackDraw[i] = buffers[i];
                    }
                }
            }
            trackCheck = Time.unscaledTime + 1.5f;
        }
        catch (Exception error)
        {
            RemoveTrackDraws();
            trackCheck = Time.unscaledTime + 5f;
            if (!trackWarning) LoggerInstance.Warning("Snow track rendering unavailable: " + error.GetType().Name);
            trackWarning = true;
        }
    }

    // Blowing snow can run without falling snow or an active SnowPlane.
    // Only the game's outdoor, populated system may draw in that case.
    private static bool HasOutdoorDrift(ParticleSystem blowing)
    {
        if (!blowing || !blowing.gameObject.activeInHierarchy || !blowing.isPlaying ||
            blowing.particleCount == 0) return false;
        var weather = GameManager.GetWeatherComponent();
        return weather && weather.m_BlowingSnowParticleSystem == blowing &&
               weather.m_BlowingSnowAlphaMultiplier > 0f && !weather.IsIndoorEnvironment();
    }
}
#endif
