using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool _p5AmmoSaveHookAttempted;
    private void TryInstallP5AmmoSaveBoundary()
    {
        if(_p5AmmoSaveHookAttempted)return;
        _p5AmmoSaveHookAttempted=true;
        try{
            // Installed2.55 E5E3F0 is the full common SaveGame entry, preceding
            // coroutine/global/scene serialization. Do not alter serialized data.
            _harmony.Patch(typeof(SaveGameSystem).GetMethod("SaveGame",new[]{typeof(string),typeof(string)}),
                prefix:new HarmonyMethod(typeof(CoreMod).GetMethod(nameof(P5BeforeNativeAmmoSave),BindingFlags.Static|BindingFlags.NonPublic)));
            LoggerInstance.Msg("P5-AMMO-SAVE native-save-boundary installed=True nativePickupReturn=True saveResultOverride=False");
        }catch(Exception e){LoggerInstance.Warning($"P5-AMMO-SAVE hook unavailable: {e.GetType().Name}:{e.Message}");}
    }
    private static void P5BeforeNativeAmmoSave()
    {
        var c=Instance;
        if(c?._sessionStarted!=true)return;
        var pouch = c._p5AmmoPouch;
        var reservation = pouch?.ReservedRound;
        if (pouch?.ReservedHand?.HeldItem != reservation)
            reservation = null;
        try{
            // A player-owned single-round reservation is an inventory
            // transaction, not abandoned world loot. Cancel it through the
            // existing native pickup before TLD snapshots either owner.
            c.P5ReturnOwnedRound("native-save-before-serialization");
        }catch(Exception e){c.P5AmmoPouchFault(e);}

        // A genuine loose World cartridge can be held in either hand. A
        // refusal or fault for one source must leave the other hand eligible.
        // The reservation already had its own native pickup attempt above.
        foreach (var hand in new[] { c._leftPhysicalGrab, c._rightPhysicalGrab })
        {
            try
            {
                var gear = hand?.HeldItem;
                if (gear != reservation && IsP5SingleLiveAmmo(gear))
                    c.CommitP5AmmoHandToNativeInventory(hand, gear, "native-save-world-cartridge");
            }
            catch (Exception e) { c.P5AmmoPouchFault(e); }
        }
    }
    private static bool IsP5RifleSingleWorldGear(GearItem gear)
    {
        return gear!=null&&gear.name=="GEAR_RifleAmmoSingle"
            &&gear.m_AmmoItem?.m_AmmoForGunType==GunType.Rifle
            &&gear.m_StackableItem?.m_DefaultUnitsInItem==1
            &&!gear.m_InPlayerInventory&&!gear.IsInsideContainer();
    }
    private void RestoreP5LoadedRifleRound(GearItem gear)
    {
        // Native GearItemSaveDataProxy stores position/rotation and
        // NonInteractive, but not the qualified VR world presentation scale.
        // Use the existing idempotent profile normalizer at scene admission.
        NormalizeVrWorldGearScale(gear);
        if(!gear.CanInteract&&!gear.IsDummy()&&!gear.m_CantDropItem
            &&!gear.IsAttachedToPlacePoint()&&gear.AllowedInInventory()){
            // This genuine loose single cartridge uses TLD's own active/player
            // hierarchy initializer (850990), not a CanInteract/flag override.
            // It also permits recovery of an older saved held reservation.
#if !WINTERMUTE
            gear.InitializeInteraction();
#endif
            LoggerInstance.Msg($"P5-AMMO-SAVE loaded-world-round nativeInitialize=True interactive={gear.CanInteract} scale={gear.transform.lossyScale.ToString("F7")}");
        }
    }
}
