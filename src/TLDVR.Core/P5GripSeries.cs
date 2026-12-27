using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Keep reading item-specific poses from older calibration files.
    private const string GripSeriesKeyPrefix = "f8-item:";
    private int _gripSeriesSavedCount;
    private static string GripSeriesKey(GearItem gear, string legacyKey) =>
        $"{GripSeriesKeyPrefix}{gear.name}:{legacyKey}";
}
