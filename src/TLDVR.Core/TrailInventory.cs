using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool guideHasPack,guideOnlyCan,guidePackTrigger;
    private int shoulderArt;
    private UILabel guideKey;
    private UITexture guideDisc;
    private Texture2D guideButton;
    private string guideButtonName;
    private string[] guideWords;

    // Sample the game once when the player opens the guide, after the load
    // barrier. Keep a stable order while going back and forth through it.
    private void ReadTrailInventory(bool afterSpawn=false){
        bool bandage=false,pot=false,can=false,light=false,ammo=false,strap=false,pending=false;
        int available=0,longItems=0,raw=0,owned=0;
        shoulderArt=0;
        try{
            var inv=GameManager.GetInventoryComponent();
            var pm=GameManager.GetPlayerManagerComponent();
            pending=!afterSpawn && pm && pm.GetShouldApplyStartGear();
            if(!pending && inv && pm && inv.m_Items!=null)foreach(var entry in inv.m_Items){
                raw++;
                var gear=entry?.m_GearItem;
                if(!gear || !gear.m_InPlayerInventory)continue;
                owned++;
                var name=SafeGearName(gear,null);
                if(name=="GEAR_TechnicalBackpack")strap=true;
                if(!PackAllowed(gear,pm))continue;
                available++;
                if(ChestLight(gear))light=true;
                if((name is "GEAR_RecycledCan" or "GEAR_CookingPot") && CanScoop(gear.m_CookingPotItem)){
                    if(name=="GEAR_RecycledCan")can=true;else pot=true;
                }
                var aid=gear.m_FirstAidItem;
                if(aid && aid.m_AppliesBandage && aid.m_UnitsPerUse>0 && (gear.m_StackableItem?.m_Units??1)>=aid.m_UnitsPerUse)bandage=true;
                if(SlotAcceptsGear(_p5WeaponSlots[2],gear)){
                    longItems++;
                    if(shoulderArt==0 || gear==_p5WeaponSlots[2].Gear)
                        shoulderArt=IsBowGear(gear)?17:gear.m_GunItem?15:13;
                }
                if(gear.m_GunItem?.m_GunType is GunType.Rifle or GunType.Revolver)
                    ammo|=inv.GetAmmoAvailableForWeapon(gear)>0;
            }
        }catch(Exception e){LoggerInstance.Warning("Guide inventory incomplete: "+e.Message);}
        guideOnlyCan=!pot && can;
        guideWaiting=!afterSpawn && raw==0;
        // The standard pack is always usable in Survival, even without
        // the Technical Backpack upgrade. Practice needs an actual item.
        guideHasPack=!packFailed && (available>0 || guideWaiting);
        guidePackTrigger=!strap && (longItems>1 || P5OwnsInventoryGear(_p5WeaponSlots[3].Gear));
        guidePages.Plan(guideHasPack,pot||can,bandage,ammo,shoulderArt!=0,light);
        LoggerInstance.Msg($"Survival guide inventory raw={raw} owned={owned} count={available} can={can} pot={pot} bandage={bandage} shoulder={shoulderArt} ammo={ammo} light={light} pages={guidePages.Length}");
    }

    private void SetWheelButton(){
        var key=BoundKey(false,false,true);
        if(guideButtonName!=key){
            if(guideButton)UnityEngine.Object.Destroy(guideButton);
            guideButton=null;
            guideButtonName=key;
            if(key is "A" or "B" or "X" or "Y")guideButton=ActionDisc(key);
        }
        guideDisc.mainTexture=guideButton;
        guideDisc.gameObject.SetActive(guideButton!=null);
        guideKey.text=guideButton?"":string.IsNullOrWhiteSpace(key)?guideWords[33]:key;
        guideBody.text=guideWords[vrPrefs.RadialStick?25:24].Replace("@",string.IsNullOrWhiteSpace(key)?guideWords[33]:key);
    }
}
