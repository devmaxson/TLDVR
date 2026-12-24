using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool TryCardboardMatchesPose(string model, bool right, out MeshGripPose pose)
    {
        // This thinner and wider pack uses its own native surface fit.
        pose = (model, right) switch
        {
            ("fph_barehands_m.prefab", false) => new(
                new Vector3(-0.07599842f, 0.04725400f, -0.06239097f),
                new Quaternion(-0.10938926f, 0.00736301f, 0.88775389f, 0.44707137f),
                new Vector3(0.25666467f, 0.51484856f, 0.34075516f)),
            ("fph_barehands_m.prefab", true) => new(
                new Vector3(-0.07363793f, 0.05184407f, 0.07511424f),
                new Quaternion(0.16048833f, -0.16228134f, 0.82271918f, 0.52061638f),
                new Vector3(0.27340553f, 0.52219607f, 0.38780854f)),
            ("fph_basicgloves_m.prefab", false) => new(
                new Vector3(-0.08761188f, 0.04433141f, -0.07766757f),
                new Quaternion(-0.24434724f, 0.06916315f, 0.87845976f, 0.40474601f),
                new Vector3(0.02298120f, 0.45983063f, 0.25317499f)),
            ("fph_basicgloves_m.prefab", true) => new(
                new Vector3(-0.08397398f, 0.04901576f, 0.08053034f),
                new Quaternion(0.51392080f, 0.85113405f, 0.09214401f, 0.05445845f),
                new Vector3(0.42126786f, 0.36688254f, 0.26237374f)),
            ("fph_barehands_f.prefab", false) => new(
                new Vector3(-0.01066310f, 0.06903631f, -0.11967989f),
                new Quaternion(0.82654210f, 0.55766753f, 0.05613066f, -0.05181153f),
                new Vector3(0.26756963f, 0.26756464f, 0.39793473f)),
            ("fph_barehands_f.prefab", true) => new(
                new Vector3(-0.06326769f, 0.04404899f, 0.06838146f),
                new Quaternion(0.57187748f, 0.79387835f, 0.15982849f, -0.13102730f),
                new Vector3(0.47408210f, 0.55990988f, 0.30655724f)),
            ("fph_basicgloves_f.prefab", false) => new(
                new Vector3(-0.04297010f, 0.06683056f, -0.14844493f),
                new Quaternion(-0.37091539f, -0.48792760f, 0.74560108f, -0.26158644f),
                new Vector3(0.40244968f, 0.48313421f, 0.22941806f)),
            ("fph_basicgloves_f.prefab", true) => new(
                new Vector3(-0.08593640f, 0.02623257f, 0.05722177f),
                new Quaternion(0.22696521f, 0.18740798f, 0.86344512f, 0.40966763f),
                new Vector3(0.12533244f, 0.60023073f, 0.36107515f)),
            _ => default,
        };
        return pose.Channels != Vector3.zero;
    }
}
