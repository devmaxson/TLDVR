using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private float startLoadoutUntil;
    private PracticeSite guideSite;

    // Arm only at confirmed new Survival creation, independently of accepting
    // the lesson. The native start-gear grant is skipped during save restores.
    private static void StartLoadoutGranted(){
        var c=Instance;
        if(c==null || c.startLoadoutUntil<=0)return;
        try{c.SeedStartLoadout();}
        catch(Exception e){c.LoggerInstance.Warning("Start holsters left to normal inventory refresh: "+e.Message);}
    }

    private void SeedStartLoadout(){
        float until=startLoadoutUntil;
        startLoadoutUntil=0;
        if(until<=0 || Time.realtimeSinceStartup>until || !handTrial || viewOnly ||
           _p5SlotFault || SaveGameSystem.IsRestoreInProgress())return;
        var inv=GameManager.GetInventoryComponent();
        var pm=GameManager.GetPlayerManagerComponent();
        if(inv?.m_Items==null || !pm)return;
        var choices=new List<GearItem>();
        var rounds=new List<int>();
        var kinds=new List<ShoulderGear>();
        GearItem revolver=null,flare=null,knife=null,light=null;
        int knifeRank=int.MaxValue;
        bool pack=false;
        foreach(var entry in inv.m_Items){
            var g=entry?.m_GearItem;
            if(!g || !g.m_InPlayerInventory)continue;
            var name=SafeGearName(g,null);
            if(name=="GEAR_TechnicalBackpack")pack=true;
            if(!PackAllowed(g,pm))continue;
            if(SlotAcceptsGear(_p5WeaponSlots[0],g) &&
               (!revolver || TrailTraining.PreferLoaded(SlotClip(g),SlotClip(revolver))))revolver=g;
            if(SlotAcceptsGear(_p5WeaponSlots[1],g))flare??=g;
            if(ChestLight(g))light??=g;
            int rank=Array.IndexOf(bodyPockets[1].GearNames,name);
            if(rank>=0 && rank<knifeRank){knifeRank=rank;knife=g;}
            if(!SlotAcceptsGear(_p5WeaponSlots[2],g) || choices.Any(other=>other==g))continue;
            choices.Add(g);rounds.Add(SlotClip(g));
            kinds.Add(IsBowGear(g)?ShoulderGear.Bow:g.m_GunItem?ShoulderGear.Rifle:ShoulderGear.Hatchet);
        }
        var (right,left)=TrailTraining.Choose(kinds,pack,rounds);
        SetTechnicalStrap(pack);
        // Only bind references to granted GearItems. Never equip, drop, clone
        // or rewrite a saved mount, including on an invitation skip.
        if(revolver)AssignWeaponSlot(_p5WeaponSlots[0],revolver);
        if(flare)AssignWeaponSlot(_p5WeaponSlots[1],flare);
        if(right>=0)AssignWeaponSlot(_p5WeaponSlots[2],choices[right]);
        if(left>=0)AssignWeaponSlot(_p5WeaponSlots[3],choices[left]);
        if(knife)bodyPockets[1].Source=knife;
        if(light)lampPocket.Gear=light;
        LoggerInstance.Msg($"Survival starting holsters right={(right<0?"-":kinds[right].ToString())} left={(pack?"pack":left<0?"-":kinds[left].ToString())} revolver={revolver!=null} flare={flare!=null} knife={knife!=null} light={light!=null}");
    }
}
