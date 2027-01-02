using Il2Cpp;
#if WINTERMUTE
using ItemLiquidVolume=System.Single;
using WaterMeasure=TLDVR.Core.WintermuteLitres;
#else
using Il2CppTLD.IntBackedUnit;
using WaterMeasure=Il2CppTLD.IntBackedUnit.ItemLiquidVolume;
#endif
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Anatomical interaction origin, measured in metres from the actual XR
    // eye midpoint. Breath is a near-plane/viewport presentation emitter and
    // deliberately is not reused as a gameplay contact point.
    private static readonly Vector3 P5MouthEyeOffset = new(0f, -0.07f, 0.08f);
    private const float P5MouthGestureRadius = 0.06f;
    private const float P5MouthRearmRadius = 0.115f;
    private const float P5MouthGestureExitRadius = 0.24f;
    private sealed class P5MouthEntry
    {
        public int GearId;
        public int FocusGeneration;
        public float Since;
        public bool Inside, Latched;
    }
    private readonly P5MouthEntry _p5MouthRightEntry=new(), _p5MouthLeftEntry=new();
    private PhysicalHandGrabState _p5MouthHand;
    private GearItem _p5MouthGear;
    private Panel_GenericProgressBar _p5MouthProgress;
    private IntPtr _p5MouthHandler;
    private GearItem _p5MealTorch;
    private Panel_GenericProgressBar _p5MealTorchPanel;
    private IntPtr _p5MealTorchHandler;
    private int _p5MouthAttemptFrame = -1;
    private int _p5MouthGearId;
    private bool _p5MouthWater;
    private bool _p5MouthMedical;
    private int _p5InteractionFocusGeneration;
    private int _p5MouthActionFocusGeneration;
    private bool _p5MouthCancelRequested;
    private GearItem mouthVessel;
    private FoodItem indivisibleServing;
    private WaterSupply pendingDrink;
    private ItemLiquidVolume drinkStart,drinkLimit;
    private CookingPotItem mouthWaterPot;
    private WaterSupply mouthWaterPool;
    private ItemLiquidVolume mouthWaterCredit,mouthWaterPoolStart;
    private void SettleMouthPotWater()
    {
        var pot=mouthWaterPot;var supply=mouthWaterPool;
        mouthWaterPot=null;mouthWaterPool=null;
        if(!pot || !supply)return;
        var consumed=P5TransferredWater(supply.m_VolumeInLiters,mouthWaterPoolStart,mouthWaterCredit);
        var remaining=WaterMeasure.Min(mouthWaterCredit-consumed,supply.m_VolumeInLiters);
        supply.m_VolumeInLiters-=remaining;
        pot.m_LitersWaterBeingBoiled+=remaining;
        if(pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero && pot.GetCookingState()!=CookingPotItem.CookingState.Ready)
            pot.SetCookingState(CookingPotItem.CookingState.Ready);
        pot.SetUpGrubMesh();pot.UpdateVisuals();
#if WINTERMUTE
        LoggerInstance.Msg($"VR pot drink settled consumed={consumed:F3}L returned={remaining:F3}L");
#else
        LoggerInstance.Msg($"VR pot drink settled consumed={consumed.ToQuantity(1f):F3}L returned={remaining.ToQuantity(1f):F3}L");
#endif
    }

    // 2.61 applies regular food continuously, even before the exit callback.
    // Preserve native portion limits. For a whole serving only, use the
    // game's own all-at-once path for the lifetime of this exact action.
    private void HoldMouthServing(PlayerManager player)
    {
        if(_p5MouthMedical || !IsP5NativeMouthActionActive())return;
        if(_p5MouthWater){
            var thirst=GameManager.GetThirstComponent();
            var supply=player.m_WaterSourceToDrinkFrom;
            var amount=player.m_WaterToDrinkLiters;
            if(!thirst || !supply || amount<=WaterMeasure.Zero ||
               !thirst.m_LitersLeftToDrink.Equals(amount) || !thirst.m_LitersToDrinkOverTime.Equals(amount))return;
            drinkStart=supply.m_VolumeInLiters;
            drinkLimit=amount;
            thirst.ClearAddThirstOverTime();
            pendingDrink=supply;
            return;
        }
        var food=_p5MouthGear.m_FoodItem;
        var hunger=GameManager.GetHungerComponent();
        if(!food || food.m_MustConsumeAll || !hunger || hunger.m_FoodItemProvidingCalories!=food ||
           food.m_CaloriesRemaining<=0f || Mathf.Abs(food.m_CaloriesRemaining-food.m_CaloriesTotal)>.01f ||
           Mathf.Abs(hunger.m_CaloriesLeftToAdd-food.m_CaloriesRemaining)>.01f)return;
        indivisibleServing=food;
        food.m_MustConsumeAll=true;
        hunger.ClearAddReserveCaloriesOverTime();
    }

    private void FinishMouthServing()
    {
        var food=indivisibleServing;
        indivisibleServing=null;
        if(food)food.m_MustConsumeAll=false;
        var supply=pendingDrink;
        pendingDrink=null;
        if(!supply){SettleMouthPotWater();return;}
        // Settle before the leftover bottle is withdrawn, never from time
        // or requested volume. A zero native debit gives zero hydration.
        var debit=P5TransferredWater(supply.m_VolumeInLiters,drinkStart,drinkLimit);
        var thirst=GameManager.GetThirstComponent();
        if(thirst && debit>WaterMeasure.Zero)
#if WINTERMUTE
            thirst.AddThirst(-debit*thirst.m_ThirstQuenchedPerLiter);
#else
            thirst.AddThirst(-debit.ToQuantity(1f)*thirst.m_ThirstQuenchedPerLiter);
#endif
        SettleMouthPotWater();
    }
    private bool _p5MouthCancelSent;
    private bool _p5MouthFaultLogged;
    private PhysicalHandGrabState _p5MouthVisual;
    private Vector3 _p5MouthVisualPosition;
    private Quaternion _p5MouthVisualRotation;
    private Vector3 _p5MouthControllerContactLocal;

    private void LoseP5InteractionFocus()
    {
        if (_sessionFocused)
            System.Threading.Interlocked.Increment(ref _p5InteractionFocusGeneration);
        _sessionFocused = false;
    }

    private bool TryGetP5MouthPosition(out Vector3 mouth)
    {
        mouth = default;
        if (!_sessionStarted || _xrWorldCamera == null || !_xrWorldCamera.gameObject.activeInHierarchy)
            return false;
        var view = _xrWorldCamera.transform;
        mouth = view.position + view.rotation * P5MouthEyeOffset;
        return float.IsFinite(mouth.x) && float.IsFinite(mouth.y) && float.IsFinite(mouth.z);
    }

    private static bool IsP5MouthConsumable(GearItem gear, out bool water, out bool drink)
    {
        water = drink = false;
        var name = SafeGearName(gear, null);
        if (string.IsNullOrEmpty(name)) return false;
        // A non-food adapter must never acquire this route even if a future
        // prefab accidentally contains an additional consumable component.
        if (gear.m_GunItem != null || gear.m_BowItem != null || gear.m_TorchItem != null
            || gear.m_NoiseMakerItem != null || gear.m_FlareItem != null
            || gear.m_KeroseneLampItem != null || gear.m_FlashlightItem != null)
            return false;
        var medical=gear.m_FirstAidItem;
        if (medical != null)
        {
            bool oral = name switch {
                "GEAR_BottlePainKillers" => medical.m_KillsPain,
                "GEAR_BottleAntibiotics" => medical.m_ProvidesAntibiotics,
                _ => false
            };
            return oral && medical.m_UnitsPerUse > 0
                && (gear.m_StackableItem?.m_Units ?? 1) >= medical.m_UnitsPerUse;
        }
        var pot=gear.m_CookingPotItem;
        if(pot){
            if(pot.IsDummyPot() || pot.m_IsBeingInspected || pot.GetCookingState()!=CookingPotItem.CookingState.Ready)return false;
            water=pot.m_LitersWaterBeingBoiled>WaterMeasure.Zero;
            drink=true;
            return water || pot.m_GearItemBeingCooked;
        }
        var supply = gear.m_WaterSupply;
        var liquid = gear.m_LiquidItem;
        if (liquid != null)
        {
#if WINTERMUTE
            if (!liquid.IsWaterBottle() || liquid.GetVolumeLitres() <= WaterMeasure.Zero) return false;
#else
            if (!liquid.IsWaterBottle() || liquid.LiquidType == null || !liquid.LiquidType.IsDrinkable
                || liquid.GetVolumeLitres() <= WaterMeasure.Zero) return false;
#endif
            water = drink = true;
            return true;
        }
        if (supply != null)
        {
#if WINTERMUTE
            if (supply.m_VolumeInLiters <= WaterMeasure.Zero) return false;
#else
            if (supply.m_LiquidType == null || !supply.m_LiquidType.IsDrinkable
                || supply.m_VolumeInLiters <= WaterMeasure.Zero) return false;
#endif
            water = drink = true;
            return true;
        }
        var food = gear.m_FoodItem;
        // Initial compatible food branch: ready food and ordinary packaged
        // drinks. Native can-opening/tool-choice is not bypassed at the mouth.
        if (food == null || !float.IsFinite(food.m_CaloriesRemaining)
            || food.m_CaloriesRemaining <= 0f
            || (food.m_GearRequiredToOpen && !food.m_Opened)) return false;
        drink = food.m_IsDrink;
        return true;
    }

    private bool TryGetP5ConsumptionPoint(PhysicalHandGrabState hand, GearItem gear,
        bool drink, out Vector3 point)
    {
        point = default;
        // Use the real physical World Gear. A missing native vessel mesh is
        // ineligible, not replaced with a synthetic bottle or a face-sized zone.
        if (hand.HeldItem != gear || hand.Body == null
            || !gear.gameObject.activeInHierarchy
            || !TryGetGearLocalVisualBounds(gear, out var bounds)) return false;
        var local = bounds.center;
        if (drink)
        {
            // These native world vessels are authored upright on local +Y.
            // Contact is the opening/top surface, not the centre of the vessel.
            local.y = bounds.max.y;
        }
        else if (gear.m_FoodItem && TryGetP5MouthPosition(out var mouth))
        {
            // Use the nearest part of the food. Drinks still require the rim.
            local = bounds.ClosestPoint(gear.transform.InverseTransformPoint(mouth));
        }
        point = gear.transform.TransformPoint(local);
        return float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);
    }

    private bool CanEatWithEquippedItem(PhysicalHandGrabState foodHand, GearItem food, GearItem equipped)
    {
        if (equipped == null) return true;
        if (food.m_FoodItem == null || food.m_FirstAidItem != null || food.m_WaterSupply != null
            || food.m_LiquidItem != null || equipped.m_TorchItem == null) return false;
        return HoldsP5MealTorch(foodHand.Right ? _leftPhysicalGrab : _rightPhysicalGrab, equipped);
    }

    private bool HoldsP5MealTorch(PhysicalHandGrabState hand, GearItem torch)
    {
        return hand.NativeEquippedItem == torch && hand.NativeVisualBound && hand.NativeGripLatched
            && !hand.NativeReleasePending && hand.HeldItem == null && torch.m_InPlayerInventory
            && (hand.Right ? _rightControllerTracked : _leftControllerTracked)
            && (hand.Right ? _rightGripButton.Held : _leftGripButton.Held);
    }

    private bool TryConsumeP5AtMouth(PhysicalHandGrabState hand, int focusGeneration)
    {
        try
        {
            if (hand == null || !MouthInputFocused || Time.timeScale <= 0f
                || focusGeneration != System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration)
                || _p5MouthHand != null || _p5MouthAttemptFrame == Time.frameCount
                || _calibrationHand != null || IsModalWorldInteractionUiActive()
                || !(hand.Right ? _rightGripButton.Held : _leftGripButton.Held)
                || !(hand.Right ? _rightControllerTracked : _leftControllerTracked)) return false;
            var gear = hand.HeldItem;
            if (!IsP5MouthConsumable(gear, out var water, out var drink)
                || !TryGetP5MouthPosition(out var mouth)
                || !TryGetP5ConsumptionPoint(hand, gear, drink, out var point)
                || (point - mouth).sqrMagnitude > P5MouthGestureRadius * P5MouthGestureRadius)
                return false;
            var player = GameManager.GetPlayerManagerComponent();
            if (player == null || player.GetControlMode() != PlayerControlMode.Normal
                || player.IsActionInProgress || !CanEatWithEquippedItem(hand, gear, player.m_ItemInHands)) return false;
            var panel = InterfaceManager.GetPanel<Panel_GenericProgressBar>();
            if (panel == null || panel.IsEnabled()) return false;
            _p5MouthAttemptFrame = Time.frameCount;
            _p5MouthGearId = SafeInstanceId(gear);
            // UseInventoryItem is the installed dispatcher. It retains native
            // CanUseFood/respirator/fullness/quality restrictions and launches
            // the real duration/audio/completion/cancel callback. The exact
            // physically held world source remains authoritative throughout.
            var nativeGear = gear;
            var medical=gear.m_FirstAidItem!=null;
            bool accepted;
            if (gear.m_CookingPotItem) {
                var pot=gear.m_CookingPotItem;
                var inv=GameManager.GetInventoryComponent();
                if(!inv || pot.IsAttachedToGearPlacePoint() || pot.GetFireBeingUsed() ||
                    pot.GetCookingState()!=CookingPotItem.CookingState.Ready)return false;
                var volume=pot.m_LitersWaterBeingBoiled;
                if(water){
                    var amount=WaterMeasure.Min(volume,player.CalculateWaterVolumeToDrink(volume));
                    if(amount<=WaterMeasure.Zero)return true;
                    var before=inv.GetPotableWaterSupply()?.m_WaterSupply?.m_VolumeInLiters??WaterMeasure.Zero;
                    inv.AddToPotableWaterSupply(amount);
                    nativeGear=inv.GetPotableWaterSupply();
                    if(!nativeGear || !nativeGear.m_WaterSupply)return true;
                    var supply=nativeGear.m_WaterSupply;
                    var credit=P5TransferredWater(before,supply.m_VolumeInLiters,amount);
                    if(credit<=WaterMeasure.Zero)return true;
                    // Borrow only the native drinkable amount. Settle the
                    // unconsumed portion back into this same vessel on exit.
                    mouthWaterPot=pot;mouthWaterPool=supply;
                    mouthWaterCredit=credit;mouthWaterPoolStart=supply.m_VolumeInLiters;
                    pot.m_LitersWaterBeingBoiled-=credit;
                    accepted=player.UseInventoryItem(nativeGear,credit,false);
                } else {
                    pot.PickUpCookedItem();
                    nativeGear=pot.m_GearItemToEatDrinkFromInspectMode;
                    if(!nativeGear || !nativeGear.m_FoodItem || !P5OwnsInventoryGear(nativeGear))return true;
                    accepted=player.UseInventoryItem(nativeGear,false);
                }
            }
            else if(medical)
            {
                // Installed UseFirstAidItem opens Panel_Affliction when a native
                // injury exists. Preserve its contextual selection, and reject a
                // physically held dose before pickup when no real treatment fits.
                var injuries=new Il2CppSystem.Collections.Generic.List<Affliction>();
#if WINTERMUTE
                Panel_Affliction.GetAfflictions(gear.m_FirstAidItem,ref injuries);
#else
                Panel_Affliction.GetAfflictions(gear.m_FirstAidItem,injuries);
#endif
                var treatable=false;
                for(var i=0;i<injuries.Count;i++)
                    if(Panel_Affliction.CanBeTreatedWith(gear.m_FirstAidItem,injuries[i])){treatable=true;break;}
#if WINTERMUTE
                if(!treatable){
#else
                if(!player.CanUseFirstAidItem(gear)||!treatable){
#endif
                    LoggerInstance.Msg($"P5-MOUTH medical-rejected frame={Time.frameCount} gear={_p5MouthGearId} nativeTreatable={treatable}");
                    return true;
                }
                //187 proved native world medication dispatch returns false despite
                // CanUseFirstAidItem. Enter native inventory ownership first, exactly
                // as native pickup does; preserve the native stack/medical dispatcher.
                var name=SafeGearName(gear,null);
                var inventory=GameManager.GetInventoryComponent();
                if (inventory == null) return false;
                var previousUnits = new Dictionary<int, int>();
                foreach (var entry in inventory.m_Items)
                {
                    var item = entry.m_GearItem;
                    if (SafeGearName(item, null) == name)
                        previousUnits[SafeInstanceId(item)] = item.m_StackableItem?.m_Units ?? 1;
                }
                if (!PrepareP5MouthWaterVisual(hand, gear)) return false;
                if (!PickUpP5MouthSource(player, hand, gear)) return true;
                nativeGear = FindP5MouthDose(inventory, gear, name, previousUnits);
                accepted=nativeGear!=null&&player.UseInventoryItem(nativeGear,false);
            }
            else if (water && gear.m_LiquidItem != null)
            {
                // Installed OnEquipFromDrinkableLiquidItemInspection caches
                // bottle volume/quality, ProcessPickup(false,false,true), selects
                // the corresponding real pooled WaterSupply, and UseInventoryItem
                // with the original bottle volume. Follow exactly that contract.
                var liquid = gear.m_LiquidItem;
                var volume = liquid.GetVolumeLitres();
                if(!_p5WaterFactoryHookReady)return false;
                var quality = liquid.LiquidQuality;
                var inventory = GameManager.GetInventoryComponent();
                if (inventory == null) return false;
                GearItem WaterOwner() => quality == LiquidQuality.Potable
                    ? inventory.GetPotableWaterSupply() : inventory.GetNonPotableWaterSupply();
                // The installed native quantity calculation owns fullness. A
                // rejected physical bottle must not be picked up/pooled first
                // (native run18: no thirst, but its entire500ml changed owner).
                // Ask the unchanged native dispatcher for its original refusal
                // message/audio using the existing real pooled supply only.
                if(player.CalculateWaterVolumeToDrink(volume)<=WaterMeasure.Zero){
                    var supply=WaterOwner();
                    if(supply!=null)player.UseInventoryItem(supply,volume,false);
                    LoggerInstance.Msg($"P5-MOUTH native-water-ineligible gear={_p5MouthGearId} physicalSourcePreserved=True");
                    return true;
                }
                var before = WaterOwner()?.m_WaterSupply?.m_VolumeInLiters ?? WaterMeasure.Zero;
                if (!PrepareP5MouthWaterVisual(hand,gear)) return false;
                if (!PickUpP5MouthSource(player, hand, gear)) return true;
                nativeGear = WaterOwner();
                var supplyAfterPickup = nativeGear?.m_WaterSupply;
                if (supplyAfterPickup == null) { ClearP5MouthWaterVisual(); return true; }
                var after = supplyAfterPickup.m_VolumeInLiters;
                var credit = P5TransferredWater(before, after, volume);
                if (credit <= WaterMeasure.Zero) { ClearP5MouthWaterVisual(); return true; }
                _p5MouthBottleVolume = credit;
                _p5MouthPooledWater = supplyAfterPickup;
                _p5MouthPoolAtStart = after;
                accepted = player.UseInventoryItem(nativeGear,credit,false);
            }
            else accepted = water
                ? player.UseInventoryItem(gear, gear.m_WaterSupply.m_VolumeInLiters, false)
                : player.UseInventoryItem(gear, false);
            // Native UseFoodInventoryItem returns false when its real progress
            // panel exists; the Boolean is not proof that no action started.
            // Retain only the actual panel plus exact native consumption owner.
            if (nativeGear != null && panel.IsEnabled()
                && (water ? player.m_WaterSourceToDrinkFrom == nativeGear.m_WaterSupply
                          : medical ? player.m_FirstAidItemUsed==nativeGear?.m_FirstAidItem : player.m_FoodItemEaten == nativeGear))
            {
                var contactAnchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
                _p5MouthControllerContactLocal=contactAnchor.InverseTransformPoint(point);
                _p5MouthActionFocusGeneration = focusGeneration;
                _p5MouthHand = hand;
                _p5MouthGear = nativeGear;
                mouthVessel=gear && gear.m_CookingPotItem ? gear : null;
                _p5MouthProgress = panel;
                _p5MouthHandler = panel.m_handler?.Pointer ?? IntPtr.Zero;
                _p5MouthWater = water;
                _p5MouthMedical=medical;
                _p5MouthCancelRequested = false;
                _p5MouthCancelSent = false;
                PrepareMealDissolve(gear);
                try { HoldMouthServing(player); } catch(Exception e) { P5MouthFault(e); }
                // Consumed Gear must not retain its former pickup-session UI.
                if(_physicalItemInfoGearId==_p5MouthGearId)HidePhysicalItemInfo();
            }
            else {SettleMouthPotWater();ReturnP5RemainingMouthWater(hand);ClearP5MouthWaterVisual();}
            LoggerInstance.Msg($"P5-MOUTH begin frame={Time.frameCount} hand={(hand.Right ? "right" : "left")} gear={_p5MouthGearId} water={water} accepted={accepted} nativeOwned={_p5MouthHand == hand} point={point.ToString("F5")} mouth={mouth.ToString("F5")} distance={(point-mouth).magnitude:F5}");
            // A native rejection at valid mouth contact consumes only this edge;
            // it must not fall through to a second equip/use transaction.
            return true;
        }
        catch (Exception e) { P5MouthFault(e); if(_p5MouthHand==null)SettleMouthPotWater(); ClearP5MouthWaterVisual(); return _p5MouthAttemptFrame == Time.frameCount; }
    }

    private bool PickUpP5MouthSource(PlayerManager player, PhysicalHandGrabState hand, GearItem gear)
    {
        ReleasePhysicalGrab(hand, applyVelocity: false, pulse: false);
        bool pickedUp = false;
        try { pickedUp = player.ProcessPickupItemInteraction(gear, false, false, true); }
        finally
        {
            if (!pickedUp)
            {
                ClearP5MouthWaterVisual();
                var anchor = hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
                if (anchor != null && !HandOwnsItem(hand)
                    && (hand.Right ? _rightControllerTracked : _leftControllerTracked)
                    && (hand.Right ? _rightGripButton.Held : _leftGripButton.Held)
                    && TryGetLiveGearItem(gear, out var live) && !live.m_InPlayerInventory
                    && live.gameObject.activeInHierarchy)
                    BeginPhysicalGrab(hand, anchor, live, suppressItemInfoPresentation: true);
            }
        }
        return pickedUp;
    }

    private static GearItem FindP5MouthDose(Inventory inventory, GearItem source, string name,
        Dictionary<int, int> previousUnits, bool dressing=false)
    {
        GearItem merged = null;
        bool ambiguous = false;
        foreach (var entry in inventory.m_Items)
        {
            var item = entry.m_GearItem;
            if (item == null || item.m_FirstAidItem == null || SafeGearName(item, null) != name
                || (dressing ? !item.m_FirstAidItem.m_AppliesBandage : !IsP5MouthConsumable(item, out _, out _))) continue;
            var units = item.m_StackableItem?.m_Units ?? 1;
            if (item == source) return item;
            previousUnits.TryGetValue(SafeInstanceId(item), out var before);
            if (units <= before) continue;
            if (merged != null) ambiguous = true;
            merged = item;
        }
        return ambiguous ? null : merged;
    }

    // A resumed XR session can own tracked input while the monitor window
    // remains in the background. The foreground desktop is not our grip source.
    private bool MouthInputFocused=>_sessionStarted && _sessionFocused && (!viewOnly || Application.isFocused);

    private bool TryP5AutomaticMouthGesture(PhysicalHandGrabState hand)
    {
        if(hand==null)return false;
        var entry=hand.Right?_p5MouthRightEntry:_p5MouthLeftEntry;
        var focusGeneration = System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration);
        if (entry.FocusGeneration != focusGeneration)
        {
            entry.FocusGeneration = focusGeneration;
            entry.Inside = false;
            // Do not start a new bite from a stale contact as tracking returns.
            if(entry.GearId!=0)entry.Latched=true;
        }
        var gear=hand.HeldItem;
        var id=SafeInstanceId(gear);
        if(entry.GearId!=id){entry.GearId=id;entry.Inside=false;entry.Latched=false;}
        if(!MouthInputFocused
            || !IsP5MouthConsumable(gear,out _,out var drink)
            || !(hand.Right?_rightGripButton.Held:_leftGripButton.Held)
            || !(hand.Right?_rightControllerTracked:_leftControllerTracked)
            || !TryGetP5MouthPosition(out var mouth)
            || !TryGetP5ConsumptionPoint(hand,gear,drink,out var point))
        {entry.Inside=false;return false;}
        var distance=(point-mouth).sqrMagnitude;
        if(distance>P5MouthRearmRadius*P5MouthRearmRadius)
        {entry.Inside=false;entry.Latched=false;return false;}
        if(distance>P5MouthGestureRadius*P5MouthGestureRadius)
        {
            entry.Inside=false;
            return false;
        }
        if(entry.Latched)return false;
        if(!entry.Inside){entry.Inside=true;entry.Since=Time.unscaledTime;}
        // A short contact confirmation rejects tracking jitter; no Trigger or
        // release is required. One native attempt per entry, including rejection.
        if(Time.unscaledTime-entry.Since<.06f)return false;
        if(TryConsumeP5AtMouth(hand, focusGeneration)){entry.Latched=true;return true;}
        return false;
    }

    private bool RetainP5HandDuringMouthProgress(PhysicalHandGrabState hand)
    {
        if (hand == _p5MouthHand) return OwnsP5MouthProgress(hand);
        var torch = hand.NativeEquippedItem;
        if (torch?.m_TorchItem == null || !_sessionFocused || _inspectModeActive
            || !HoldsP5MealTorch(hand, torch) || GameManager.GetPlayerManagerComponent()?.m_ItemInHands != torch)
            return false;
        if (_p5MouthHand != null && !_p5MouthWater && !_p5MouthMedical && IsP5NativeMouthActionActive()
            && OwnsP5MouthProgress(_p5MouthHand)) {
            _p5MealTorch = torch;
            _p5MealTorchPanel = _p5MouthProgress;
            _p5MealTorchHandler = _p5MouthHandler;
            return true;
        }
        // Native completion clears the food before the progress overlay stops
        // owning the hands. Its existing torch remains held through that teardown.
        if (_p5MealTorch != torch || _p5MealTorchPanel == null) return false;
        foreach (var state in _vrMenuPanels)
            if (state.IsOpen && state.Panel != null && state.Panel != _p5MealTorchPanel.transform
                && state.Panel.gameObject.activeInHierarchy) return false;
        return !_p5MealTorchPanel.IsEnabled() || _p5MealTorchPanel.m_handler?.Pointer == _p5MealTorchHandler;
    }

    private void ClearP5MealTorchPanel()
    {
        _p5MealTorch = null;
        _p5MealTorchPanel = null;
        _p5MealTorchHandler = IntPtr.Zero;
    }

    private bool OwnsP5MouthProgress(PhysicalHandGrabState hand)
    {
        if (hand == null || hand != _p5MouthHand
            || (_p5MouthVisual == null && hand.HeldItem != (mouthVessel ? mouthVessel : _p5MouthGear))) return false;
        try
        {
            if (_p5MouthProgress == null) return false;
            foreach(var state in _vrMenuPanels)
                if(state.IsOpen && state.Panel != null && state.Panel != _p5MouthProgress.transform
                    && state.Panel.gameObject.activeInHierarchy) return false;
            if (!_p5MouthProgress.IsEnabled())
            {
                // Like the qualified Torch transaction, retain an actually live
                // partial Food only while the own-panel poll is stale. Otherwise
                // the enclosing generic UI cleanup drops it without a Grip edge.
                // No timer, native completion hook or force re-equip is involved.
                return !_p5MouthWater
                    && TryGetLiveGearItem(_p5MouthGear,out _)
                    && (hand.Right?_rightGripButton.Held:_leftGripButton.Held)
                    && (_menuWasOpen || IsGameObjectActive(_menuQuad));
            }
            return IsP5NativeMouthActionActive();
        }
        catch { return false; }
    }

    private bool IsP5NativeMouthActionActive()
    {
        if(_p5MouthProgress?.IsEnabled()!=true || _p5MouthHandler==IntPtr.Zero
            || _p5MouthProgress.m_handler?.Pointer!=_p5MouthHandler)return false;
        var player=GameManager.GetPlayerManagerComponent();
        return player!=null && (_p5MouthWater
            ? player.m_WaterSourceToDrinkFrom==_p5MouthGear?.m_WaterSupply
            : _p5MouthMedical?player.m_FirstAidItemUsed==_p5MouthGear?.m_FirstAidItem:player.m_FoodItemEaten==_p5MouthGear);
    }

    private void UpdateP5MouthConsumption()
    {
        var hand = _p5MouthHand;
        if (hand == null) return;
        try
        {
            var tracked = hand.Right ? _rightControllerTracked : _leftControllerTracked;
            var grip = hand.Right ? _rightGripButton : _leftGripButton;
            var own = OwnsP5MouthProgress(hand);
            var nativeActive=IsP5NativeMouthActionActive();
            if(nativeActive && mealSource && hand.HeldItem==_p5MouthGear){
                try { CacheMealPose(); } catch { ClearMealDissolve(); }
            }
            var controller=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
            bool outsideMouth=controller==null||!TryGetP5MouthPosition(out var mouth)
                ||(controller.TransformPoint(_p5MouthControllerContactLocal)-mouth).sqrMagnitude>
                    (_p5MouthMedical ? P5MouthRearmRadius*P5MouthRearmRadius : P5MouthGestureExitRadius*P5MouthGestureExitRadius);
            if (nativeActive)
            {
                if (!_sessionStarted || !_sessionFocused || !tracked || !own || !grip.Held || outsideMouth
                    || _p5MouthActionFocusGeneration != System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration)
                    || (_p5MouthVisual == null && hand.HeldItem != (mouthVessel ? mouthVessel : _p5MouthGear)))
                    _p5MouthCancelRequested = true;
                // The native panel can temporarily disallow cancellation. Keep the
                // request until that same action allows it or finishes on its own.
                if (_p5MouthCancelRequested && !_p5MouthCancelSent && _p5MouthProgress.CanUserCancelAction())
                {
                    _p5MouthCancelSent = true;
                    // ProgressBarEnded reads its slider before calling the
                    // native food/water completion callback. No stat writes.
                    if (!_p5MouthMedical && (indivisibleServing || pendingDrink) && _p5MouthProgress.m_Slider) {
                        _p5MouthProgress.m_Slider.value=0f;
                        mealHideUntil=Time.frameCount+4;
                    }
                    _p5MouthProgress.Cancel();
                }
            }
            if (OwnsP5MouthProgress(hand)) { FollowP5MouthWaterVisual(); return; }
            // A foreign UI can take the hand before native progress ends.
            // Wait before withdrawing water from the action's live source.
            if (nativeActive && IsP5NativeMouthActionActive()) return;
            bool potTransfer=mouthWaterPot!=null;
            FinishMouthServing();
            ReturnP5RemainingMouthWater(hand);
            if(OwnsP5MouthProgress(hand))return;
            // SafeGearName returns diagnostic text even for a retired Unity wrapper.
            var destroyed = !TryGetLiveGearItem(_p5MouthGear,out _);
            FinishMealDissolve(destroyed && !_p5MouthCancelRequested && !_p5MouthWater && !_p5MouthMedical);
            if (_p5MouthCancelRequested && !grip.Held && !destroyed
                && hand.HeldItem == _p5MouthGear && _p5MouthProgress?.IsEnabled() != true)
            {
                var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
                if(!tracked || anchor==null || !TryStowPhysicalItemInBackpack(hand,anchor))
                    ReleasePhysicalGrab(hand,applyVelocity:tracked,pulse:false);
            }
            if (destroyed && ReferenceEquals(hand.HeldItem,_p5MouthGear) && hand.NativeEquippedItem==null)
            {
                if(_physicalItemInfoGearId==_p5MouthGearId)HidePhysicalItemInfo();
                hand.Clear();
            }
            LoggerInstance.Msg($"P5-MOUTH end frame={Time.frameCount} gear={_p5MouthGearId} cancelled={_p5MouthCancelRequested} destroyed={destroyed} modQuantityWrites={potTransfer}");
            ClearP5MouthWaterVisual();
            _p5MouthHand = null; _p5MouthGear = null; mouthVessel=null; _p5MouthProgress = null; _p5MouthHandler=IntPtr.Zero;
        }
        catch (Exception e)
        {
            P5MouthFault(e);
            try { FinishMouthServing(); } catch { }
            ClearMealDissolve();
            ClearP5MouthWaterVisual();
            _p5MouthHand = null; _p5MouthGear = null; mouthVessel=null; _p5MouthProgress = null; _p5MouthHandler=IntPtr.Zero;
        }
    }

    private bool PrepareP5MouthWaterVisual(PhysicalHandGrabState hand,GearItem gear)
    {
        ClearP5MouthWaterVisual();
        var anchor = hand.Right ? _rightControllerAnchor : _leftControllerAnchor;
        if (anchor == null) return false;
        var visual = new PhysicalHandGrabState(hand.Right) { NativeEquippedItem = gear };
        var root = CreateDetachedNativeWeaponVisual(visual,gear.gameObject,gear.transform);
        if (root == null) { ClearNativeVisualBinding(visual); return false; }
        // Existing mesh-only renderer extraction; no Gear clone, fake content,
        // duplicate native liquid owner or m_ItemInHands mutation.
        root.SetPositionAndRotation(gear.transform.position,gear.transform.rotation);
        var scale = gear.transform.lossyScale;
        var parentScale = root.parent.lossyScale;
        root.localScale = new Vector3(scale.x/parentScale.x,scale.y/parentScale.y,scale.z/parentScale.z);
        foreach (var state in visual.NativeOriginalWeaponRendererStates) state?.Restore();
        visual.NativeOriginalWeaponRendererStates.Clear();
        visual.NativeOriginalWeaponRenderers.Clear();
        visual.NativeWeaponTransform = root;
        _p5MouthVisualPosition = anchor.InverseTransformPoint(root.position);
        _p5MouthVisualRotation = Quaternion.Inverse(anchor.rotation)*root.rotation;
        _p5MouthVisual = visual;
        return true;
    }

    private void FollowP5MouthWaterVisual()
    {
        try
        {
        if (_p5MouthVisual?.NativeWeaponTransform == null || _p5MouthHand == null) return;
        var anchor = _p5MouthHand.Right ? _rightControllerAnchor : _leftControllerAnchor;
        if (anchor == null) return;
        _p5MouthVisual.NativeWeaponTransform.SetPositionAndRotation(
            anchor.TransformPoint(_p5MouthVisualPosition),anchor.rotation*_p5MouthVisualRotation);
        }
        catch(Exception e){P5MouthFault(e);ClearP5MouthWaterVisual();}
    }

    private void ClearP5MouthWaterVisual()
    {
        var visual = _p5MouthVisual;
        _p5MouthVisual = null;
        try { if (visual != null) ClearNativeVisualBinding(visual); }
        catch(Exception e){P5MouthFault(e);}
    }

    private void P5MouthFault(Exception e)
    {
        if (_p5MouthFaultLogged) return;
        _p5MouthFaultLogged = true;
        LoggerInstance.Warning($"P5-MOUTH isolated fault: {e.GetType().Name}: {e.Message}");
    }
}
