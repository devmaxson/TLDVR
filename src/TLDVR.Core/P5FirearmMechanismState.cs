using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using System.Text.Json;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    // Only physical action/chamber identity metadata. All ammunition payloads,
    // conditions and quantities remain in the original native Gun/Inventory.
    private sealed class P5FirearmMechanismState
    {
        public GearItem Gear;
        public byte[] Chambers=new byte[6]; // empty/live/spent
        public List<int> Order=new();       // native FIFO live payload order
        public int RevolverPresentedChamber;
        public bool RifleNeedsCycle,RifleSpent,RifleVisitedRear;
        public bool RifleNativeReloadObserved;
        public string Slot;
    }
    private readonly Dictionary<IntPtr,P5FirearmMechanismState> _p5FirearmMechanisms=new();
    private bool _p5ManualRifleDischarge;
    private P5FirearmMechanismState P5Mechanism(GearItem gear,bool reconcile=true)
    {
        var gun=gear?.m_GunItem;if(gun==null)return null;
        if(!_p5FirearmMechanisms.TryGetValue(gun.Pointer,out var state)||state.Gear!=gear){
            // The native console/equip path and unassigned inventory weapons
            // can have no PDID yet. Establish it through the original game
            // operation once when this exact physical firearm gains metadata.
            // Never use the nullable legacy GUID or generate a parallel ID.
#if !WINTERMUTE
            gear.ForceGUIDSetup();
#else
        // Keep the session-local pointer when no native ObjectGuid exists.
#endif
            _p5FirearmMechanisms[gun.Pointer]=state=new P5FirearmMechanismState{Gear=gear};
        }
        if(reconcile&&gun.m_GunType==GunType.Revolver){
            int live=gun.NumRoundsInClip(),spent=gun.NumSpentCasingsInClip();
            if(state.Chambers.Count(v=>v==1)!=live||state.Chambers.Count(v=>v==2)!=spent
                ||state.Order.Count!=live){
                state.Chambers=new byte[6];state.Order.Clear();
                for(int i=0;i<6;i++){
                    state.Chambers[i]=(byte)(i<live?1:i<live+spent?2:0);
                    if(i<live)state.Order.Add(i);
                }
            }
        }
        return state;
    }
    private void InstallP5FirearmMechanismState()
    {
        try{
            HarmonyMethod H(string n)=>new(typeof(CoreMod).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic));
            _harmony.Patch(typeof(GunItem).GetMethod("Serialize",Type.EmptyTypes),postfix:H(nameof(P5SerializeMechanism)));
            _harmony.Patch(typeof(GunItem).GetMethod("Deserialize",new[]{typeof(string)}),postfix:H(nameof(P5DeserializeMechanism)));
            // Native Inventory uses GearItem's complete proxy. In this installed
            // binary its weapon serialization is inlined and bypasses the small
            // GunItem export. Attach only our metadata to that genuine payload.
            _harmony.Patch(typeof(GearItem).GetMethod("Serialize",new[]{typeof(bool)}),postfix:H(nameof(P5SerializeGearMechanism)));
            _harmony.Patch(typeof(GearItem).GetMethod("Deserialize",new[]{typeof(GearItemSaveDataProxy),typeof(bool)}),postfix:H(nameof(P5DeserializeGearMechanism)));
            _harmony.Patch(typeof(GunItem).GetMethod("HandleShellDischarge",Type.EmptyTypes),prefix:H(nameof(P5RifleDischargePrefix)));
            InstallP5RifleCasingPort();
        }catch(Exception e){P5ManualFault(e);}
    }
    private static void P5SerializeGearMechanism(GearItem __instance,GearItemSaveDataProxy __result)
    {
        if(__instance?.m_GunItem==null||__result==null)return;
        var payload=__result.m_WeaponItemSerialized;
        WriteP5MechanismMetadata(__instance,ref payload);
        if(payload!=__result.m_WeaponItemSerialized)__result.m_WeaponItemSerialized=payload;
    }
    private static void P5DeserializeGearMechanism(GearItem __instance,GearItemSaveDataProxy __0)
    {
        if(__instance?.m_GunItem!=null&&__0!=null){
            ReadP5MechanismMetadata(__instance,__0.m_WeaponItemSerialized);
            var c=Instance;
            if(c!=null&&c._p5FirearmMechanisms.TryGetValue(__instance.m_GunItem.Pointer,out var state)){
                // A saved exact slot tag outranks initial legacy inventory
                // discovery, including an asynchronous load with identical guns.
                var slot=c._p5WeaponSlots.FirstOrDefault(s=>s.Name==state.Slot&&s.Type==__instance.m_GunItem.m_GunType);
                var id=P5NativeWeaponIdentity(__instance);
                if(slot!=null&&!string.IsNullOrEmpty(id)){
                    slot.Gear=__instance;slot.Guid=id;slot.IdentityAssigned=true;
                }
            }
        }
    }
    private static bool P5RifleDischargePrefix(GunItem __instance)
    {
        var c=Instance;
        if(c==null||c._p5ManualRifleDischarge||__instance.m_GunType!=GunType.Rifle)return true;
        bool nativeReload=GameManager.GetPlayerAnimationComponent()?.IsReloading()==true;
        if(c._sessionStarted&&!nativeReload&&c._p5FirearmMechanisms.TryGetValue(__instance.Pointer,out var pending)
            &&pending.RifleNeedsCycle)return false;
        var hand=c.ResolveP5PrimaryGunOwner();
        // Let the genuine native reload/fallback and all non-VR owners work.
        if(hand?.NativeEquippedItem?.m_GunItem!=__instance||c._p5ManualReload?.Gear!=hand.NativeEquippedItem
            ||nativeReload)return true;
        return false;
    }
    private static void P5SerializeMechanism(GunItem __instance,ref string __result)
    {
        var c=Instance;
        if(c!=null&&c._p5FirearmMechanisms.TryGetValue(__instance.Pointer,out var state))
            WriteP5MechanismMetadata(state.Gear,ref __result);
    }
    private static void WriteP5MechanismMetadata(GearItem gear,ref string __result)
    {
        var c=Instance;
        if(c==null||gear?.m_GunItem==null||string.IsNullOrEmpty(__result))return;
        try{
            if(!c._p5FirearmMechanisms.ContainsKey(gear.m_GunItem.Pointer))return;
            var s=c.P5Mechanism(gear);
            s.Slot=c._p5WeaponSlots.FirstOrDefault(p=>p.IdentityAssigned&&!string.IsNullOrEmpty(p.Guid)&&p.Guid==P5NativeWeaponIdentity(gear))?.Name;
            using var native=JsonDocument.Parse(__result);
            if(native.RootElement.ValueKind!=JsonValueKind.Object)return;
            if(native.RootElement.TryGetProperty("tldvrMechanical_v1",out _))return;
            var extra=JsonSerializer.Serialize(new{chambers=s.Chambers.Select(v=>(int)v).ToArray(),order=s.Order,
                rifleNeedsCycle=s.RifleNeedsCycle,rifleSpent=s.RifleSpent,rifleRear=s.RifleVisitedRear,slot=s.Slot,cylinderIndex=s.RevolverPresentedChamber});
            int end=__result.LastIndexOf('}');
            __result=__result.Substring(0,end)+(native.RootElement.EnumerateObject().Any()?",":"")+"\"tldvrMechanical_v1\":"+extra+__result.Substring(end);
        }catch(Exception e){c.P5ManualFault(e);}
    }
    private static void P5DeserializeMechanism(GunItem __instance,string __0)
    {
        ReadP5MechanismMetadata(__instance?.m_GearItem,__0);
    }
    private static void ReadP5MechanismMetadata(GearItem gear,string __0)
    {
        var c=Instance;var gun=gear?.m_GunItem;
        if(c==null||gun==null||string.IsNullOrEmpty(__0))return;
        try{
            using var native=JsonDocument.Parse(__0);
            if(!native.RootElement.TryGetProperty("tldvrMechanical_v1",out var data))return;
            var s=new P5FirearmMechanismState{Gear=gear};
            var chambers=data.GetProperty("chambers").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
            var order=data.GetProperty("order").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
            if(chambers.Length!=6||chambers.Any(v=>v<0||v>2)||order.Any(v=>v<0||v>5)
                ||order.Distinct().Count()!=order.Length)return;
            s.Chambers=chambers.Select(v=>(byte)v).ToArray();s.Order=order.ToList();
            if(data.TryGetProperty("cylinderIndex",out var cylinderIndex)){
                s.RevolverPresentedChamber=cylinderIndex.GetInt32();
                if(s.RevolverPresentedChamber<0||s.RevolverPresentedChamber>5)return;
            }
            if(gun.m_GunType==GunType.Revolver&&(s.Order.Any(i=>s.Chambers[i]!=1)
                ||s.Order.Count!=gun.NumRoundsInClip()||s.Chambers.Count(v=>v==1)!=gun.NumRoundsInClip()
                ||s.Chambers.Count(v=>v==2)!=gun.NumSpentCasingsInClip()))return;
            s.RifleNeedsCycle=data.GetProperty("rifleNeedsCycle").GetBoolean();
            s.RifleSpent=data.GetProperty("rifleSpent").GetBoolean();
            s.RifleVisitedRear=data.GetProperty("rifleRear").GetBoolean();
            s.Slot=data.GetProperty("slot").ValueKind==JsonValueKind.String?data.GetProperty("slot").GetString():null;
            // Earlier saves can carry a left shortcut on the gun. Retire only
            // that hint, retaining the exact native item, chamber and condition.
            if(c.ReservePackShoulder && s.Slot==c._p5WeaponSlots[3].Name){
                c.displacedLeft=gear;
                s.Slot=null;
            }
            c._p5FirearmMechanisms[gun.Pointer]=s;
        }catch(Exception e){c.P5ManualFault(e);}
    }
    private void ObserveP5ActualGunShot(P5FirearmMechanismState s,GunItem gun,int shots)
    {
        if(s==null||shots<=0)return;
        if(gun.m_GunType==GunType.Rifle){s.RifleNeedsCycle=true;s.RifleSpent=true;s.RifleVisitedRear=false;}
        if(gun.m_GunType==GunType.Revolver)for(int n=0;n<shots&&s.Order.Count>0;n++){
            var i=s.Order[0];s.Order.RemoveAt(0);s.Chambers[i]=2;s.RevolverPresentedChamber=i;
        }
        LoggerInstance.Msg($"P5-MECHANISM native-shot gear={SafeInstanceId(s.Gear)} family={gun.m_GunType} needsCycle={s.RifleNeedsCycle} live={gun.NumRoundsInClip()} nativeSpent={gun.NumSpentCasingsInClip()} chamberMap={string.Join(",",s.Chambers)}");
    }
    private bool P5RifleRequiresCycle()
    {
        var hand=ResolveP5PrimaryGunOwner();var gear=hand?.NativeEquippedItem;
        return gear?.m_GunItem?.m_GunType==GunType.Rifle&&_p5ManualReload?.Gear==gear
            &&P5Mechanism(gear).RifleNeedsCycle;
    }
    private void CompleteP5RifleRearTravel(P5ManualReload s)
    {
        var state=P5Mechanism(s.Gear);state.RifleVisitedRear=true;
        if(!state.RifleSpent)return;
        _p5ManualRifleDischarge=true;
        _p5RifleNativeCaseOwner=s;
        try{s.Gear.m_GunItem.HandleShellDischarge();state.RifleSpent=false;}
        finally{_p5ManualRifleDischarge=false;_p5RifleNativeCaseOwner=null;}
        LoggerInstance.Msg($"P5-MECHANISM actual-rifle-rear nativeDischarge=True gear={SafeInstanceId(s.Gear)}");
    }
}
