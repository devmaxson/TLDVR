using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
#if WINTERMUTE
using ItemLiquidVolume=System.Single;
using WaterMeasure=TLDVR.Core.WintermuteLitres;
#else
using ItemLiquidVolume=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
using WaterMeasure=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
#endif

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // A placed-looking skillet can be ordinary world loot in an existing save.
    // The trigger colliders used to find the stove must survive this second scan.
    private Il2CppReferenceArray<Collider> burnerContents;
    private bool OccupiedBurner(CookingSlot slot,GearItem arriving, GearItem required=null)
    {
        if(!slot || !slot.isActiveAndEnabled)return true;
        var point=slot.m_GearPlacePoint;
        if(!point || point.GetPlacedGear())return true;
        var origin=point.transform.position;
        burnerContents??=new(40);
        int count=Physics.OverlapSphereNonAlloc(origin+Vector3.up*.053f,.108f,burnerContents,
            ~(1<<MotionHandsLayer),QueryTriggerInteraction.Collide);
        if(count==burnerContents.Length)return true;
        GearItem found=null;
        for(int i=0;i<count;i++){
            var hit=burnerContents[i];
            var gear=hit?hit.GetComponentInParent<GearItem>():null;
            if(!gear || gear==arriving || gear==found || gear.m_InPlayerInventory || !gear.m_CookingPotItem ||
                !gear.gameObject.activeInHierarchy || gear.IsDummy() || gear.m_CookingPotItem.IsDummyPot() ||
                IsGearOwnedByEitherVrHand(gear))continue;
            var delta=gear.transform.position-origin;
            if(delta.y<-.027f || delta.y>.11f || delta.x*delta.x+delta.z*delta.z>.079f*.079f)continue;
            if(found)return true; // Ambiguous. Never choose between two overlapping vessels.
            found=gear;
        }
        if(!found)return false;
        // Only a deliberate trigger on the stove/vessel or a placement attempt
        // can seat a stationary, empty vessel already aligned with this point.
        if(required && found!=required)return true;
        var pot=found.m_CookingPotItem;
        if(!slot.m_FireplaceHost || found.m_CantDropItem || found.m_LockedInContainer ||
            (found.transform.position-origin).sqrMagnitude>.034f*.034f ||
            found.IsAttachedToPlacePoint() || pot.IsAttachedToGearPlacePoint() ||
            pot.m_IsBeingInspected || pot.m_IsBeingPlaced || pot.m_GearItemBeingCooked ||
            pot.IsCookingSomething() || pot.GetFireBeingUsed() ||
            pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero || pot.m_LitersSnowBeingMelted>WaterMeasure.Zero)return true;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress ||
            !(point.m_AllowAllCookingItems?pm.CanPlaceCookingItemOnPoint(found):point.IsAllowedGearItem(found)) ||
            pm.GetGearPlacePoint(slot.gameObject,origin)!=point)return true;
        var rigid=found.GetComponent<Rigidbody>();
        if(rigid && !rigid.isKinematic && !rigid.IsSleeping())return true;
        var t=found.transform;
        var old=t.position;
        var rot=t.rotation;
        bool dynamic=rigid && !rigid.isKinematic;
        try{
            RemoveReleasedGearGuard(found.GetInstanceID(),true);
            found.DisablePhysics();
            t.SetPositionAndRotation(origin,point.transform.rotation);
            point.ItemPlaced(null,found);
        }finally{
            if(found && point && point.GetPlacedGear()!=found && !found.IsAttachedToPlacePoint()){
                t.SetPositionAndRotation(old,rot);
                if(dynamic)found.EnablePhysics();
            }
        }
        return true;
    }

    // A pot left on the ledge can still have an uninitialised interaction
    // cache. Only ask the game on a real grip edge in reach of its mesh.
    // The calling pickup path already checks container and ownership flags.
    private bool CanPrimeLoosePot(PhysicalHandGrabState hand,GearItem gear)
    {
        if(!handTrial || viewOnly || !gear.m_CookingPotItem || gear.NonInteractive ||
           !IsFreeInteractionHand(hand) || hand.NativeReleasePending || IsGearOwnedByEitherVrHand(gear))return false;
        var pot=gear.m_CookingPotItem;
        if(pot.IsDummyPot() || pot.IsAttachedToGearPlacePoint() || pot.m_IsBeingInspected ||
           pot.m_IsBeingPlaced || pot.m_GearItemBeingCooked || pot.IsCookingSomething() || pot.GetFireBeingUsed())return false;
        var controller=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        return controller && TryGetGearWorldVisualBounds(gear,out var bounds) &&
            bounds.SqrDistance(controller.position)<.135f*.135f && !DoorBetweenPlayerAndGear(gear);
    }

    // A pot left on the floor is ordinary loot. Never pull food or water
    // out of a cooking transaction, or take an apparently seated vessel
    // away from a player trying to open its fire menu.
    private bool LooseVesselInReach(GearItem gear)
    {
        if(!handTrial || viewOnly || SafeGearName(gear,null) is not ("GEAR_CookingPot" or "GEAR_RecycledCan" or "GEAR_Skillet") ||
           gear==mouthVessel || gear.m_LockedInContainer || gear.IsInsideContainer() || gear.IsDummy())return false;
        var pot=gear.m_CookingPotItem;
        if(!pot || pot==mouthWaterPot || pot.IsDummyPot() || pot.IsAttachedToGearPlacePoint() ||
           pot.IsBeingPlaced() || pot.m_IsBeingInspected || pot.GetFireBeingUsed() ||
           pot.m_GearItemBeingCooked || pot.IsCookingSomething() ||
           pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero || pot.m_LitersSnowBeingMelted>WaterMeasure.Zero)
            return false;
        var centre=gear.transform.position;
        int n=NearHearth(centre,.12f);
        if(n>=hearthHits.Length)return false;
        for(int i=0;i<n;i++){
            var hit=hearthHits[i];
            var slot=hit?hit.GetComponentInParent<CookingSlot>():null;
            if(!slot || !slot.m_GearPlacePoint)continue;
            Vector3 offset=centre-slot.m_GearPlacePoint.transform.position;
            if(Mathf.Abs(offset.y)<.13f && offset.x*offset.x+offset.z*offset.z<.115f*.115f){
                // A loose pan spawned on a cold empty seat is still world loot.
                // Never pull an attached vessel or reach through another pot.
                if(slot.m_GearPlacePoint.GetPlacedGear() || slot.CanCookingSlotBeUsed())return false;
            }
        }
        return true;
    }

    private void CheckCoveredBurner(GameObject target)
    {
        if(!target || !handTrial || viewOnly || _menuWasOpen || !Application.isFocused)return;
        try{
            var gear=target.GetComponentInParent<GearItem>();
            if(gear){
                if(!gear.m_CookingPotItem || gear.IsAttachedToPlacePoint() || gear.m_InPlayerInventory)return;
                int count=NearHearth(gear.transform.position,.097f);
                for(int i=0;i<count;i++){
                    var hit=hearthHits[i];
                    var slot=hit?hit.GetComponentInParent<CookingSlot>():null;
                    if(!slot || !slot.m_GearPlacePoint ||
                        (slot.m_GearPlacePoint.transform.position-gear.transform.position).sqrMagnitude>.034f*.034f)continue;
                    OccupiedBurner(slot,null,gear);
                    return;
                }
                return;
            }
            var plate=target.GetComponentInParent<CookingSlot>();
            if(plate){OccupiedBurner(plate,null);return;}
#if !WINTERMUTE
            var host=target.GetComponentInParent<FireplaceInteraction>();
            if(!host || host.m_CookingSlots==null)return;
            foreach(var slot in host.m_CookingSlots)OccupiedBurner(slot,null);
#else
        var host=WintermuteFire.Resolve(target);
        if(!host)return;
        foreach(var slot in WintermuteFire.Owner(host).GetComponentsInChildren<CookingSlot>(false))
            if(slot && slot.m_FireplaceHost==host)OccupiedBurner(slot,null);
#endif
        }catch(Exception e){
            if(_itemPoseDiagnosticBudget-->0)LoggerInstance.Warning("Existing vessel verification: "+e.Message);
        }
    }
}
