using HarmonyLib;
using System.Reflection;
using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private static string _p5CaptureArtifacts;
    private static MethodInfo _p5CaptureScreenshot;
    private static int _p5PendingCaptures;
    private void InstallP5CapturePolicy()
    {
        // Block the installed direct Desktop writer before any optional path
        // creation/reflection can fail. Capture failure must never fall back to
        // an unwanted Desktop image, nor interrupt gameplay.
        var native=AccessTools.Method(typeof(InputManager),"TakeScreenshot");
        if(native==null)throw new MissingMethodException("Installed InputManager.TakeScreenshot");
        _harmony.Patch(native,prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeScreenshotPrefix)));
        // Both normal and simulator launchers already provide the unique run
        // archive. A direct Steam launch uses separate local application data,
        // never a guessed ancestor of the game installation or CWD.
        _p5CaptureArtifacts=P5CapturePaths.DirectoryForRun(
            Environment.GetEnvironmentVariable("TLDVR_RUN_ARCHIVE"),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "capture-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+Environment.ProcessId+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(_p5CaptureArtifacts);
        var type=typeof(ScreenCapture);
        _p5CaptureScreenshot=type==null?null:AccessTools.Method(type,"CaptureScreenshot",new[]{typeof(string),typeof(int)});
        var dump=AccessTools.Method(typeof(FrameDumper),"GetShotDirectory");
        if(dump!=null)_harmony.Patch(dump,postfix:new HarmonyMethod(typeof(CoreMod),nameof(P5NativeFrameDirectory)));
        if(type!=null)foreach(var method in type.GetMethods(BindingFlags.Static|BindingFlags.Public)
            .Where(m=>m.Name=="CaptureScreenshot"&&m.GetParameters().Length>0&&m.GetParameters()[0].ParameterType==typeof(string)))
            _harmony.Patch(method,prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5ScreenshotPathPrefix)));
        LoggerInstance.Msg($"P5-CAPTURE run-owned native screenshot policy directory={_p5CaptureArtifacts} nativeSaveThumbnailsUntouched=True");
    }
    private static string P5SafeCapturePath(string requested)
    {
        return P5CapturePaths.SafePath(_p5CaptureArtifacts,requested,
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
    }
    private static bool P5ScreenshotPathPrefix(ref string __0)
    {
        try{__0=P5SafeCapturePath(__0);return true;}
        catch(Exception e){Instance?.LoggerInstance.Warning("P5-CAPTURE refused unsafe destination: "+e.Message);return false;}
    }
    private static void P5NativeFrameDirectory(ref string __result)
    {
        if(!string.IsNullOrEmpty(_p5CaptureArtifacts))__result=_p5CaptureArtifacts;
    }
    private static bool P5NativeScreenshotPrefix()
    {
        // Native F8/debug shortcuts must not create a Desktop image while the
        // same key operates VR calibration. Explicit screenshots are rerouted.
        var core=Instance;
        if(core==null)return false;
        if(core._calibrationHand!=null||core._p5WristCalibrationActive||Input.GetKey(KeyCode.F8))return false;
        if(_p5CaptureScreenshot==null||_p5PendingCaptures>=2)return false;
        _p5PendingCaptures++;
        MelonLoader.MelonCoroutines.Start(P5CaptureAtEndOfFrame());
        return false; // Never execute native direct PNG/EXR Desktop writers.
    }
    private static System.Collections.IEnumerator P5CaptureAtEndOfFrame()
    {
        yield return new WaitForEndOfFrame();
        try{
            var path=P5SafeCapturePath("native-screenshot.png");
            _p5CaptureScreenshot.Invoke(null,new object[]{path,1});
            Instance?.LoggerInstance.Msg("P5-CAPTURE native request routed="+path);
        }finally{_p5PendingCaptures--;}
    }
}
