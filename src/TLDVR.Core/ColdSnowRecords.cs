#if !WINTERMUTE
using Il2Cpp;
using UnityEngine;
using HarmonyLib;
using System.Text.Json;
using System.IO;
using Il2CppTLD.IntBackedUnit;
using Il2CppTLD.PDID;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private sealed class ColdScene
    {
        internal string Slot,Scene;
        internal uint Game;
        internal long Before;
        internal float Until,Next;
        internal List<SnowRecord> Rows;
    }
    private ColdScene snowSave,snowLoad;
    private int snowMain;
    private bool snowIoOff;
    private void InstallSnowRecords()
    {
        if(!handTrial || viewOnly || snowMain!=0)return;
        snowMain=Environment.CurrentManagedThreadId;
        try{
            _harmony.Patch(AccessTools.Method(typeof(SaveGameSystem),"SaveSceneData",new[]{typeof(SlotData),typeof(string)}),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(SnowSavedScene)));
            _harmony.Patch(AccessTools.Method(typeof(SaveGameSystem),"LoadSceneData",new[]{typeof(string),typeof(string)}),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(SnowLoadedScene)));
        }catch(Exception e){StopSnowRecords(e);}
    }
    private void StopSnowRecords(Exception e){
        snowLoad=snowSave=null;
        if(snowIoOff)return;
        snowIoOff=true;
        try{LoggerInstance.Warning("Cold snow records disabled: "+e.Message);}catch{}
    }
    private string SnowFile(string slot){
        if(string.IsNullOrEmpty(vrFile) || slot==null || !slot.StartsWith("sandbox",StringComparison.Ordinal) ||
            slot.Length<=7 || slot.Length>17 || slot.Skip(7).Any(x=>x<'0'||x>'9'))return null;
        return Path.Combine(Path.GetDirectoryName(vrFile),"ColdSnow-"+slot+".json");
    }
    private static long SnowStamp(string slot){
        var stamp=SaveGameSlots.GetTimestampForSlot(slot);
        return stamp.Year>=2000?stamp.Ticks:0;
    }
    private static List<SnowRecord> SnowRows(string path){
        if(!File.Exists(path))return new();
        if(new FileInfo(path).Length>49152)throw new InvalidDataException("Large snow record");
        var data=JsonSerializer.Deserialize<List<SnowRecord>>(File.ReadAllText(path));
        if(data==null || data.Count>64)throw new InvalidDataException("Invalid cold snow data");
        return data;
    }

    private static void SnowSavedScene(SlotData __0,string __1)
    {
        var c=Instance;
        if(c==null || c.snowIoOff || c.snowMain!=Environment.CurrentManagedThreadId)return;
        try{
            string slot=SaveGameSystem.GetCurrentSaveName();
            var path=c.SnowFile(slot);
            if(path==null || __0==null || __0.m_InternalName!=slot || string.IsNullOrEmpty(__1))return;
            if(c.coldSnow.Count==0 && !File.Exists(path))return;
            var snap=new ColdScene{Slot=slot,Game=__0.m_GameId,Scene=__1,Before=SnowStamp(slot),
                Rows=new(),Until=Time.realtimeSinceStartup+30};
            foreach(var s in c.coldSnow){
                var g=s.vessel;
                if(!g || !s.view || g.m_InPlayerInventory || !(s.amount>ItemLiquidVolume.Zero))continue;
                var pot=g.m_CookingPotItem;
                if(!CanScoop(pot) || !pot.IsAttachedToGearPlacePoint())continue;
                var seat=pot.GetGearPlacePoint();
                if(!seat || seat.GetPlacedGear()!=g)continue;
                string guid=ObjectGuid.GetGuidFromGameObject(g.gameObject,false);
                if(string.IsNullOrEmpty(guid))continue;
                var p=g.transform.position;
                snap.Rows.Add(new SnowRecord{Slot=slot,Game=snap.Game,Scene=__1,Guid=guid,
                    X=p.x,Y=p.y,Z=p.z,Kind=g.name,Amount=s.amount.ToQuantity(1f)});
            }
            c.snowSave=snap;
        }catch(Exception e){c.StopSnowRecords(e);}
    }

    private static void SnowLoadedScene(string __0,string __1,bool __result)
    {
        var c=Instance;
        if(c==null || c.snowIoOff || c.snowMain!=Environment.CurrentManagedThreadId)return;
        try{
            c.snowLoad=null;
            if(!__result || string.IsNullOrEmpty(__1) || c.SnowFile(__0)==null)return;
            c.snowLoad=new ColdScene{Slot=__0,Scene=__1};
        }catch(Exception e){c.StopSnowRecords(e);}
    }

    // Only the main thread touches Unity. A save request alone cannot commit
    // anything. A failed or reverted save cannot match a new timestamp.
    private void ResolveSnowRecords()
    {
        try {
            float now=Time.realtimeSinceStartup;
            var s=snowSave;
            if(s!=null && now>=s.Next){
                s.Next=now+.25f;
                var stamp=SnowStamp(s.Slot);
                if(stamp>0 && stamp>s.Before && SaveGameSlots.GetSaveSlotFromName(s.Slot)?.m_GameId==s.Game){
                    snowSave=null;
                    var path=SnowFile(s.Slot);
                    var rows=SnowRecord.Next(SnowRows(path),s.Rows,s.Slot,s.Game,s.Before,stamp,s.Scene);
                    if(rows.Count!=0 || File.Exists(path)){
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllText(path+".new",JsonSerializer.Serialize(rows));
                        File.Move(path+".new",path,true);
                    }
                }else if(now>s.Until)snowSave=null;
            }
            var l=snowLoad;
            if(l==null || now<l.Next || _titleActive || _p5LoadingPresentationActive || !SharedTrackedGameplay())return;
            if(SaveGameSystem.GetCurrentSaveName()!=l.Slot){snowLoad=null;return;}
            var slot=SaveGameSlots.GetSaveSlotFromName(l.Slot);
            if(slot==null){snowLoad=null;return;}
            if(l.Rows==null){
                l.Rows=SnowRows(SnowFile(l.Slot));
                l.Game=slot.m_GameId;l.Before=SnowStamp(l.Slot);l.Until=now+3;
                l.Rows.RemoveAll(r=>r==null || r.Slot!=l.Slot || r.Game!=l.Game || r.Scene!=l.Scene ||
                    r.Stamp!=l.Before || string.IsNullOrEmpty(r.Guid));
            }
            if(now>l.Until || slot.m_GameId!=l.Game || l.Before!=SnowStamp(l.Slot)){snowLoad=null;return;}
            l.Next=now+.35f;
            for(int i=l.Rows.Count-1;i>=0;i--){
                var r=l.Rows[i];
                var go=PdidTable.GetGameObject(r.Guid);
                if(!go || !go.activeInHierarchy)continue;
                var g=go.GetComponent<GearItem>();
                if(!g || g.m_InPlayerInventory || g==_leftPhysicalGrab.HeldItem || g==_rightPhysicalGrab.HeldItem ||
                    coldSnow.Any(a=>a.vessel==g)){l.Rows.RemoveAt(i);continue;}
                var pot=g.m_CookingPotItem;
                if(!CanScoop(pot) || !pot.IsAttachedToGearPlacePoint())continue;
                var seat=pot.GetGearPlacePoint();
                if(!seat || seat.GetPlacedGear()!=g)continue;
                l.Rows.RemoveAt(i);
                var p=g.transform.position;
                if(!r.Fits(l.Slot,l.Game,l.Before,l.Scene,ObjectGuid.GetGuidFromGameObject(go,false),
                    g.name,p.x,p.y,p.z,pot.m_WaterCapacity.ToQuantity(1f)))continue;
                if(pot.m_MeltSnowMaterialsList==null || pot.m_MeltSnowMaterialsList.Length==0)continue;
                var carried=new SnowCarry{vessel=g,seat=seat,amount=ItemLiquidVolume.FromLiters(r.Amount)};
                try{carried.identityChecked=true;ShowSnowMesh(pot,carried);coldSnow.Add(carried);}
                catch{carried.Empty();throw;}
            }
            if(l.Rows.Count==0)snowLoad=null;
        } catch(Exception e){StopSnowRecords(e);}
    }
}
#endif
