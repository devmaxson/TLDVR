using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private readonly bool _p5VerboseBreathFrames=System.Environment.GetEnvironmentVariable("TLDVR_P5_VERBOSE_BREATH_FRAMES")=="1";
    private int _p5BeforeRenderCount,_p5WorldPreCount,_p5WorldPostCount,_p5WeaponPostCount;
    private int _p5RenderWorldId,_p5WorldPreFrame,_p5WorldPostFrame;
    private float _p5BeforeRenderAt,_p5WorldPreAt,_p5WorldPostAt,_p5RenderGenerationAt;
    private bool _p5RenderStallReported,_p5RenderObserverFault;
    private float _p5NextDisplayStatsAt;
    private bool _p5DisplayStatsFault;
    private string _p5DisplayStats="not-sampled";
    private void SampleP5NativeDisplayStats(float now)
    {
        if(_p5DisplayStatsFault||now<_p5NextDisplayStatsAt)return;
        _p5NextDisplayStatsAt=now+5f;
        try{
            if(_display==null||!_display.running){_p5DisplayStats="display-not-running";return;}
            // Installed Unity XRDisplaySubsystem read-only provider statistics.
            // No texture readback, graphics fence, camera write or session reset.
            // False means unavailable; never turn missing telemetry into zero.
            string Scalar(bool available,float value)=>available&&float.IsFinite(value)?value.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"unreported";
            var app=_display.TryGetAppGPUTimeLastFrame(out var appGpu);
            var compositor=_display.TryGetCompositorGPUTimeLastFrame(out var compGpu);
            var presented=_display.TryGetFramePresentCount(out var presentCount);
            var dropped=_display.TryGetDroppedFrameCount(out var droppedCount);
            _p5DisplayStats=$"sampleAt:{now:F2}/present:{(presented?presentCount.ToString():"unreported")}/dropped:{(dropped?droppedCount.ToString():"unreported")}/appGpuRaw:{Scalar(app,appGpu)}/compositorGpuRaw:{Scalar(compositor,compGpu)}";
        }catch(Exception e){
            _p5DisplayStatsFault=true;_p5DisplayStats="observer-unavailable:"+e.GetType().Name;
            // Provider telemetry failure never disables the existing CPU boundary.
        }
    }
    private void RecordP5RenderBoundary(Camera camera,bool post)
    {
        // Existing engine callbacks, simple counters only. No readback, GPU wait,
        // rendering override, session restart or per-frame diagnostic allocation.
        if(camera==null)return;
        if(camera==_xrWorldCamera){
            var id=camera.GetInstanceID();
            if(id!=_p5RenderWorldId){_p5RenderWorldId=id;_p5RenderGenerationAt=Time.realtimeSinceStartup;_p5RenderStallReported=false;}
            if(post){_p5WorldPostCount++;_p5WorldPostAt=Time.realtimeSinceStartup;_p5WorldPostFrame=Time.frameCount;}
            else{_p5WorldPreCount++;_p5WorldPreAt=Time.realtimeSinceStartup;_p5WorldPreFrame=Time.frameCount;}
        }else if(post&&camera==_xrWeaponCamera)_p5WeaponPostCount++;
    }
    private string P5RenderBoundarySummary()=>
        $"renderBoundary=before:{_p5BeforeRenderCount}@{_p5BeforeRenderAt:F2}/worldPre:{_p5WorldPreCount}:{_p5WorldPreFrame}@{_p5WorldPreAt:F2}/worldPost:{_p5WorldPostCount}:{_p5WorldPostFrame}@{_p5WorldPostAt:F2}/weaponPost:{_p5WeaponPostCount}/display:{_display?.running}/xrFocus:{_sessionFocused}/appFocus:{Application.isFocused}/background:{Application.runInBackground}/nativeDisplayStats:{_p5DisplayStats}/xrEndFrame:{JournalSubmission.Summary}";
    private void TickP5RenderBoundary()
    {
        if(_p5RenderObserverFault)return;
        try{
            if(!_sessionStarted||_xrWorldCamera==null||!_xrWorldCamera.enabled||_titleActive||_p5LoadingPresentationActive||_inspectModeActive)return;
            var now=Time.realtimeSinceStartup;
            SampleP5NativeDisplayStats(now);
            bool stale=now-Mathf.Max(_p5RenderGenerationAt,_p5WorldPostAt)>3f;
            if(stale&&!_p5RenderStallReported){
                _p5RenderStallReported=true;
                LoggerInstance.Warning($"P5-RENDER-BOUNDARY no-world-post-render-for3s update={Time.frameCount} {P5RenderBoundarySummary()} diagnosticOnly=True compositorCauseNotProven=True");
            }else if(!stale&&_p5RenderStallReported){
                _p5RenderStallReported=false;
                LoggerInstance.Msg($"P5-RENDER-BOUNDARY resumed update={Time.frameCount} {P5RenderBoundarySummary()}");
            }
        }catch{_p5RenderObserverFault=true;}
    }
}
