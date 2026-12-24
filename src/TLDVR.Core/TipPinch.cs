// Shared narrow pinch from the original native thumb and index pose curves.
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static MeshGripPose? TipPinchPose(string model, bool right) => (model, right) switch
    {
        ("fph_barehands_m.prefab", false) => new MeshGripPose(
            new Vector3(-0.05907710f, 0.01182999f, -0.11459274f),
            new Quaternion(0.76300759f, 0.63126560f, -0.08684372f, -0.10854181f), new Vector3(0.25000000f, 0.45000000f, 0.31000000f)),
        ("fph_barehands_m.prefab", true) => new MeshGripPose(
            new Vector3(-0.06449437f, -0.00085728f, 0.11550295f),
            new Quaternion(-0.17104700f, 0.12362385f, 0.75715421f, -0.61820512f), new Vector3(0.25000000f, 0.45000000f, 0.24000000f)),
        ("fph_basicgloves_m.prefab", false) => new MeshGripPose(
            new Vector3(-0.05144951f, 0.01649024f, -0.11523118f),
            new Quaternion(0.93283327f, -0.13502206f, -0.18534379f, -0.27791873f), new Vector3(0.25000000f, 0.82000000f, 0.18000000f)),
        ("fph_basicgloves_m.prefab", true) => new MeshGripPose(
            new Vector3(-0.06726449f, 0.01490409f, 0.10309020f),
            new Quaternion(-0.15431231f, 0.31757569f, 0.85234820f, 0.38579260f), new Vector3(0.25000000f, 0.62000000f, 0.12000000f)),
        ("fph_barehands_f.prefab", false) => new MeshGripPose(
            new Vector3(-0.06538589f, 0.02295932f, -0.11755973f),
            new Quaternion(0.29372362f, 0.86782508f, -0.21488753f, -0.33827417f), new Vector3(0.25000000f, 0.45000000f, 0.18000000f)),
        ("fph_barehands_f.prefab", true) => new MeshGripPose(
            new Vector3(-0.07172558f, 0.01323372f, 0.12013327f),
            new Quaternion(0.28899806f, -0.35045727f, -0.27898333f, 0.84606626f), new Vector3(0.25000000f, 0.45000000f, 0.12000000f)),
        ("fph_basicgloves_f.prefab", false) => new MeshGripPose(
            new Vector3(-0.05334305f, 0.01709711f, -0.11947241f),
            new Quaternion(0.93283570f, -0.13502083f, -0.18534440f, -0.27791075f), new Vector3(0.25000000f, 0.82000000f, 0.18000000f)),
        ("fph_basicgloves_f.prefab", true) => new MeshGripPose(
            new Vector3(-0.06987174f, 0.01548185f, 0.10708606f),
            new Quaternion(-0.15431036f, 0.31758110f, 0.85234631f, 0.38579310f), new Vector3(0.25000000f, 0.62000000f, 0.12000000f)),
        _ => null,
    };
}
