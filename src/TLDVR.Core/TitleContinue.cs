using System;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Secondary notices have a Next action. Only the main notice and the
    // optional loading prompt poll InputManager.HasPressedKey in Panel_Boot.Update.
    [ThreadStatic] private static Panel_Boot waitingBoot;
    private int bootPress=-1,bootReports;
    private void ConfirmTitleNotice()
    {
        try {
            var p=InterfaceManager.GetPanel<Panel_Boot>();
            if(!p || !p.isActiveAndEnabled || p.ReadyToActivateScene || (p.m_ErrorFlow && p.m_ErrorFlow.activeInHierarchy))return;
            bool main=p.m_MainDisclaimer && p.m_MainDisclaimer.activeInHierarchy;
            bool load=p.m_LoadingContinue && p.m_LoadingContinue.gameObject.activeInHierarchy;
            var cards=p.m_DisclaimerScreenList;
            int i=p.m_DisclaimerScreenIndex;
            bool card=cards!=null && i>=0 && i<cards.Length && cards[i] && cards[i].activeInHierarchy;
            if(bootReports++<10)LoggerInstance.Msg($"VR-BOOT press left={_pointLeft} index={i} card={card} main={main} loading={load} frame={Time.frameCount}");
            if(card && !main){
                p.OnNextDisclaimerScreen();
                _titlePressed=false;
                _p5MenuRequiresNeutral=true;
            }else if(main || load){
                bootPress=Time.frameCount;
                _titlePressed=false;
                _p5MenuRequiresNeutral=true;
            }
        }catch(Exception e){if(bootReports++<10)LoggerInstance.Warning("VR boot card: "+e.Message);}
    }
    private void HookTitleContinue()
    {
        try {
            var step=AccessTools.Method(typeof(Panel_Boot),"Update",Type.EmptyTypes);
            var key=AccessTools.Method(typeof(InputManager),"HasPressedKey",Type.EmptyTypes);
            if(step==null||key==null)throw new MissingMethodException("Native boot input");
            _harmony.Patch(step,prefix:new HarmonyMethod(typeof(CoreMod),nameof(EnterBootUpdate)),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(ExitBootUpdate)));
            _harmony.Patch(key,postfix:new HarmonyMethod(typeof(CoreMod),nameof(BootAnyKey)));
        }catch(Exception e){LoggerInstance.Warning("VR boot input unavailable: "+e.Message);}
    }
    private static void EnterBootUpdate(Panel_Boot __instance){waitingBoot=__instance;}
    private static void ExitBootUpdate(){waitingBoot=null;}
    private static void BootAnyKey(ref bool __result)
    {
        var core=Instance;
        var panel=waitingBoot;
        if(core==null || !core._titleActive || core.bootPress<0 || ReferenceEquals(panel,null))return;
        int age=Time.frameCount-core.bootPress;
        core.bootPress=-1;
        if(age<0 || age>1 || __result || !core._sessionFocused)return;
        try{
            if(!panel || !panel.isActiveAndEnabled || panel.ReadyToActivateScene
               || panel.m_ErrorFlow && panel.m_ErrorFlow.activeInHierarchy)return;
            bool main=panel.m_MainDisclaimer && panel.m_MainDisclaimer.activeInHierarchy;
            if(!main && !(panel.m_LoadingContinue && panel.m_LoadingContinue.gameObject.activeInHierarchy))return;
            __result=true;
            if (main) core.BeginTitleTiming();
            if(core.bootReports++<12)
                core.LoggerInstance.Msg("VR-BOOT native confirm main="+main+" left="+core._pointLeft+" frame="+Time.frameCount);
        }catch(Exception e){
            if(core.bootReports++<12)core.LoggerInstance.Warning("VR boot confirmation: "+e.Message);
        }
    }
}