using Il2Cpp;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static void InitializeP5NativeRifleCasingInteraction(GearItem gear)
    {
        // Genuine installed fired casing: native flat target selection calls
        // SetCurrentInteraction -> IInteraction.InitializeInteraction before
        // dispatch. Direct VR physical candidates otherwise see its stale false
        // cache. Use that native initializer, never an eligibility override.
        // All ordinary P3 loose-world/owner/container checks ran in the caller.
        if (gear?.name != "GEAR_RifleAmmoCasing"
            || gear.m_AmmoCasingItem?.m_AmmoForGunType != GunType.Rifle
            || gear.NonInteractive || gear.m_InPlayerInventory
            || !gear.gameObject.activeSelf
            || gear.transform.IsChildOf(GameManager.GetPlayerObject().transform)) return;
#if !WINTERMUTE
        gear.InitializeInteraction();
#endif
    }
}
