using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Measured on 2.61. Rotated children and active food-state renderers
    // expand the local *renderer box*, but not the original contact surface.
    // These are additional allowed sizes after identity and mesh validation.
    private static bool HasAlternateLooseBounds(string name, Vector3 actual)
    {
        var expected = name switch
        {
            "GEAR_Burdock" => new Vector3(.1822f, .1385f, .4869f),
            "GEAR_Carrot" => new Vector3(.0886f, .1022f, .3209f),
            "GEAR_Potato" => new Vector3(.1513f, .2000f, .2092f),
            "GEAR_PotatoCooked" => new Vector3(.1513f, .1910f, .2037f),
            "GEAR_CannedBeans" => new Vector3(.1184f, .2400f, .1192f),
            "GEAR_CannedCorn" or "GEAR_PinnacleCanPeaches" => new Vector3(.1545f, .2400f, .1544f),
            "GEAR_CannedPineapple" => new Vector3(.1545f, .1896f, .1544f),
            "GEAR_CondensedMilk" => new Vector3(.1396f, .1896f, .1375f),
            "GEAR_RawBurbot" => new Vector3(.2463f, .1804f, .6686f),
            "GEAR_RawGoldeye" => new Vector3(.1870f, .1070f, .3606f),
            "GEAR_RawLakeWhiteFish" => new Vector3(.4706f, .2910f, 1.6175f),
            "GEAR_RawRedIrishLord" => new Vector3(.2383f, .1979f, .4150f),
            "GEAR_RawRockfish" => new Vector3(.2608f, .1434f, .4191f),
            "GEAR_Stick" => new Vector3(.2593f, .2721f, .8613f),
            _ => Vector3.zero,
        };
        return expected != Vector3.zero && (actual - expected).sqrMagnitude <= .006f * .006f;
    }
}
