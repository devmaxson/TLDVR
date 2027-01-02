using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private static bool IsMatchPack(GearItem gear) =>
        gear && gear.name is ("GEAR_WoodMatches" or "GEAR_PackMatches") &&
        gear.m_StackableItem?.m_Units>0 && gear.m_MatchesItem?.IsBurning()==false;

    private static int MatchPackUnits(GearItem gear) =>
        IsMatchPack(gear) ? gear.m_StackableItem.m_Units : 1;

    private static bool CanUnpack(GearItem item) => IsMatchPack(item) ||
        (item && item.name is ("GEAR_RecycledCan" or "GEAR_CookingPot") && CanScoop(item.m_CookingPotItem));

    private GearItem pendingVessel;
    private float pendingVesselUntil;
    private static bool UseInventoryVessel(Panel_Inventory __instance)
    {
        var c=Instance;
        if(c==null || !c._sessionFocused || c.viewOnly || c._titleActive || c._p5LoadingPresentationActive)return true;
        try
        {
#if !WINTERMUTE
            var item=__instance.GetCurrentlySelectedItem()?.m_GearItem;
#else
            var item=__instance.GetCurrentlySelectedGearItem();
#endif
            if(!CanUnpack(item) || !item.m_InPlayerInventory || item.m_CantDropItem || !c.P5OwnsInventoryGear(item))return true;
            if(c.pendingVessel && Time.unscaledTime<c.pendingVesselUntil)return false;
            if(!c.CanReceiveVessel(true) && !c.CanReceiveVessel(false))return true;
            __instance.ExitInterface(false);
            c.pendingVessel=item;
            c.pendingVesselUntil=Time.unscaledTime+1.5f;
            GameAudioManager.PlayGUIButtonClick();
            return false;
        }
        catch {return !c.pendingVessel;}
    }

    private bool CanReceiveVessel(bool right)
    {
        var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
        return hand!=null && !HandOwnsItem(hand) && (right?_rightControllerTracked:_leftControllerTracked)
            && (right?_rightControllerAnchor:_leftControllerAnchor);
    }

    private void DeliverInventoryVessel()
    {
        if(!pendingVessel || !_sessionFocused || _p5LoadingPresentationActive || _titleActive ||
            Time.unscaledTime>pendingVesselUntil){pendingVessel=null;return;}
        if(_menuWasOpen || IsGameObjectActive(_menuQuad) || _inspectModeActive)return;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!pm || pm.GetControlMode()!=PlayerControlMode.Normal || _p5SlotPendingHand!=null)return;
        var item=pendingVessel;
        pendingVessel=null;
        if(!item.m_InPlayerInventory || !P5OwnsInventoryGear(item) || item.m_CantDropItem ||
            !CanUnpack(item) || IsGearOwnedByEitherVrHand(item))return;
        bool right=CanReceiveVessel(true) && (!IsMatchPack(item) || !CanReceiveVessel(false));
        if(!right && !CanReceiveVessel(false))return;
        var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
        var hand=right?_rightPhysicalGrab:_leftPhysicalGrab;
        var live=item.Drop(MatchPackUnits(item),playSound:false,stickToFeet:false,force:false);
        if(!live || live.m_InPlayerInventory)return;
        try
        {
#if !WINTERMUTE
            live.InitializeInteraction();
#endif
            live.transform.position=anchor.position;
            BeginPhysicalGrab(hand,anchor,live,suppressItemInfoPresentation:true);
            if(hand.HeldItem==live)
            {
                hand.WaitForRecoveryGrip=!(right?_rightGripButton:_leftGripButton).Held;
                hand.GripIntentUntil=0;
                // Use delivers the closed pack. Only a physical trigger can open it.

            }
        }
        finally
        {
            if(live && hand.HeldItem!=live && !live.m_InPlayerInventory)
                pm.ProcessPickupItemInteraction(live,forceEquip:false,forceEquipImmediate:true,skipAudio:true);
        }
    }

    private bool _p5MenuInputInstalled;
    private bool _p5MenuInputInstallAttempted;
    private bool _p5MenuPointerValid;
    private Vector2 _p5MenuPointerPixels;
    private MenuPressAnchor _menuAnchor;
    private SliderFeedback _sliderFeedback;

    private static bool AllowSliderFeedback()
    {
        var core=Instance;
        return core==null || core._sliderFeedback.Allow(core._controllerMenuMouseDown);
    }

    private void BeginSliderFeedback(GameObject target)
    {
        _sliderFeedback=default;
        if(!target) return;
        try {
            _sliderFeedback.Active=target.GetComponentInParent<UISlider>() ||
                target.GetComponentInParent<UIScrollBar>() || target.GetComponentInParent<ConsoleSlider>();
        } catch { } // Optional feedback must never interrupt the press.
    }
    private int _p5MenuMouseFrame = -1;
    private bool _p5MenuInputFaultLogged;
    private bool _p5MenuRequiresNeutral;
    private volatile bool _p5MenuFocusResetPending;
    private GameObject _p5MenuOwnedPressedWidget;
    private float _p5MenuOwnedPressTime;
    // The title and gameplay share NGUI mouse 0. If the desktop press began
    // before VR took over ProcessMouse, its physical release can be missed.
    // Wait for a stable, physically released press and cancel at no target.
    private GameObject staleMenuWidget;
    private float staleMenuTime;
    private int staleMenuFrame;
    private bool cancellingMenuPress;

    private bool MenuPointerBusy(UICamera.MouseOrTouch mouse)
    {
        if (mouse == null || !mouse.pressed) { staleMenuWidget=null; return false; }
        if (cancellingMenuPress || _controllerMenuMouseDown || !P5MenuHasFocus() ||
            !IsGameObjectActive(_menuQuad) || Input.GetMouseButton(0) || Input.GetMouseButtonDown(0))
        {
            staleMenuWidget=null;
            return true;
        }
        int frame=Time.frameCount;
        if (mouse.pressed!=staleMenuWidget || mouse.pressTime!=staleMenuTime || frame-staleMenuFrame>8)
        {
            staleMenuWidget=mouse.pressed;
            staleMenuTime=mouse.pressTime;
            staleMenuFrame=frame;
            return true;
        }
        var camera=UICamera.eventHandler;
        if (frame-staleMenuFrame<2 || !camera) return true;
        var widget=staleMenuWidget;
        float stamp=staleMenuTime;
        staleMenuWidget=null;
        var touch=UICamera.currentTouch;
        int id=UICamera.currentTouchID;
        var key=UICamera.currentKey;
        var cam=UICamera.currentCamera;
        var handler=UICamera.current;
        cancellingMenuPress=true;
        try
        {
            UICamera.current=camera;
            UICamera.currentTouch=mouse;
            UICamera.currentTouchID=-1;
            UICamera.currentKey=KeyCode.Mouse0;
            if(mouse.pressedCam)UICamera.currentCamera=mouse.pressedCam;
            mouse.clickNotification=UICamera.ClickNotification.None;
            mouse.current=null;
            mouse.delta=Vector2.zero;
            UICamera.hoveredObject=null;
            camera.ProcessTouch(false,true);
            // Certain panels retire before ProcessRelease clears the touch.
            // Never clear a replacement press created during the callback.
            if (mouse.pressed==widget && mouse.pressTime==stamp)
            {
                mouse.pressed=null;
                mouse.dragged=null;
                mouse.dragStarted=false;
                mouse.pressStarted=false;
            }
            if(!mouse.pressed)SupportNote("menu: released stale pointer");
        }
        finally
        {
            UICamera.currentTouch=touch;
            UICamera.currentTouchID=id;
            UICamera.currentKey=key;
            UICamera.currentCamera=cam;
            UICamera.current=handler;
            cancellingMenuPress=false;
        }
        return mouse.pressed!=null;
    }

    private void ResetP5MenuInputForFocus()
    {
        _p5MenuRequiresNeutral=true;
        try{ReleaseP5MenuMouse();}catch{_controllerMenuMouseDown=false;_p5MenuOwnedPressedWidget=null;}
        _p5MenuPointerValid=false;_p5MenuMouseFrame=-1;
        ResetMenuPointerSmoothing();
        _nextMenuStateCheckAt=0f;
        _nextCaptureCheck=0f;
    }

    private void InstallP5MenuInput()
    {
        if (_p5MenuInputInstallAttempted || _harmony == null) return;
        _p5MenuInputInstallAttempted = true;
        try
        {
        var method = typeof(UICamera).GetMethod("ProcessMouse", BindingFlags.Instance | BindingFlags.Public);
        var prefix = typeof(CoreMod).GetMethod(nameof(P5MenuProcessMousePrefix), BindingFlags.Static | BindingFlags.NonPublic);
        if (method == null || prefix == null) return;
        _harmony.Patch(method, prefix: new HarmonyMethod(prefix));
        _p5MenuInputInstalled = true;
        InstallRadialPointer();
        try{
            _harmony.Patch(AccessTools.Method(typeof(UIButton),"OnClick",Type.EmptyTypes),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(ObservedButtonClick)));
        }catch(Exception e){LoggerInstance.Warning("Optional menu click check unavailable: "+e.GetType().Name);}
        foreach (var name in new[] {nameof(GameAudioManager.PlayGUISlider),nameof(GameAudioManager.PlayGUIScroll),
                                   nameof(GameAudioManager.PlayGUIButtonClick)})
        {
            try {
                var sound = AccessTools.Method(typeof(GameAudioManager), name, Type.EmptyTypes);
                if(sound!=null) _harmony.Patch(sound, prefix:new HarmonyMethod(typeof(CoreMod),nameof(AllowSliderFeedback)));
            } catch (Exception e) { LoggerInstance.Warning("Slider feedback unavailable: "+e.Message); }
        }
        try{
            _harmony.Patch(AccessTools.Method(typeof(Panel_Inventory),nameof(Panel_Inventory.OnEquip),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(UseInventoryVessel)));
        }catch(Exception e){LoggerInstance.Warning("Inventory vessel interaction unavailable: "+e.Message);}
        try{
            _harmony.Patch(AccessTools.Method(typeof(Panel_Inventory),nameof(Panel_Inventory.OnBack)),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(InventoryBackWhileConsuming)));
        }catch(Exception e){LoggerInstance.Warning("Optional native inventory Cancel button: "+e.Message);}
        LoggerInstance.Msg("P5-MENU installed native NGUI mouse transaction bridge; VR pixels/Trigger, no OS cursor or mouse events.");
        }
        catch(Exception e)
        {
            LoggerInstance.Warning($"P5-MENU optional install failed: {e.GetType().Name}: {e.Message}; other native patches continue.");
        }
    }

    private Panel_ActionsRadial _updatingActionsRadial;
    private RadialMenuArm _pointedRadialArm;
    private int _radialActivationFrame = -1;
    private bool _radialPointerInstalled;
    private bool _radialPointerFault;

    private void InstallRadialPointer()
    {
        try
        {
            var update = AccessTools.Method(typeof(Panel_ActionsRadial), "Update");
            var select = AccessTools.Method(typeof(Panel_ActionsRadial), "MousePosToIndex");
            if (update == null || select == null) return;
            _harmony.Patch(select, postfix: new HarmonyMethod(typeof(CoreMod), nameof(RadialPointerIndex)));
            _harmony.Patch(update, prefix: new HarmonyMethod(typeof(CoreMod), nameof(BeginRadialInput)),
                finalizer: new HarmonyMethod(typeof(CoreMod), nameof(FinishRadialInput)));
            var legend=AccessTools.Method(typeof(Panel_ActionsRadial),"UpdateButtonLegend",Type.EmptyTypes);
            if(legend!=null)_harmony.Patch(legend,prefix:new HarmonyMethod(typeof(CoreMod),nameof(ShouldDrawRadialButtons)));
            _radialPointerInstalled = true;
#if !WINTERMUTE
            try {
                var place=AccessTools.Method(typeof(Panel_ActionsRadial),"ShowPlaceItemRadial",Type.EmptyTypes);
                if(place!=null)_harmony.Patch(place,postfix:new HarmonyMethod(typeof(CoreMod),nameof(AddRoomActions)));
            } catch (Exception e) { LoggerInstance.Warning("Optional room actions unavailable: "+e.Message); }
#endif
        }
        catch (Exception error) { ReportRadialFault(error); }
    }

    private static bool ShouldDrawRadialButtons() => Instance?._handRadialSide is null or 0;

    private void ReportRadialFault(Exception error)
    {
        if (!_radialPointerFault) LoggerInstance.Warning("Actions Radial input: " + error.Message);
        _radialPointerFault = true;
    }

    private static void BeginRadialInput(Panel_ActionsRadial __instance)
    {
        var c = Instance;
        if (c == null) return;
        c._pointedRadialArm = null;
        c._updatingActionsRadial = __instance;
    }

    private bool RadialPointerReady()
    {
        return !_radialPointerFault && _p5MenuInputInstalled && _p5MenuPointerValid &&
            !_p5MenuRequiresNeutral && !HandRadialOwnsOverlay && P5MenuHasFocus() && IsGameObjectActive(_menuQuad);
    }

    private static void RadialPointerIndex(Panel_ActionsRadial __instance, ref int __result)
    {
        var c = Instance;
        if (c == null) return;
        try
        {
            var arms = __instance.m_RadialArms;
            if (arms == null || arms.Length != 9 || Screen.height <= 0) return;
            if (c._handRadialSide != 0)
            {
                int handIndex = c.HandRadialIndex();
                __result = handIndex < 0 ? 8 : handIndex;
                if (c._updatingActionsRadial == __instance)
                    c._pointedRadialArm = arms[__result];
                return;
            }
            if (!c.RadialPointerReady()) return;
            // The original selector uses eight 45-degree sectors and a ninth centre arm.
            var p = c._p5MenuPointerPixels - new Vector2(Screen.width / 2, Screen.height / 2);
            float centre = Mathf.Clamp(__instance.m_CenterButtonRadius * Screen.width / Screen.height, 0f, 50f);
            int index = 8;
            if (p.sqrMagnitude >= centre * centre)
            {
                index = HandRadialSelection.FromDirection(p.x, p.y);
            }
            __result = index;
            if (c._updatingActionsRadial == __instance) c._pointedRadialArm = arms[index];
        }
        catch (Exception error) { c.ReportRadialFault(error); }
    }

    private static Exception FinishRadialInput(Panel_ActionsRadial __instance, Exception __exception)
    {
        var c = Instance;
        if (c == null) return __exception;
        var arm = c._pointedRadialArm;
        bool released=c._radialRelease;
        c._radialRelease=false;
        c._updatingActionsRadial = null;
        c._pointedRadialArm = null;
        try
        {
            // Only dispatch when the original update reached its mouse selection branch.
            if (__exception != null || arm == null || c._radialPointerFault || !__instance.IsEnabled()
                || __instance.m_RadialDisabled || __instance.m_IsExiting || !arm.gameObject.activeInHierarchy
                || c._radialActivationFrame == Time.frameCount || Input.GetMouseButtonDown(0)) return __exception;
            c.SampleMotionControllerInput();
            bool confirm = c._handRadialSide != 0
                ? released || c.HandRadialConfirmPressed()
                : c.RadialPointerReady() && (c._rightTriggerPressedThisFrame || c._rightPrimaryButton.PressedThisFrame);
            if (!confirm) return __exception;
            c._radialActivationFrame = Time.frameCount;
            c.ReleaseP5MenuMouse();
            c._p5MenuRequiresNeutral = true;
            if(c._handRadialSide!=0){
                c._radialAcceptedSector=c._handRadialSector;
            }
#if !WINTERMUTE
            if(c.ConfirmRoomArm(__instance,arm))return __exception;
#endif
            c.mealFromWheel=Time.unscaledTime;
            if(c._handRadialSide<0)c.wheelPlacementUntil=Time.unscaledTime+.55f;
            // The native category callbacks populate another radial level.
            // Retain that level after a release; a leaf still closes normally.
            bool opensLevel=!arm.m_GearItem && arm.m_RadialInfo!=null &&
                arm.m_RadialInfo.m_RadialElement is Panel_ActionsRadial.RadialType.LightSources
                    or Panel_ActionsRadial.RadialType.Weapons or Panel_ActionsRadial.RadialType.FirstAid
                    or Panel_ActionsRadial.RadialType.PlaceItem or Panel_ActionsRadial.RadialType.Food
                    or Panel_ActionsRadial.RadialType.Drink or Panel_ActionsRadial.RadialType.Navigation
                    or Panel_ActionsRadial.RadialType.Tools or Panel_ActionsRadial.RadialType.Shelter
                    or Panel_ActionsRadial.RadialType.GoToRadial;
            if(c._handRadialSide!=0)c._radialKeepSubmenu=opensLevel && (released || c._radialKeepSubmenu);
            arm.DoCallbackAction(false);
            if(!__instance.IsEnabled() || __instance.m_IsExiting)c._radialKeepSubmenu=false;
        }
        catch (Exception error) { c.ReportRadialFault(error); }
        return __exception;
    }

    private static bool P5MenuProcessMousePrefix(UICamera __instance)
    {
        var c = Instance;
        if (c?._sessionStarted != true || !IsGameObjectActive(c._menuQuad)) return true;
        if (c.cancellingMenuPress || c.HandRadialOwnsOverlay) return false;
        try
        {
            // Native ProcessMouse is the event-handler gate. Other NGUI cameras
            // do not acquire this physical edge. Preserve the installed native
            // Raycast -> ProcessTouch -> ProcessPress/Release widget semantics.
            if (__instance == null || !__instance.handlesEvents) return false;
            if (c._titleActive)
            {
                c.TitleAim();
                if (!c._titleTracked && !c._controllerMenuMouseDown) return !c.vrOpen;
            }
            else c.SampleMotionControllerInput();
            // The options overlay owns its own hit test. It has no NGUI colliders.
            if (c.vrOpen && !c._controllerMenuMouseDown) return false;
            c.ProcessP5MenuMouse(__instance);
            return false;
        }
        catch (Exception e)
        {
            c._p5MenuPointerValid = false;
            c._controllerMenuMouseDown = false;
            if (!c._p5MenuInputFaultLogged)
            {
                c._p5MenuInputFaultLogged = true;
                c.LoggerInstance.Warning($"P5-MENU isolated native input fault: {e.GetType().Name}: {e.Message}");
            }
            // Fail open to native desktop UI; camera/controller/hand stages are
            // unaffected by failure of this optional menu-only input route.
            return true;
        }
    }

    private bool P5MenuHasFocus()
    {
        // Windows foreground ownership is not OpenXR action ownership. The
        // runtime's actual Focused event authorizes XR input; Visible,
        // Synchronized and loss/stop events revoke it. This path receives only
        // tracked-controller ray pixels/edges, never a foreign Windows cursor.
        return _sessionStarted && _sessionFocused && WindowMatchesCapture() && (_titleActive ? _titleTracked : _rightControllerTracked);
    }

    private UIButton _encounterButton,trackedHover;
    private GameObject trackedHit;
    private void TrackMenuButton(GameObject hit){
        if(hit==trackedHit && (!hit || trackedHover && trackedHover.isActiveAndEnabled && trackedHover.isEnabled))return;
        trackedHit=hit;
        var next=hit?hit.GetComponentInParent<UIButton>():null;
        if(next && (!next.isActiveAndEnabled || !next.isEnabled))next=null;
        if(trackedHover==next)return;
        var before=trackedHover;trackedHover=next;
        if(before && before.isActiveAndEnabled)before.OnHover(false);
        if(next)next.OnHover(true);
    }

    // This timed panel polls UIButtonColor.State, not the press target.
    // Native ProcessMouse normally sends hover transitions before ProcessTouch.
    private void UpdateEncounterHover(GameObject hit)
    {
        UIButton next = null;
        if (hit != null && _encounterMenuAnchored)
        {
            var panel = InterfaceManager.GetPanel<Panel_WeaponPicker>();
            var grid = panel != null && panel.IsEnabled() ? panel.m_GridItemsList : null;
            if (grid != null)
                for (int i = 0; i < grid.Count; i++)
                {
                    var item = grid[i];
                    var button = item != null ? item.m_Button : null;
                    if (button == null || !button.isActiveAndEnabled || !button.isEnabled) continue;
                    if (hit == button.gameObject || hit == item.gameObject || hit.transform.IsChildOf(button.transform))
                    {
                        next = button;
                        break;
                    }
                }
        }
        if (next == _encounterButton) return;
        var old = _encounterButton;
        _encounterButton = next;
        if (old != null && old.isActiveAndEnabled) old.OnHover(false);
        if (next != null) next.OnHover(true);
    }

    // In the crafting list NGUI can miss the active row even when the ray
    // is on its button. Resolve only an otherwise unhandled physical press.
    private bool _recipePointerFaultLogged;
    private bool TrySelectVrRecipe(Vector2 pixels)
    {
        try
        {
            var cam = _desktopUiCamera;
            if (cam == null || !_vrMenuPanels.Any(s => s.IsOpen && s.Panel != null && s.Panel.name == "Panel_Crafting")
                || _vrMenuPanels.Any(s => s.IsOpen && s.Panel != null && s.Panel.name != "Panel_Crafting")) return false;
            var panel = InterfaceManager.GetPanel<Panel_Crafting>();
            if (panel == null || !panel.IsEnabled()) return false;
#if !WINTERMUTE
            var list = panel.m_ScrollBehaviour;
            var recipes = panel.m_FilteredBlueprints;
            if (list == null || recipes == null) return false;
#else
            var recipes=panel.m_FilteredBlueprintItems;
            if(recipes==null || panel.m_BlueprintDisplays==null)return false;
#endif
            var uv = new Vector3(pixels.x / Screen.width, pixels.y / Screen.height, 0f);
            BlueprintDisplayItem found = null;
            foreach (var row in panel.GetComponentsInChildren<BlueprintDisplayItem>(false))
            {
                var button = row.m_Button;
                if (button == null || !button.isActiveAndEnabled || !button.isEnabled) continue;
                var col = button.GetComponent<Collider>();
                if (col == null || !col.enabled) continue;
                var bounds = col.bounds;
                uv.z = cam.WorldToViewportPoint(bounds.center).z;
                var point = cam.ViewportToWorldPoint(uv);
                if (!bounds.Contains(point) || col.GetComponentsInParent<UIPanel>(false).Any(p => !p.IsVisible(point))) continue;
                if (found != null) return false;
                found = row;
            }
#if !WINTERMUTE
            var bp = found?.GetBlueprintData();
#else
            var bp=found?.GetBlueprintItem();
#endif
            if (bp == null) return false;
            int index = recipes.IndexOf(bp);
            if (index < 0) return false;
#if !WINTERMUTE
            list.SetFocused(true);
            list.SetSelectedIndex(index, false, true);
#else
            // Legacy OnBlueprintDisplayClicked adds the scroll offset itself.
            int visible=index-panel.m_CurrentBlueprintDisplayOffset;
            var displays=panel.m_BlueprintDisplays;
            if(visible<0 || visible>=displays.Count || displays[visible]!=found)return false;
            panel.OnBlueprintDisplayClicked(visible);
            if(panel.m_CurrentBlueprintIndex!=index)return false;
#endif
            return true;
        }
        catch (Exception ex)
        {
            if (!_recipePointerFaultLogged) LoggerInstance.Warning("VR crafting selection: " + ex.Message);
            _recipePointerFaultLogged = true;
            return false;
        }
    }

    private bool checkingRelease,buttonCallback;
    private static void ObservedButtonClick()
    {
        var c=Instance;
        if(c!=null && c.checkingRelease)c.buttonCallback=true;
    }

    private void ProcessP5MenuMouse(UICamera camera,bool forceRelease=false)
    {
        if (_p5MenuMouseFrame == Time.frameCount && !forceRelease) return;
        _p5MenuMouseFrame = Time.frameCount;
        var mouse = UICamera.GetMouse(0);
        if (mouse == null) return;
        bool ownsPress = _p5MenuOwnedPressedWidget != null && mouse.pressed == _p5MenuOwnedPressedWidget
            && mouse.pressTime == _p5MenuOwnedPressTime;
        if (!_controllerMenuMouseDown && ownsPress)
        {
            // The input camera or pointer disappeared before it could dispatch the release.
            forceRelease = true;
            _controllerMenuMouseDown = true;
            _p5MenuRequiresNeutral = true;
        }
        else if (!_controllerMenuMouseDown && !ownsPress)
            _p5MenuOwnedPressedWidget = null;
        // XR motion callbacks can sample the physical right controller between
        // the title pointer update and NGUI. The active hand owns this transaction.
        if(afterLife && !afterLifeReady)_p5MenuRequiresNeutral=true;
        bool pointerHeld=_titleActive ? _titleHeld : (_rightTriggerHeld || _rightPrimaryButton.Held);
        bool pointerPressed=_titleActive ? _titlePressed : (_rightTriggerPressedThisFrame || _rightPrimaryButton.PressedThisFrame);
        if(_p5MenuRequiresNeutral && !pointerHeld)_p5MenuRequiresNeutral=false;
        var valid = !forceRelease && !_p5MenuRequiresNeutral && _p5MenuPointerValid && P5MenuHasFocus();
        if (vrOpen) valid=false; // finish a previous native press without a click
        bool touchGrip = _choiceShown && ((_choiceTouch < 0 && _leftGripButton.Held)||(_choiceTouch > 0 && _rightGripButton.Held));
        bool touchEdge = _choiceShown && ((_choiceTouch < 0 && _leftGripButton.PressedThisFrame)||(_choiceTouch > 0 && _rightGripButton.PressedThisFrame));
        var held = valid && (_choiceShown ? touchGrip : pointerHeld);
        var pressed = held && !_controllerMenuMouseDown
            && (_choiceShown ? touchEdge : pointerPressed)
            && _p5MouthAttemptFrame != Time.frameCount;
        var released = _controllerMenuMouseDown && !held;
        if((pointerPressed || touchEdge) && !vrOpen){
            SupportNote(!valid? (forceRelease?"press blocked: forced release":_p5MenuRequiresNeutral?"press blocked: awaiting neutral":
                !_p5MenuPointerValid?"press blocked: ray off panel":"press blocked: no focus"):
                !pressed?"press blocked: busy or gated":"press: ray ready");
        }
        if (!ownsPress && MenuPointerBusy(mouse))
        {
            if(pointerPressed || touchEdge)SupportNote("press blocked: other pointer");
            // NGUI shares this pointer across input sources. Even a hover tick
            // writes the current target of an in-progress native drag.
            if (_controllerMenuMouseDown || pointerHeld)
                _p5MenuRequiresNeutral = true;
            _controllerMenuMouseDown = false;
            _p5MenuOwnedPressedWidget = null;
            return;
        }
        var previousTouch = UICamera.currentTouch;
        var previousId = UICamera.currentTouchID;
        var previousKey = UICamera.currentKey;
        var previousCamera = UICamera.currentCamera;
        var previousCurrent = UICamera.current;
        try
        {
            UICamera.current = camera;
            UICamera.currentTouch = mouse;
            UICamera.currentTouchID = -1;
            UICamera.currentKey = KeyCode.Mouse0;
            UICamera.currentScheme = UICamera.ControlScheme.Mouse;
            var oldPosition = mouse.pos;
            if (valid)
            {
                mouse.lastPos = oldPosition;
                mouse.pos = _p5MenuPointerPixels;
                if (!_choiceShown && (pressed || ownsPress)) {
                    var p=mouse.pos;
                    _menuAnchor.Filter(pressed,Screen.height,ref p.x,ref p.y,pressed && !_titleActive && _rightPrimaryButton.PressedThisFrame);
                    mouse.pos=p;
                }
                mouse.delta = pressed ? Vector2.zero : mouse.pos - oldPosition;
                UICamera.lastTouchPosition = mouse.pos;
                if (!UICamera.Raycast(new Vector3(mouse.pos.x, mouse.pos.y, 0f)))
                    UICamera.hoveredObject = null;
                mouse.current = UICamera.hoveredObject;
                if(pressed && !_titleActive && !_choiceShown && ClickMealBack(mouse.current,mouse.pos)){
                    _p5MenuRequiresNeutral=true;
                    return;
                }
                if (pressed && !_titleActive && !_choiceShown && mouse.current == null
                    && pointerPressed && TrySelectVrRecipe(mouse.pos))
                {
                    SupportNote("crafting selection handled");
                    _p5MenuRequiresNeutral = true;
                    return;
                }
            }
            else
            {
                // A lost ray/focus cancels the press, never clicks whichever
                // foreign OS cursor location happens to be under a widget.
                mouse.delta = Vector2.zero;
                mouse.current = null;
                UICamera.hoveredObject = null;
            }
            if (_encounterMenuAnchored || _encounterButton != null)
                UpdateEncounterHover(mouse.current);
            else if(!held)TrackMenuButton(valid?mouse.current:null);
            if (pressed)
            {
                if(_choiceShown && _choiceHover>=0)
                {
                    _selectionRight=_choiceTouch>=0;
                    // Reserve the touching hand before the original UI callback.
                    // Even a fading previous brace may never take that wrist.
                    if(_boundRight==_selectionRight)_armBlend=0;
                    _boundRight=!_selectionRight;
                    _clearCycle=default;_motionContact=default;
                    var picker=InterfaceManager.GetPanel<Panel_WeaponPicker>();
                    if(picker!=null && picker.IsEnabled())picker.m_SelectedItemIndex=_choiceHover;
                }
                mouse.pressedCam = UICamera.currentCamera;
                mouse.pressTime = Time.unscaledTime;
                BeginSliderFeedback(mouse.current);
            }
            else if (mouse.pressed != null && mouse.pressedCam != null)
                UICamera.currentCamera = mouse.pressedCam;
            // NGUI can clear the pending click when its tooltip timer
            // expires. Only an unchanged enabled menu button under this
            // exact press may commit. Never synthesize a second click.
            if(released && ownsPress && valid && !_choiceShown && !mouse.dragStarted &&
               _menuAnchor.Stationary && mouse.current && mouse.current==mouse.pressed &&
               mouse.current.GetComponentInParent<UIButton>() is {} button && button &&
               button.isEnabled && button.isActiveAndEnabled && !_sliderFeedback.Active &&
               !mouse.current.GetComponentInParent<UISlider>() && !mouse.current.GetComponentInParent<UIDragScrollView>())
                mouse.clickNotification=UICamera.ClickNotification.Always;
            _sliderFeedback.Dispatching=pressed;
            bool same=released && ownsPress && mouse.current && mouse.pressed==mouse.current;
            bool dragged=released && mouse.dragStarted;
            checkingRelease=released && valid && ownsPress;
            buttonCallback=false;
            try { camera.ProcessTouch(pressed, released); }
            finally {
                checkingRelease=false;
                _sliderFeedback.Dispatching=false;
                if(released) _sliderFeedback.Active=false;
            }
            if (pressed)
            {
                SupportNote(mouse.pressed==null?"native press: no widget":"native press: widget");
                _p5MenuOwnedPressedWidget = mouse.pressed;
                _p5MenuOwnedPressTime = mouse.pressTime;
            }
            if(released)SupportNote(!valid?"native release cancelled":
                $"native release same={same} drag={dragged} buttonCallback={buttonCallback}");
            if(released)_p5MenuOwnedPressedWidget=null;
            mouse.last = mouse.current;
            _controllerMenuMouseDown = held && (_controllerMenuMouseDown || pressed);
        }
        finally
        {
            UICamera.currentTouch = previousTouch;
            UICamera.currentTouchID = previousId;
            UICamera.currentKey = previousKey;
            UICamera.currentCamera = previousCamera;
            UICamera.current = previousCurrent;
        }
    }

    private void ReleaseP5MenuMouse()
    {
        _p5MenuPointerValid = false;
        if (_encounterButton != null) UpdateEncounterHover(null);
        TrackMenuButton(null);
        if(!_controllerMenuMouseDown&&_p5MenuOwnedPressedWidget==null)return;
        var mouse=UICamera.GetMouse(0);
        var camera = UICamera.eventHandler;
        if (camera == null || mouse == null)
        {
            _controllerMenuMouseDown = false;
            _p5MenuRequiresNeutral = true;
            return;
        }
        if (!_controllerMenuMouseDown && mouse.pressed == null)
        {
            _p5MenuOwnedPressedWidget = null;
            return;
        }
        // Releasing at the invalid ray clears native Press/Drag ownership.
        // An actual ray/menu close can occur after its Press in this frame.
        // Flush one native Release at an invalid target immediately; no click
        // and no orphaned pressed widget survives into the next UI generation.
        try{ProcessP5MenuMouse(camera,forceRelease:true);}
        catch
        {
            _controllerMenuMouseDown = false;
            _p5MenuRequiresNeutral = true;
        }
    }
}
