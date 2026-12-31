using Il2Cpp;
using UnityEngine;
#if WINTERMUTE
using WaterMeasure=TLDVR.Core.WintermuteLitres;
#else
using WaterMeasure=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
#endif

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // One world vessel owns one visible portion until native cooking takes over.
    // The slot and native gear identity address the separate snow record.
    private readonly List<SnowCarry> coldSnow=new();
    private float nextColdCheck;
    private void LeaveSnow(SnowCarry from,GearPlacePoint point=null)
    {
        if(!from.view || !from.vessel || from.vessel.m_InPlayerInventory || !(from.amount>WaterMeasure.Zero))return;
        coldSnow.Add(new SnowCarry{seat=point,vessel=from.vessel,view=from.view,amount=from.amount,loads=from.loads});
        from.view=null;
        from.Empty();
        nextColdCheck=0;
    }
    private void CheckSnow()
    {
        if(!handTrial)return;
        // Transfer before SnowMotion sees a change of hand and destroys the mesh.
        for(int i=0;i<2;i++){
            var s=scoops[i];
            if(s.view && s.vessel && s.vessel!=(i==0?_leftPhysicalGrab:_rightPhysicalGrab).HeldItem)LeaveSnow(s);
        }
        if(coldSnow.Count==0)return;
        float now=Time.unscaledTime;
        bool poll=now>=nextColdCheck;
        if(poll)nextColdCheck=now+.16f;
        for(int i=coldSnow.Count-1;i>=0;i--){
            var s=coldSnow[i];
            var gear=s.vessel;
            if(gear && s.view && !gear.m_InPlayerInventory){
                var pot=gear.m_CookingPotItem;
                int side=gear==_leftPhysicalGrab.HeldItem?0:gear==_rightPhysicalGrab.HeldItem?1:-1;
                if(!poll && side<0)continue;
                if(pot && !pot.m_GearItemBeingCooked && !pot.IsCookingSomething() &&
                   !(pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero) &&
                   !(pot.m_LitersSnowBeingMelted>WaterMeasure.Zero)){
                    if(side>=0){
                        var hand=scoops[side];
                        hand.Empty();hand.view=s.view;hand.amount=s.amount;
                        hand.vessel=gear;hand.loads=s.loads;s.view=null;
                    }else{
#if !WINTERMUTE
                        var seat=s.seat && s.seat.GetPlacedGear()==gear?s.seat:pot.GetGearPlacePoint();
                        if(!seat || seat.GetPlacedGear()!=gear)continue;
                        // ItemPlaced owns the native fire link, including on cold stones.
                        // Never reattach by proximity or overwrite a second recipe.
                        if(!pot.IsAttachedToGearPlacePoint())continue;
                        // World drops have no ID until the game assigns one.
                        // Ask once, while seated, before the next scene save.
                        if(!s.identityChecked && !pot.AttachedFireIsBurning() && CanScoop(pot)){
                            s.identityChecked=true;
                            try{
                                if(!snowIoOff && snowMain!=0 &&
                                    string.IsNullOrEmpty(ObjectGuid.GetGuidFromGameObject(gear.gameObject,false)))
                                    gear.ForceGUIDSetup();
                            }catch(Exception e){StopSnowRecords(e);}
                        }
#endif
                        if(!pot.AttachedFireIsBurning() || !CanScoop(pot))continue;
                        var amount=s.amount>pot.m_WaterCapacity?pot.m_WaterCapacity:s.amount;
                        pot.StartMeltingSnow(amount);
                        if(!(pot.m_LitersSnowBeingMelted>WaterMeasure.Zero) && !pot.IsCookingSomething())continue;
                        LoggerInstance.Msg($"VR cold vessel melt id={gear.GetInstanceID()} strokes={s.loads} amount={amount}");
                    }
                }
            }
            s.Empty();coldSnow.RemoveAt(i);
        }
    }
}