using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _p5SprayDecalHookAttempted;
    private void InstallP5SprayDecalPresentation()
    {
        if (_p5SprayDecalHookAttempted) return;
        _p5SprayDecalHookAttempted = true;
        try
        {
            var method = typeof(DynamicDecalsManager).GetMethod(nameof(DynamicDecalsManager.PrepareCommandBuffer),
                BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Camera) }, null);
            if (method == null) return;
            _harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoreMod).GetMethod(
                nameof(P5SprayDecalCameraPrefix), BindingFlags.NonPublic | BindingFlags.Static)));
        }
        catch (Exception e)
        {
            LoggerInstance.Warning($"P5 Spray native decal presentation remains baseline: {e.GetType().Name}");
        }
    }

    private static void P5SprayDecalCameraPrefix(DynamicDecalsManager __instance, ref Camera camera)
    {
        try
        {
            var mod = Instance;
            var xr = mod?._xrWorldCamera;
            var fps = GameManager.GetVpFPSCamera()?.GetComponent<Camera>();
            if (mod?._sessionStarted != true || xr == null || !xr.enabled
                || !xr.gameObject.activeInHierarchy || !xr.stereoEnabled
                || fps == null || fps.enabled || camera != fps
                || __instance == null || __instance != GameManager.GetDynamicDecalsManager()
                || __instance.m_PlacedSprayPaintDecals == null
                || __instance.m_PlacedSprayPaintDecals.Count == 0) return;

            // Installed TLD2.55 C0C980 owns culling, native authored materials,
            // lifetime/fade, both buffers and their remove/attach camera transition.
            // Call the original exactly once, with the actual rendering camera.
            // Never copy/replay its buffer or duplicate its lifetime update.
            // No camera transform/FOV, decal content, mask or native commit writes.
            camera = xr;
        }
        catch { /* Unknown camera/content keeps native ownership unchanged. */ }
    }
}
