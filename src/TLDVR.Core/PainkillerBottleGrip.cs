using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool TryPainkillerBottleGrip(string model, bool right, out MeshGripPose pose)
    {
        // Fitted to this native item's visible mesh and the exact source hand.
        pose = (model, right) switch
        {
            ("fph_barehands_m.prefab", false) => new(
                new Vector3(-0.05857613f, -0.02965714f, -0.05393231f),
                new Quaternion(0.38320614f, 0.18989372f, 0.90366932f, -0.02179890f),
                new Vector3(0.24415804f, 0.51019232f, 0.44561596f)),
            ("fph_barehands_m.prefab", true) => new(
                new Vector3(-0.07355462f, 0.00809760f, 0.06946770f),
                new Quaternion(-0.35785359f, 0.91118948f, -0.10768911f, -0.17342893f),
                new Vector3(0.26575488f, 0.49075828f, 0.75428770f)),
            ("fph_basicgloves_m.prefab", false) => new(
                new Vector3(-0.07654093f, 0.03021434f, -0.07317851f),
                new Quaternion(-0.01579431f, 0.79505526f, -0.15777888f, -0.58544300f),
                new Vector3(0.26120254f, 0.45935447f, 0.68945429f)),
            ("fph_basicgloves_m.prefab", true) => new(
                new Vector3(-0.07007248f, -0.02940617f, 0.05341295f),
                new Quaternion(0.78983337f, -0.00601558f, 0.60189387f, -0.11768955f),
                new Vector3(0.16128803f, 0.55958094f, 0.69985422f)),
            ("fph_barehands_f.prefab", false) => new(
                new Vector3(-0.06769704f, 0.02302885f, -0.07742746f),
                new Quaternion(0.10610130f, -0.27666816f, 0.31715685f, 0.90089332f),
                new Vector3(0.31477296f, 0.46079387f, 0.57057541f)),
            ("fph_barehands_f.prefab", true) => new(
                new Vector3(-0.06015452f, -0.01633949f, 0.05645397f),
                new Quaternion(-0.15882991f, 0.92595211f, 0.05636102f, 0.33794850f),
                new Vector3(0.24376168f, 0.66075967f, 0.40949077f)),
            ("fph_basicgloves_f.prefab", false) => new(
                new Vector3(-0.08209816f, 0.01436188f, -0.07395001f),
                new Quaternion(-0.34437268f, 0.19775015f, 0.19046281f, 0.89778965f),
                new Vector3(0.30703307f, 0.62804676f, 0.35297933f)),
            ("fph_basicgloves_f.prefab", true) => new(
                new Vector3(-0.07758292f, -0.01636173f, 0.06018897f),
                new Quaternion(0.11126611f, 0.06861498f, 0.11439312f, 0.98479747f),
                new Vector3(0.86326813f, 0.74629072f, 0.38170278f)),
            _ => default,
        };
        return pose.Channels != Vector3.zero;
    }
}
