using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool TrialHandsAlreadyMatch(Renderer selected)
    {
        if (!trialEnabled || _motionHandVisuals.Count != 2) return false;
        var seen = GetMotionSkinnedRenderer(selected);
        if (seen?.sharedMesh == null) return false;
        var nativeMaterials = seen.sharedMaterials;
        foreach (var visual in _motionHandVisuals)
        {
            var neutral = P5NeutralSource(visual.SkinSource?.Source);
            var rendered = visual.PoseRenderer;
            if (neutral?.Renderer == null || neutral.Renderer.sharedMesh != seen.sharedMesh || rendered == null)
                return false;
            var activeMaterials = rendered.sharedMaterials;
            if (activeMaterials.Length != nativeMaterials.Length) return false;
            for (var i = 0; i < nativeMaterials.Length; i++)
                if (activeMaterials[i] != nativeMaterials[i]) return false;
            if ((rendered.shadowCastingMode != seen.shadowCastingMode &&
                !(rendered.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.On &&
                  seen.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.Off)) ||
                rendered.receiveShadows != seen.receiveShadows)
                return false;
        }
        return true;
    }
}
