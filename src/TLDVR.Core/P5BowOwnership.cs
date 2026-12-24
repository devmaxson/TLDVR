using UnityEngine;
using Il2Cpp;
using HarmonyLib;
using System.Reflection;

namespace TLDVR.Core;

// Diagnostic snapshots only, emitted at real bind/input/release boundaries.
public sealed partial class CoreMod
{
    private bool _p5BowOwnershipInstallAttempted,_p5BowOwnershipHookInstalled;
    private bool _p5BowNockAudioFaultLogged;

    private bool RetainP5BowForNativeUi(PhysicalHandGrabState hand)
    {
        var gear=hand?.NativeEquippedItem;
        if(!IsBowGear(gear)||hand.NativeReleasePending||!P5OwnsInventoryGear(gear))return false;
        // Native Inventory can re-equip its last item on close. Reuse the
        // existing exact-Gear UI owner reservation so a left Bow stays left.
        _p5UiFirearmHand=hand;
        _p5UiFirearmGear=gear;
        // Native Inventory owns dequip/re-equip; Pause retains its native item.
        // Repeated VR UI cleanup must not UnequipImmediate either transition.
        // Only release our presentation, then restore the separate loose arrow
        // after any native OnDequip which preceded this UI ownership boundary.
        ClearNativeVisualBinding(hand);
        if(_physicalBow.BowGear==gear&&_physicalBow.Active)
            CancelPhysicalBowArrow(dropAtArrowHand:true,"native UI owns bow");
        return true;
    }

    private void InstallP5BowOwnershipHooks()
    {
        if(_p5BowOwnershipInstallAttempted)return;_p5BowOwnershipInstallAttempted=true;
        try{
            // Installed2.60 82B7F0 treats m_InPlayerInventory==false as a
            // dropped arrow, clears m_GearArrow and enters Unloaded. A real
            // VR nock deliberately owns a one-unit world arrow instead.
            var method=typeof(BowItem).GetMethod("MaybeHandleDroppedArrow",
                BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            if(method==null)throw new MissingMethodException("BowItem.MaybeHandleDroppedArrow");
            _harmony.Patch(method,prefix:new HarmonyMethod(typeof(CoreMod),nameof(P5BowDroppedArrowPrefix)));
            _p5BowOwnershipHookInstalled=true;
        }catch(Exception e){LoggerInstance.Warning($"P5-BOW ownership guard unavailable; original native path retained: {e.GetType().Name}:{e.Message}");}
    }
    private static bool P5BowDroppedArrowPrefix(BowItem __instance)
    {
        try{return Instance?.OwnsP5NockedNativeArrow(__instance)!=true;}
        catch{return true;}
    }
    private bool OwnsP5NockedNativeArrow(BowItem bow)
    {
        var state=_physicalBow;
        if(!_sessionStarted||bow==null||state.Bow!=bow||!state.Nocked
            ||!state.NativeArrowAttached||state.ReleasePending
            ||GameManager.GetPlayerManagerComponent()?.m_ItemInHands!=state.BowGear
            ||state.BowGear?.m_BowItem!=bow
            ||!TryGetLiveGearItem(state.ArrowGear,out var arrow)
            ||arrow.m_ArrowItem==null||arrow.m_InPlayerInventory
            ||arrow.m_StackableItem?.m_Units!=1||bow.m_GearArrow!=arrow)return false;
        return true;
    }
    private void PlayP5PhysicalBowNock(BowItem bow)
    {
        // Guarding the false native "dropped" cleanup also prevents its
        // replacement MaybeSpawnArrow sound. Submit the same native event once
        // at the genuine physical nock, with TLD's original player emitter.
        // Sound failure never cancels an already completed ownership transition.
        if(!_p5BowOwnershipHookInstalled||!OwnsP5NockedNativeArrow(bow))return;
        try{
            if(bow.m_ArrowNockAudio!=null)GameAudioManager.PlaySound(bow.m_ArrowNockAudio,GameManager.GetPlayerObject());
        }catch(Exception e){
            if(!_p5BowNockAudioFaultLogged){_p5BowNockAudioFaultLogged=true;LoggerInstance.Warning($"P5-BOW native nock audio skipped safely: {e.GetType().Name}:{e.Message}");}
        }
    }

    private void CompleteP5PhysicalBowNock(BowItem bow, GearItem arrow)
    {
        try
        {
            var pm = _playerManager as PlayerManager;
            var animation = GameManager.GetPlayerAnimationComponent();
            // The real VR nock/draw owns the string. PressFire additionally starts
            // a flat-screen aim transition which never completes in Core113.
            // Cancel only that exact, still-pending native Bow transition through
            // Bow's own normal cancel function, not a PlayerAnimation state write.
            if (bow == null || arrow == null || pm?.m_ItemInHands != _physicalBow.BowGear
                || pm.m_ItemInHands?.m_BowItem != bow || _physicalBow.Bow != bow
                || !_physicalBow.Nocked || !_physicalBow.NativeArrowAttached
                || _physicalBow.ArrowGear != arrow || bow.m_GearArrow != arrow
                || bow.m_BowState != BowState.ReadyToAim
                || animation?.GetState() != PlayerAnimation.State.ToAiming
                || animation.m_AnimationEvent_Generic_Aim_Complete == null) return;
            ;
            bow.ForceReady();
            ;
        }
        catch (Exception e)
        {
            LoggerInstance.Warning($"P5-BOW-COMPLETION native-cancel fault={e.GetType().Name}:{e.Message}; original physical flow remains active");
        }
    }
    private bool BindP5PhysicalBowShotSource()
    {
        var state=_physicalBow;var bow=state.Bow;var arrow=state.ArrowGear;
        var pm=GameManager.GetPlayerManagerComponent();
        // Native MaybeSpawnArrow can replace m_GearArrow with its selected
        // inventory stack after our physical nock. Native ShootArrow clones
        // that source and decrements its stack, even when VR already withdrew
        // one real arrow. HUMAN287/40 proves that second inventory transaction.
        // Supply the exact existing one-unit world arrow at this synchronous
        // shot boundary. Native cloning, condition, audio, wear, projectile and
        // source depletion remain entirely in original ShootArrow.
        if(bow==null||!state.Nocked||!state.NativeArrowAttached
            ||pm?.m_ItemInHands!=state.BowGear||pm.m_ItemInHands?.m_BowItem!=bow
            ||!TryGetLiveGearItem(arrow,out arrow)||arrow.m_ArrowItem==null
            ||arrow.m_InPlayerInventory||arrow.m_StackableItem?.m_Units!=1)return false;
        var old=bow.m_GearArrow;
        bow.m_GearArrow=arrow;
        LoggerInstance.Msg($"P5-BOW native-shot-source frame={Time.frameCount} previous={SafeInstanceId(old)} exactPhysical={SafeInstanceId(arrow)} units=1 inventory=False counterWrites=False");
        return true;
    }
    private bool P5BowOwnsTrigger(PhysicalHandGrabState hand)
    {
        try
        {
            var bowHand = hand?.Right == true ? _leftPhysicalGrab : _rightPhysicalGrab;
            var anchor = hand?.Right == true ? _rightControllerAnchor : _leftControllerAnchor;
            if (hand == null || anchor == null || !IsBowGear(bowHand.NativeEquippedItem)
                || !bowHand.NativeVisualBound) return false;
            // Match the existing physical-bow transaction, not all free-hand
            // actions whenever a Bow is equipped. No target/score/hover write.
            var owned = (_physicalBow.BowGear == bowHand.NativeEquippedItem
                && _physicalBow.ArrowGear != null)
                || (IsFreeInteractionHand(hand) && IsInsideArrowQuiverZone(anchor.position));
            return owned;
        }
        catch { return false; } // Unknown state leaves native world input intact.
    }
}
