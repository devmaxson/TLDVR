using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static MeshGripPose? ReferenceBookEdge(bool hardback, string model, bool right, MotionHandVisual visual)
    {
        bool basicGloves = model is "fph_basicgloves_m.prefab" or "fph_basicgloves_f.prefab";
        bool female = model is "fph_barehands_f.prefab" or "fph_basicgloves_f.prefab";
        if (!basicGloves && model is not ("fph_barehands_m.prefab" or "fph_barehands_f.prefab"))
            return BookGripForHand(hardback, model, right);

        // The cover sits between the original thumb and index pads. Both thicknesses
        // use the same corner approach. These are native bare-hand measurements.
        var pose = (hardback, female, right) switch
        {
            (true, false, false) => new MeshGripPose(new Vector3(-0.2335785f, 0.0162077f, -0.2067688f),
                new Quaternion(0.6460378f, 0.5286135f, -0.1973341f, -0.5140643f), new Vector3(0.4000000f, 0.4800000f, 0.2600000f)),
            (false, false, false) => new MeshGripPose(new Vector3(-0.1658625f, 0.0506655f, -0.1660701f),
                new Quaternion(0.5567977f, 0.6587298f, -0.3824682f, -0.3313147f), new Vector3(0.1600000f, 0.4800000f, 0.2600000f)),
            (true, false, true) => new MeshGripPose(new Vector3(-0.1830775f, 0.1061677f, 0.2324976f),
                new Quaternion(-0.3041337f, 0.3004492f, 0.7051218f, -0.5657174f), new Vector3(0.4000000f, 0.4800000f, 0.2600000f)),
            (false, false, true) => new MeshGripPose(new Vector3(-0.1106879f, 0.0414116f, 0.2204816f),
                new Quaternion(-0.1893152f, 0.1190141f, 0.6976776f, -0.6806184f), new Vector3(0.4000000f, 0.3400000f, 0.2600000f)),
            (true, true, false) => new MeshGripPose(new Vector3(-0.2277307f, 0.0120231f, -0.2184467f),
                new Quaternion(0.6390126f, 0.5540091f, -0.1890820f, -0.4989839f), new Vector3(0.4000000f, 0.4800000f, 0.2600000f)),
            (false, true, false) => new MeshGripPose(new Vector3(-0.1222807f, 0.0150873f, -0.2223722f),
                new Quaternion(0.5882965f, 0.7150641f, -0.0346604f, -0.3760174f), new Vector3(0.4000000f, 0.3400000f, 0.2600000f)),
            (true, true, true) => new MeshGripPose(new Vector3(-0.1803107f, 0.1078737f, 0.2369609f),
                new Quaternion(-0.2980639f, 0.3011468f, 0.7120047f, -0.5599266f), new Vector3(0.4000000f, 0.4800000f, 0.2600000f)),
            _ => new MeshGripPose(new Vector3(-0.0710171f, 0.0924411f, 0.1978094f),
                new Quaternion(-0.1822415f, -0.1708845f, -0.6552833f, 0.7128747f), new Vector3(0.1600000f, 0.3400000f, 0.2600000f)),
        };
        return basicGloves ? RetargetBareReference(pose, visual, right) : pose;
    }

    private static Quaternion BareGripPalmFrame(bool right) => right
        ? new Quaternion(.0601868f, -.0112225f, .6927387f, .7185852f)
        : new Quaternion(-.6636161f, .7473027f, -.0134957f, .0311491f);

    private static MeshGripPose RetargetBareReference(MeshGripPose pose, MotionHandVisual visual, bool right)
    {
        // Express the bare grip in the current glove's anatomical palm basis.
        var frame = Quaternion.LookRotation(visual.NativePalmAlong, visual.NativePalmNormal)
            * Quaternion.Inverse(BareGripPalmFrame(right));
        return new MeshGripPose(frame * pose.WristOffset, frame * pose.MeshRotation, pose.Channels);
    }
}
