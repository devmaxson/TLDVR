namespace TLDVR.Core;

// The three Tales rigs share the original joints and use shorter renderer names.
// Detached mesh objects are named Part-<index>-<original renderer>.
internal static class RevolverParts
{
    internal static bool Variant(string gear) =>
        gear is "GEAR_RevolverGreen" or "GEAR_RevolverFancy" or "GEAR_RevolverStubNosed";

    internal static bool Cylinder(string part, bool variant) =>
        part.EndsWith(variant ? "-cylinder" : "revolver44mag_cylinder_geo", StringComparison.Ordinal);

    internal static bool Extractor(string part, bool variant) =>
        part.EndsWith(variant ? "-ejectorRod" : "ejectorRod_geo", StringComparison.Ordinal);

    internal static bool Indexed(string part, bool variant) =>
        Cylinder(part, variant) || part.Contains("Cartridge", StringComparison.Ordinal);

    internal static bool Moving(string part, bool variant) =>
        Indexed(part, variant) || Extractor(part, variant)
        || part.EndsWith(variant ? "-crane" : "crane_geo", StringComparison.Ordinal)
        || part.Contains("Casing", StringComparison.Ordinal);
}
