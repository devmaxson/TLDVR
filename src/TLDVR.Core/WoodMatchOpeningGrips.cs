using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Fit to the native digits with the wrist already in a neutral forward reach.
    private static MeshGripPose FixedWoodMatchPose(string model, bool right) => (model, right) switch
    {
        ("fph_barehands_f.prefab", false) => new(new Vector3(-0.04742473f, 0.03676316f, -0.14634706f),
            new Quaternion(-0.22782123f, 0.85583566f, 0.07611172f, 0.45809368f), new Vector3(0.46261424f, 0.28011132f, 0.03009171f)),
        ("fph_barehands_f.prefab", true) => new(new Vector3(-0.05208766f, 0.02423137f, 0.15198136f),
            new Quaternion(-0.29550336f, 0.85213081f, -0.05344033f, -0.42859651f), new Vector3(0.41550663f, 0.54686696f, 0.03038061f)),
        ("fph_basicgloves_f.prefab", false) => new(new Vector3(-0.04626909f, 0.04279919f, -0.15833799f),
            new Quaternion(-0.25584455f, 0.83014473f, 0.18991377f, 0.45753257f), new Vector3(0.15020481f, 0.29688107f, 0.03000000f)),
        ("fph_basicgloves_f.prefab", true) => new(new Vector3(-0.09450748f, 0.00843403f, 0.10373827f),
            new Quaternion(-0.25925822f, 0.73843040f, 0.03202264f, -0.62167537f), new Vector3(0.59661656f, 0.54391034f, 0.03008002f)),
        ("fph_barehands_m.prefab", false) => new(new Vector3(-0.04707528f, 0.03634149f, -0.15538429f),
            new Quaternion(-0.23396599f, 0.86038374f, 0.08827645f, 0.44407996f), new Vector3(0.06202944f, 0.45606986f, 0.06785376f)),
        ("fph_barehands_m.prefab", true) => new(new Vector3(-0.08830028f, -0.00588389f, 0.10428027f),
            new Quaternion(-0.31052213f, 0.84345169f, -0.11100924f, -0.42407806f), new Vector3(0.60264327f, 0.77424486f, 0.07118075f)),
        ("fph_basicgloves_m.prefab", false) => new(new Vector3(-0.09692322f, 0.01724233f, -0.11550507f),
            new Quaternion(-0.21236069f, 0.77080573f, 0.11058493f, 0.59036636f), new Vector3(0.41696305f, 0.41691018f, 0.04083265f)),
        ("fph_basicgloves_m.prefab", true) => new(new Vector3(-0.09532228f, 0.00046156f, 0.11496454f),
            new Quaternion(-0.27794579f, 0.77346255f, -0.06470450f, -0.56596392f), new Vector3(0.38005521f, 0.59278153f, 0.05899719f)),
        _ => default
    };
}
