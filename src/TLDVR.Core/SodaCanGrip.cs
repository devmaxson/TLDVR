using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool TrySodaCanGrip(string model, bool right, out MeshGripPose pose)
    {
        // Fitted on the exact native soda mesh and actor-specific reachable
        // finger curves. The actual opening points toward the thumb side.
        pose = (model, right) switch
        {
            ("fph_barehands_m.prefab", false) => new(
                new Vector3(-0.07990736f, 0.00675310f, -0.07521245f),
                new Quaternion(-0.33041451f, 0.92911959f, -0.03366808f, 0.16257150f),
                new Vector3(0.09649011f, 0.71979716f, 0.44295379f)),
            ("fph_barehands_m.prefab", true) => new(
                new Vector3(-0.08042390f, -0.00141061f, 0.07093262f),
                new Quaternion(-0.29379643f, 0.94365879f, 0.11972406f, 0.09411643f),
                new Vector3(0.08706916f, 0.75798288f, 0.82071572f)),
            ("fph_basicgloves_m.prefab", false) => new(
                new Vector3(-0.09669630f, 0.01013419f, -0.07765651f),
                new Quaternion(-0.31162910f, 0.75357726f, 0.22883308f, 0.53164278f),
                new Vector3(0.08550628f, 0.67675199f, 0.49691894f)),
            ("fph_basicgloves_m.prefab", true) => new(
                new Vector3(-0.08822666f, 0.00380422f, 0.07111150f),
                new Quaternion(-0.20817274f, 0.78622874f, 0.01305792f, -0.58166826f),
                new Vector3(0.10487792f, 0.74731440f, 0.60887208f)),
            ("fph_barehands_f.prefab", false) => new(
                new Vector3(-0.08030020f, 0.01401064f, -0.06662155f),
                new Quaternion(-0.08811667f, 0.34444757f, 0.31613288f, 0.87957451f),
                new Vector3(0.18629446f, 0.72384444f, 0.56326459f)),
            ("fph_barehands_f.prefab", true) => new(
                new Vector3(-0.08297754f, 0.00552491f, 0.07175014f),
                new Quaternion(0.21826466f, 0.10770603f, 0.36595841f, 0.89823961f),
                new Vector3(0.23475386f, 0.75404493f, 0.18627783f)),
            ("fph_basicgloves_f.prefab", false) => new(
                new Vector3(-0.09760647f, 0.00934209f, -0.08009770f),
                new Quaternion(-0.38858141f, 0.92096393f, 0.02644113f, 0.01143626f),
                new Vector3(0.09024380f, 0.67328214f, 0.51246457f)),
            ("fph_basicgloves_f.prefab", true) => new(
                new Vector3(-0.09690571f, 0.00422467f, 0.08435806f),
                new Quaternion(-0.34928921f, 0.91039913f, 0.12964374f, -0.17989710f),
                new Vector3(0.11634759f, 0.72603140f, 0.53179108f)),
            _ => default,
        };
        return pose.Channels != Vector3.zero;
    }
}
