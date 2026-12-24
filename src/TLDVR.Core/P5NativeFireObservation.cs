using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Bounded production evidence for HUMAN250's missing-shot/sound report.
    // Observe the decisions made by native Fire; never query Animator, roll
    // RNG, change eligibility, retry, or manufacture a shot.
    private sealed class P5NativeFireObservation
    {
        public vp_FPSShooter Shooter;
        public GunItem Gun;
        public P5FirearmMechanismState Mechanism;
        public int Before;
        public float Time,NextFire;
        public bool AllowHip;
        public bool? HipAllowed,AimAllowed;
        public bool GuardRejected,Suppressed,InVehicle;
        public string RejectedState;
    }
    private P5NativeFireObservation _p5NativeFireObservation;
    private bool _p5NativeFireObservationHookAttempted,_p5NativeFireObservationFault;
    private int _p5NativeFireRejectionsLogged;
    private readonly Dictionary<GunType,int> _p5NativeFireSuccessesLogged=new();

    private void TryInstallP5NativeFireObservation()
    {
        if(_p5NativeFireObservationHookAttempted)return;
        _p5NativeFireObservationHookAttempted=true;
        try{
            var method=typeof(PlayerAnimation).GetMethod("IsAllowedToFire",new[]{typeof(bool),typeof(GunType)});
            var observer=typeof(CoreMod).GetMethod(nameof(P5NativeFireEligibilityObserved),BindingFlags.Static|BindingFlags.NonPublic);
            _harmony.Patch(method,postfix:new HarmonyMethod(observer));
            LoggerInstance.Msg("P5-NATIVE-FIRE-OBSERVE installed=True bounded=True nativeResultWrites=False animatorQueries=False");
        }catch(Exception e){P5NativeFireObservationFault(e);}
    }
    private void BeginP5NativeFireObservation(vp_FPSShooter shooter)
    {
        _p5NativeFireObservation=null;
        if(_p5ActiveNativeFire!=shooter||shooter==null)return;
        try{
            var gun=shooter.m_Weapon?.m_GunItem;
            if(gun==null)return;
            _p5NativeFireObservation=new P5NativeFireObservation{Shooter=shooter,Gun=gun,
                Before=gun.NumRoundsInClip(),Time=Time.time,NextFire=shooter.NextAllowedFireTime,AllowHip=gun.m_AllowHipFire,
                Mechanism=P5Mechanism(gun.GetComponent<GearItem>())};
        }catch(Exception e){P5NativeFireObservationFault(e);}
    }
    private static void P5NativeFireEligibilityObserved(PlayerAnimation __instance,bool __0,GunType __1,bool __result)
    {
        var c=Instance;var o=c?._p5NativeFireObservation;
        if(o==null||c._p5ActiveNativeFire!=o.Shooter||__1!=o.Gun.m_GunType)return;
        try{
            if(__0)o.HipAllowed=__result;else o.AimAllowed=__result;
            // Showing hip-fire also asks whether genuine Flat Aim is active;
            // that separate false result is not a rejected firing guard.
            if(!__result&&__0==o.AllowHip&&!o.GuardRejected){
                o.GuardRejected=true;o.RejectedState=__instance.GetState().ToString();
                o.Suppressed=GameManager.m_SuppressWeaponAim;
                o.InVehicle=GameManager.GetPlayerInVehicle()?.m_InVehicle==true;
            }
        }catch(Exception e){c.P5NativeFireObservationFault(e);}
    }
    private void EndP5NativeFireObservation()
    {
        var o=_p5NativeFireObservation;_p5NativeFireObservation=null;
        if(o?.Gun==null)return;
        try{
            int after=o.Gun.NumRoundsInClip();bool consumed=after<o.Before;
            if(consumed)ObserveP5ActualGunShot(o.Mechanism,o.Gun,o.Before-after);
            _p5NativeFireSuccessesLogged.TryGetValue(o.Gun.m_GunType,out int successes);
            if(consumed){if(successes>=2)return;_p5NativeFireSuccessesLogged[o.Gun.m_GunType]=successes+1;}
            else if(_p5NativeFireRejectionsLogged++>=16)return;
            LoggerInstance.Msg($"P5-NATIVE-FIRE-OBSERVE frame={Time.frameCount} family={o.Gun.m_GunType} clip={o.Before}->{after} nativeEffect={consumed} time={o.Time:F6} nextFire={o.NextFire:F6} hipAtEntry={o.AllowHip} hipAllowed={o.HipAllowed} aimAllowed={o.AimAllowed} guardRejected={o.GuardRejected} rejectedState={o.RejectedState} suppressAim={o.Suppressed} vehicle={o.InVehicle} misfireAfter={o.Gun.m_HasMisfired} nativeResultWrites=False animatorQueries=False");
        }catch(Exception e){P5NativeFireObservationFault(e);}
    }
    private void P5NativeFireObservationFault(Exception e)
    {
        _p5NativeFireObservation=null;
        if(_p5NativeFireObservationFault)return;
        _p5NativeFireObservationFault=true;
        try{LoggerInstance.Warning($"P5-NATIVE-FIRE-OBSERVE optional observer unavailable: {e.GetType().Name}:{e.Message}");}catch{}
    }
}
