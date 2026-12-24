using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly record struct MeshGripPose(Vector3 WristOffset, Quaternion MeshRotation, Vector3 Channels);

    private static bool TryWoodMatchesPose(string model, bool right, out MeshGripPose pose)
    {
        // Closed native wood box, with the opposing thumb and index placed
        // at the same end. The lit native Match presentation is independent.
        pose = (model, right) switch
        {
            ("fph_barehands_m.prefab", false) => new(
                new Vector3(-0.05150938f, 0.05372906f, -0.14866147f),
                new Quaternion(0.29072833f, 0.68588995f, -0.49931618f, 0.44239729f),
                new Vector3(0.41467428f, 0.37997947f, 0.22982149f)),
            ("fph_barehands_m.prefab", true) => new(
                new Vector3(-0.08536892f, -0.00899872f, 0.08554816f),
                new Quaternion(-0.09126208f, -0.64777334f, 0.70870448f, -0.26419478f),
                new Vector3(0.16966589f, 0.40290387f, 0.62921844f)),
            ("fph_basicgloves_m.prefab", false) => new(
                new Vector3(-0.07779950f, 0.02667988f, -0.06216781f),
                new Quaternion(-0.00720273f, -0.29156093f, 0.82641483f, 0.48164185f),
                new Vector3(0.25486119f, 0.47066190f, 0.55976530f)),
            ("fph_basicgloves_m.prefab", true) => new(
                new Vector3(-0.07698614f, 0.03096403f, 0.06900595f),
                new Quaternion(0.07120545f, 0.11559593f, 0.82522762f, 0.54823967f),
                new Vector3(0.03856847f, 0.48183776f, 0.56726815f)),
            ("fph_barehands_f.prefab", false) => new(
                new Vector3(-0.02705802f, 0.07778428f, -0.10418846f),
                new Quaternion(0.71343538f, 0.67169281f, 0.04266385f, -0.19498337f),
                new Vector3(0.41400466f, 0.40431801f, 0.24951553f)),
            ("fph_barehands_f.prefab", true) => new(
                new Vector3(-0.03701291f, 0.04852717f, 0.13591002f),
                new Quaternion(0.52727273f, 0.61557093f, 0.50630802f, -0.29446236f),
                new Vector3(0.20505052f, 0.47055215f, 0.23285271f)),
            ("fph_basicgloves_f.prefab", false) => new(
                new Vector3(-0.07775363f, 0.05282899f, -0.06818176f),
                new Quaternion(0.53062355f, 0.77994201f, 0.14856115f, 0.29674687f),
                new Vector3(0.42700687f, 0.57368952f, 0.77134063f)),
            ("fph_basicgloves_f.prefab", true) => new(
                new Vector3(-0.08924247f, 0.03465221f, 0.06905125f),
                new Quaternion(0.22595080f, 0.18597270f, 0.86446907f, 0.40872194f),
                new Vector3(0.10258710f, 0.56599515f, 0.33952611f)),
            _ => default,
        };
        return pose.Channels != Vector3.zero;
    }
}
