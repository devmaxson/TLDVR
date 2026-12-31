using Il2Cpp;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private int CommitP5PhysicalRoundToNativeGun(P5ManualReload s,PhysicalHandGrabState hand,GearItem ammo)
    {
        var gun=s.Gear.m_GunItem;var inventory=GameManager.GetInventoryComponent();
        if(hand.HeldItem!=ammo||ammo.m_InPlayerInventory||!IsP5SingleLiveAmmo(ammo))
            throw new InvalidOperationException("Exact native held single-round ownership required");
        int id=SafeInstanceId(ammo),condition=ammo.GetRoundedCondition();
        int before=gun.NumRoundsInClip(),stock=inventory.GetAmmoAvailableForWeapon(s.Gear);
        // Native Inventory.RemoveAmmoForWeapon selects BEST Backpack quality,
        // not the physical cartridge. Native40 proved37% held ->100% loaded.
        // Transfer this real one-unit world payload directly through the native
        // clip operation, preserving its actual native condition. No spare
        // inventory entry, quality, counter or selected ammo type is rewritten.
        gun.AddRoundsToClip(1,condition);
        if(gun.NumRoundsInClip()!=before+1||gun.GetAmmoCondition(before)!=condition)
            throw new InvalidOperationException("Native exact-round clip operation did not preserve its actual payload");
        // Retire the proved consumed source before any optional label cleanup
        // or same-frame save. Original GearManager performs world/save removal.
        ammo.gameObject.SetActive(false);
        try{CompleteHeldPhysicalItemNativeStow(hand,ammo,id);}
#if WINTERMUTE
        finally{hand.Clear();GearManager.DestroyGearObject(ammo.gameObject);}
#else
        finally{hand.Clear();GearManager.DestroyGearObject(ammo);}
#endif
        if(inventory.GetAmmoAvailableForWeapon(s.Gear)!=stock)
            throw new InvalidOperationException("Physical cartridge transfer changed unrelated Backpack ammunition");
        return condition;
    }
}
