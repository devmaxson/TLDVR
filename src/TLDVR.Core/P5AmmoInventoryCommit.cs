using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool CommitP5AmmoHandToNativeInventory(PhysicalHandGrabState hand,GearItem gear,string reason)
    {
        if(hand?.HeldItem!=gear||gear==null)return false;
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        var pm=GameManager.GetPlayerManagerComponent();
        if(anchor==null||pm==null)return false;
        int id=SafeInstanceId(gear);
        var type=gear.m_AmmoItem.m_AmmoForGunType;
        int before=CountP5NativeAmmoUnits(type);
        bool committed=false;
        try{
            // Reuse protected P3's proved atomic backpack transaction. A
            // dynamic World release followed by non-immediate pickup can leave
            // a serialized World source alongside the restored native stack.
            PrepareHeldPhysicalItemForNativeStow(hand,gear,anchor);
            bool accepted=pm.ProcessPickupItemInteraction(gear,forceEquip:false,forceEquipImmediate:true,skipAudio:true);
            if(accepted){
                committed=true;
                int after=CountP5NativeAmmoUnits(type);
                if(after!=before+1)throw new System.InvalidOperationException("Native single-ammo commit did not restore exactly one real inventory unit");
                // Native stack merge has already consumed this exact source,
                // but Unity destruction runs later in the frame.72 observed
                // the accepted source still active/outside inventory while a
                // same-frame native Save serialized it again. Retire only that
                // proven consumed World presentation before serialization.
                bool retired=false;
                if(TryGetLiveGearItem(gear,out var consumed)&&!consumed.m_InPlayerInventory&&consumed.gameObject.activeSelf){
                    consumed.gameObject.SetActive(false);retired=true;
                }
                CompleteHeldPhysicalItemNativeStow(hand,gear,id);
                LoggerInstance.Msg($"P5-AMMO-INVENTORY nativeAtomicCommit=True reason={reason} source={id} units={before}->{after} consumedSourceRetired={retired} worldReleaseBeforeCommit=False nativeQuantityWrites=False");
                return true;
            }
        }catch{
            if(!committed&&TryGetLiveGearItem(gear,out var live)&&live.gameObject.activeInHierarchy&&!live.m_InPlayerInventory)
                RestoreHeldPhysicalItemAfterNativeStowFailure(hand,live,anchor);
            else CompleteHeldPhysicalItemNativeStow(hand,gear,id);
            throw;
        }
        if(TryGetLiveGearItem(gear,out var remaining)&&remaining.gameObject.activeInHierarchy&&!remaining.m_InPlayerInventory)
            RestoreHeldPhysicalItemAfterNativeStowFailure(hand,remaining,anchor);
        else CompleteHeldPhysicalItemNativeStow(hand,gear,id);
        return false;
    }
    private static int CountP5NativeAmmoUnits(GunType type)
    {
        int units=0;
        foreach(var entry in GameManager.GetInventoryComponent().m_Items){
            var gear=entry?.m_GearItem;
            if(gear!=null&&gear.m_InPlayerInventory&&gear.m_AmmoItem?.m_AmmoForGunType==type)
                units+=gear.m_StackableItem?.m_Units??1;
        }
        return units;
    }
    private static bool IsP5SingleLiveAmmo(GearItem gear)
    {
        if(gear?.m_AmmoItem==null||gear.m_StackableItem?.m_DefaultUnitsInItem!=1||gear.m_StackableItem.m_Units!=1)return false;
        return gear.m_AmmoItem.m_AmmoForGunType==GunType.Rifle||gear.m_AmmoItem.m_AmmoForGunType==GunType.Revolver
            ||gear.m_AmmoItem.m_AmmoForGunType==GunType.FlareGun;
    }
}
