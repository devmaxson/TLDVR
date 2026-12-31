using Il2Cpp;
using HarmonyLib;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
#if !WINTERMUTE
    // Do not turn the trade box into a Container. Keep the selected trade
    // and its grid alive until the game accepts the original reward action.
    private Renderer rewardScreen;
    private GameObject rewardBack,rewardCursor;
    private bool rewardScreenOn,rewardBackOn,rewardCursorOn,rewardBlocked;
    private int rewardClosing;
    private bool CanWalkAtBox => HasRewardView && !rewardBlocked && !vrOpen && _calibrationHand==null;
    private bool HasRewardView => rewardScreen!=null;
    private void LeaveReward(){
        if(rewardScreen!=null)rewardScreen.enabled=rewardScreenOn;
        rewardScreen=null;rewardClosing=0;
        ReleaseP5MouthMenuObject(ref rewardCursor,rewardCursorOn);
        ReleaseP5MouthMenuObject(ref rewardBack,rewardBackOn);
        EndCatchView();
    }
    private static GearItem SingleReward(Panel_ExchangeBox panel)
    {
        if(panel==null || !panel.IsEnabled() || !panel.IsPickingUpRewards)return null;
        var box=panel.m_ExchangeBox;
        if(!box || !box.CanPickupRewards || box.m_ActiveTrade?.m_ExchangeStates?.Count!=1)return null;
        var items=box.GetExchangedItems(0);
        if(items==null || items.Count!=1)return null;
        var gear=items[0]?.m_GearItem;
        if(!gear || gear.m_InPlayerInventory || gear.m_WaterSupply!=null || gear.m_CantDropItem ||
            (gear.m_StackableItem?.m_Units??1)!=1 || panel.m_ActionButton==null ||
            !panel.m_ActionButton.activeInHierarchy)return null;
        return gear;
    }

#else
    // No Survival exchange interface in this binary.
    private bool CanWalkAtBox => false;
    private bool HasRewardView => false;
#endif
    // The trade grid remains the sole owner of its contents. During physical
    // pickup only, allow the two native movement reads past its cached menu
    // flag. Keep the engine's own collision, pause and control-mode checks.
    private void HookPhysicalPanelWalk(){
        foreach(var target in new[]{AccessTools.Method(typeof(vp_FPSPlayer),"Update",Type.EmptyTypes),
                                    AccessTools.Method(typeof(vp_FPSController),nameof(vp_FPSController.ShouldFreezeMovement),Type.EmptyTypes)}){
            if(target==null)continue;
            try{
                _harmony.Patch(target,prefix:new HarmonyMethod(typeof(CoreMod),nameof(StartPhysicalWalk)),
                    finalizer:new HarmonyMethod(typeof(CoreMod),nameof(EndPhysicalWalk)));
            }catch(Exception e){LoggerInstance.Warning("VR walk at exchange: "+e.Message);}
        }
    }
    private static void StartPhysicalWalk(out bool __state){
        __state=false;
        var app=Instance;
        if(app==null || !app._sessionStarted || !app._sessionFocused ||
            !InterfaceManager.s_IsOverlayActive || GameManager.m_IsPaused)return;
        if((app.WorkingInWorld || app.MealInWorld || app.PhysicalTorchLighting || (app.AtVrRadio && !app._menuWasOpen && !app._inspectModeActive)) &&
           !app.HasEncounterControl && !app.vrOpen && !app._titleActive && app._sessionFocused &&
           InterfaceManager.GetPanel<Panel_Confirmation>()?.IsEnabled()!=true){
            var control=GameManager.GetPlayerManagerComponent()?.GetControlMode();
            if(control==PlayerControlMode.Normal){
                __state=true;
                InterfaceManager.s_IsOverlayActive=false;
            }
            return;
        }
#if !WINTERMUTE
        if(!app.CanWalkAtBox || app.rewardScreen.enabled || app.catchView==null ||
            !InterfaceManager.s_IsOverlayActive || GameManager.m_IsPaused || GameManager.ControlsLocked())return;
        if(InterfaceManager.GetPanel<Panel_ExchangeBox>()?.IsEnabled()!=true ||
            InterfaceManager.GetPanel<Panel_Confirmation>()?.IsEnabled()==true ||
            GameManager.GetPlayerManagerComponent()?.GetControlMode()!=PlayerControlMode.Normal)return;
        __state=true;
        InterfaceManager.s_IsOverlayActive=false;
#endif
    }
    private static Exception EndPhysicalWalk(bool __state,Exception __exception){
        if(__state)InterfaceManager.s_IsOverlayActive=true;
        return __exception;
    }
#if !WINTERMUTE
    private bool ProcessReward(){
        if(!IsGameObjectActive(_menuQuad) || _inspectModeActive || _xrWorldCamera==null){
            rewardBlocked=false;
            if(HasRewardView)LeaveReward();
            return false;
        }
        var panel=InterfaceManager.GetPanel<Panel_ExchangeBox>();
        if(HasRewardView && rewardClosing>0 && Time.frameCount<=rewardClosing &&
           InterfaceManager.GetPanel<Panel_Confirmation>()?.IsEnabled()!=true){
            rewardScreen.enabled=false;
            HideP5MouthMenuObject(_menuCursor,ref rewardCursor,ref rewardCursorOn);
            HideP5MouthMenuObject(_menuBackdrop,ref rewardBack,ref rewardBackOn);
            return true;
        }
        if(rewardClosing>0)LeaveReward();
        if(panel==null || !panel.IsEnabled()){
            rewardBlocked=false;
            if(HasRewardView)LeaveReward();
            return false;
        }
        if(rewardBlocked)return false;
        try{
            var gear=SingleReward(panel);
            if(gear==null || InterfaceManager.GetPanel<Panel_Confirmation>()?.IsEnabled()==true || vrOpen || _calibrationHand!=null){
                if(HasRewardView){rewardBlocked=true;LeaveReward();}
                return false;
            }
            if(!HasRewardView){
                if(catchView!=null)return false;
                var screen=_menuQuad.GetComponent<Renderer>();
                if(!screen || !screen.enabled)return false;
                rewardScreen=screen;rewardScreenOn=screen.enabled;
                SeatCatch(gear,true);
                ReleaseControllerMenuMouse();ResetMenuPointerSmoothing();
                catchInfoStarted=true;
                catchClearance=Mathf.Clamp(catchBounds.extents.y*catchView.localScale.y+.07f,.10f,.24f);
                ShowPhysicalItemInfo(gear,false,PhysicalItemInfoSource.IceCatch);
            }
            if(gear!=catchGear || catchView==null){
                rewardBlocked=true;LeaveReward();return false;
            }
            rewardScreen.enabled=false;
            if(_rightControllerRay!=null)_rightControllerRay.enabled=false;
            HideP5MouthMenuObject(_menuCursor,ref rewardCursor,ref rewardCursorOn);
            HideP5MouthMenuObject(_menuBackdrop,ref rewardBack,ref rewardBackOn);
            MoveCatch(true);
            if(!catchPending)return true;
            rewardBlocked=true;
            // A second identity check excludes a changed selection between
            // closing the fingers and releasing. No direct inventory writes.
            if(SingleReward(panel)==gear){
                panel.HandleOnActionButtonPressed();
                if(gear!=null && gear.m_InPlayerInventory){
                    FinishDelivery(true);
                    EndCatchView();
                    // The native panel closes after this input callback. Do not
                    // re-enable the last sampled menu texture for that frame.
                    rewardClosing=Time.frameCount+4;
                    return true;
                }
            }
            LeaveReward();
            return true;
        }catch(Exception e){
            rewardBlocked=true;LeaveReward();
            LoggerInstance.Warning("Keeping native trade panel: "+e.Message);
            return false;
        }
    }
#endif
}
