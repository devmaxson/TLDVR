using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static void CompleteP5LanternWorldLightHandoff(GearItem gear)
    {
        var lamp=gear?.m_KeroseneLampItem;
        var intensity=lamp?.m_IntensityComponent;
        if(lamp==null || !lamp.IsOn() || gear.m_IsHidden
            || intensity==null || intensity.m_GearItem!=gear) return;
        // Matched160 first release: held cached intensity=0, ReleaseReturned=0,
        // next rendered frame=.85534. Later release retains .85318. Installed
        // KeroseneLampIntensity.Update RVA7A0680 checks Gear.m_IsHidden at7A0819
        // and skips all authored intensity evaluation while native Gear is hidden.
        // Re-evaluate this now-visible WORLD owner at its completed native handoff,
        // using the actual native fuel/state/gradients/light/particle calculation.
        // No fuel tick, synthetic value, delay, forced-on state or glass rewrite.
        try{intensity.Update();}
        catch(Exception e)
        {
            // Do not interrupt the already-existing native world/glass/grace
            // restoration if an optional visual owner becomes unavailable.
            Instance?.LoggerInstance.Warning($"P5 Lantern native light handoff unavailable: {e.GetType().Name}");
        }
    }
}
