using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private int trialPostureWindows, trialPostureFrames;
    private float trialPostureUntil, trialPostureDrop, trialPostureFrameMs, trialPostureRelativeError;
    private double trialPostureModMs;
    private bool trialPostureDeep;

    private void SampleTrialPosture(double bodyMs)
    {
        if (!TrialGameplayInput() || trialPostureWindows >= 14 || _xrWorldCamera == null) return;
        var localEye = UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye);
        float drop = _trackingOriginPosition.y - localEye.y;
        float now = Time.unscaledTime;
        bool deep = trialButtonCrouch || drop > .18f;
        if (deep != trialPostureDeep && trialPostureUntil == 0f)
        {
            trialPostureUntil = now + 1f;
            trialPostureFrames = 0;
            trialPostureDrop = trialPostureFrameMs = trialPostureRelativeError = 0f;
            trialPostureModMs = 0.0;
        }
        trialPostureDeep = deep;
        if (trialPostureUntil == 0f) return;
        trialPostureFrames++;
        trialPostureDrop = Mathf.Max(trialPostureDrop, drop);
        trialPostureFrameMs = Mathf.Max(trialPostureFrameMs, 1000f * Time.unscaledDeltaTime);
        trialPostureModMs = Math.Max(trialPostureModMs, bodyMs);
        var worldHead = _xrWorldCamera.transform.position;
        void Sample(Transform anchor, Vector3 local, bool tracked)
        {
            if (tracked && anchor != null)
                trialPostureRelativeError = Mathf.Max(trialPostureRelativeError,
                    Mathf.Abs(Vector3.Distance(worldHead, anchor.position) - Vector3.Distance(localEye, local)));
        }
        Sample(_leftControllerAnchor, _leftControllerLocalPosition, _leftControllerTracked);
        Sample(_rightControllerAnchor, _rightControllerLocalPosition, _rightControllerTracked);
        if (now < trialPostureUntil) return;
        trialPostureWindows++;
        trialPostureUntil = 0f;
        LoggerInstance.Msg($"FB160 posture frames={trialPostureFrames} drop={trialPostureDrop:F3} stick={trialButtonCrouch} " +
            $"relativeMaxMm={1000f * trialPostureRelativeError:F2} frameMaxMs={trialPostureFrameMs:F2} bodyMaxMs={trialPostureModMs:F2}");
    }

    private void UpdateTrialPresentation()
    {
        bool wasVisible = trialRig?.FullBody == true;
        long begin = System.Diagnostics.Stopwatch.GetTimestamp();
#if WINTERMUTE
        pairedFrame=-1;
        try{UpdateTrial();}finally{PresentCaptive(pairedFrame==Time.frameCount);}
#else
        UpdateTrial();
#endif
        try { SampleTrialPosture((System.Diagnostics.Stopwatch.GetTimestamp() - begin) * 1000.0
            / System.Diagnostics.Stopwatch.Frequency); }
        catch (Exception) { } // Optional evidence cannot interrupt the presentation.
        if (wasVisible == (trialRig?.FullBody == true))
            return;

        // Camera sync already ran this frame. An output still using our near plane
        // follows the source back on release, including an eligibility fallback.
        bool restoreOutput = wasVisible && _worldCamera != null
            && _p5OriginalGripNearOwner == _worldCamera && _xrWorldCamera != null
            && Mathf.Approximately(_xrWorldCamera.nearClipPlane, _p5OriginalGripAppliedNear);
        UpdateP5OriginalGripRenderNear();
        if (restoreOutput && _p5OriginalGripNearOwner == null)
            _xrWorldCamera.nearClipPlane = _worldCamera.nearClipPlane;
    }
}
