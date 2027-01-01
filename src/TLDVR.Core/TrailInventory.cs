using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private int shoulderArt;
    private UILabel guideKey;
    private UITexture guideDisc;
    private Texture2D guideButton;
    private string guideButtonName;
    private string[] guideWords;

    // Sample the playable save once, after the game's own start gear grant.
    private void ReadTrailInventory(){
        bool light=false,strap=false;
        int available=0,raw=0,owned=0;
        shoulderArt=0;
        var inv=GameManager.GetInventoryComponent();
        var pm=GameManager.GetPlayerManagerComponent();
        if(inv && pm && inv.m_Items!=null)foreach(var entry in inv.m_Items){
            raw++;
            var gear=entry?.m_GearItem;
            if(!gear || !gear.m_InPlayerInventory)continue;
            owned++;
            if(SafeGearName(gear,null)=="GEAR_TechnicalBackpack")strap=true;
            if(!PackAllowed(gear,pm))continue;
            available++;
            if(ChestLight(gear))light=true;
            if(gear==_p5WeaponSlots[2].Gear && SlotAcceptsGear(_p5WeaponSlots[2],gear))
                shoulderArt=IsBowGear(gear)?17:gear.m_GunItem?15:13;
        }
        bool usable=TrailPages.CanPractisePack(strap,packFailed);
        guidePages.Plan(usable,shoulderArt!=0,light && !lampFault);
        LoggerInstance.Msg($"Survival guide inventory raw={raw} owned={owned} count={available} shoulder={shoulderArt} light={light} pages={guidePages.Length} backpack={strap} frame={Time.frameCount} fade={CameraFade.CurrentAlpha}");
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
