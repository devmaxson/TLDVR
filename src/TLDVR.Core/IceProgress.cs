using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Only the native ice action owns this small display. Its timer, cancel
    // handler, fishing roll and all selectable menus stay with the game.
    private P5NativeHudPiece iceProgress;
    private IceFishingHole iceHole;
    private IceFishingHole iceCatchOwner;
    private P5HudText iceCatchText;
    private bool catchInfoStarted;
    private float catchClearance;
    // A tip-up stops fishing when collected, BEFORE the game presents the
    // caught gear. Native inspection ownership, not the clock, identifies it.
    private bool IsIceCatch => _inspectModeActive && iceCatchOwner!=null &&
        GameManager.GetPlayerManagerComponent()?.m_IceFishingHole==iceCatchOwner;
    private void ClearIceCatch()
    {
        if(HasRewardView)LeaveReward();else EndCatchView();
        iceCatchOwner=null;
        if(iceCatchText?.Root!=null) UnityEngine.Object.Destroy(iceCatchText.Root);
        iceCatchText=null;
    }
    private void RefreshIceCatch()
    {
        var physical=_sessionStarted && !_titleActive && ProcessCatch();
        if(HasRewardView)return;
        if(iceCatchOwner==null || !_sessionStarted || _titleActive || (!IsIceCatch && !iceCatchOwner.IsFishingInProgress)){
            if(iceCatchText!=null || iceCatchOwner!=null) ClearIceCatch();
            return;
        }
        if (physical && IsIceCatch && !IsGameObjectActive(_menuQuad) && catchView != null)
        {
            if (!catchInfoStarted)
            {
                catchInfoStarted = true;
                var extent = Vector3.Scale(catchBounds.extents, catchView.localScale);
                var up = Quaternion.Inverse(FishDisplayRotation(catchGear.name)) * Vector3.up;
                catchClearance = Vector3.Dot(Abs(up), extent) + PhysicalItemInfoVerticalClearance;
                ShowPhysicalItemInfo(catchGear, false, PhysicalItemInfoSource.IceCatch);
            }
            if (_physicalItemInfoSource == PhysicalItemInfoSource.IceCatch && _physicalItemInfoGear == catchGear)
            {
                if (iceCatchText?.Root != null) iceCatchText.Root.SetActive(false);
                if (iceHand != null && float.IsPositiveInfinity(_physicalItemInfoFadeOutAt))
                    _physicalItemInfoFadeOutAt = Time.realtimeSinceStartup + PhysicalItemInfoReadSeconds;
                return;
            }
        }
        if(iceHand!=null || !IsIceCatch || _xrWorldCamera==null || IsGameObjectActive(_menuQuad)){
            if(iceCatchText?.Root!=null) iceCatchText.Root.SetActive(false);
            return;
        }
        var hud=InterfaceManager.GetPanel<Panel_HUD>();
        var title=hud?.m_InspectMode_Title;
        if(title==null || string.IsNullOrWhiteSpace(title.text))return;
        iceCatchText??=CreateP5HudText("TLDVR-Fishing-Catch",960,135,36,title);
        if(iceCatchText==null)return;
        var weight=hud.m_InspectMode_Weight?.text;
        var header=title.text+(string.IsNullOrWhiteSpace(weight)?"":"   "+weight);
        var take=hud.m_InspectMode_Take?.text;
        var leave=hud.m_InspectMode_PutBack?.text;
        var prompt=physical || string.IsNullOrWhiteSpace(take) || string.IsNullOrWhiteSpace(leave) ? "" : "\nA   "+take+"       B   "+leave;
        iceCatchText.Label.text=header+prompt;
        var root=iceCatchText.Root;
        if(physical)root.transform.SetPositionAndRotation(catchSeat+Vector3.up*.15f,catchFacing);
        else root.transform.SetPositionAndRotation(_inspectAnchorPosition+_inspectAnchorRotation*Vector3.up*.167f,_inspectAnchorRotation);
        root.transform.localScale=Vector3.one*.00065f;
        root.SetActive(true);
    }
    private IntPtr iceHandler;
    private Renderer iceScreen;
    private UISprite iceVignette;
    private bool iceVignetteEnabled;
    private void SetIceVignette(GameObject source)
    {
        if(iceVignette!=null && iceVignette.gameObject!=source){
            iceVignette.enabled=iceVignetteEnabled;
            iceVignette=null;
        }
        if(source==null)return;
        if(iceVignette==null){
            var graphic=source.GetComponent<UISprite>();
            if(graphic==null || graphic.spriteName!="vignetteFullscreen")return;
            iceVignette=graphic;
            iceVignetteEnabled=graphic.enabled;
        }
        // Only the cropped flat artwork. Keep the popup, its callbacks, the
        // native clock and fades alive even while its parent changes state.
        if(iceVignette.enabled)iceVignette.enabled=false;
    }
    private bool iceScreenEnabled,iceHadCursor,iceHadBack;
    private GameObject iceCursor,iceBack;
    private Vector3 icePoint;
    private Quaternion iceRotation;
    private bool iceBlocked;
    private bool StudyProgressActive =>
        CharcoalItem.m_CharcoalItemInUseForSurvey!=null ||
        InterfaceManager.GetPanel<Panel_Inventory_Examine>() is { } examine && examine && examine.m_ReadInProgress;
    private void InstallStudyHooks(){
        try{
            _harmony.Patch(AccessTools.Method(typeof(Panel_Inventory_Examine),nameof(Panel_Inventory_Examine.AccelerateTimeOfDay)),
                prefix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(KeepStudyView)));
        }catch(Exception e){LoggerInstance.Warning("Optional research view unavailable: "+e.Message);}
    }
    private static void KeepStudyView(Panel_Inventory_Examine __instance,ref bool __1){
        if(Instance?._sessionStarted==true && !Instance.viewOnly &&
           (__instance.m_ReadInProgress || __instance.IsResearchItem()))__1=false;
    }
    private float MeterWidth(){
        if(StudyProgressActive)return .133f;
        if(_xrWorldCamera==null)return .18f;
        float distance=Vector3.Distance(_xrWorldCamera.transform.position,icePoint);
        return iceHandler==IntPtr.Zero ? Mathf.Clamp(distance*.265f,.152f,.356f)
            : Mathf.Clamp(distance*.185f,.115f,.245f);
    }
    private float nextIceCheck;
    private bool IceOwnsDisplay => iceProgress?.Root != null && iceProgress.Root.activeInHierarchy && iceScreen != null;

    private bool lastFishingGap;
    // Limit the movement lease to the exact native, cancellable activity being shown.
    private bool walkingIce;
    private bool WorkingInWorld => IceOwnsDisplay && (walkingIce || (working?.View!=null && working.Owns))
        && !_inspectModeActive && !vrOpen && _sessionFocused && !HasEncounterControl;
    private bool IcePanelHandoff()
    {
        if(IsIceCatch)return true;
        if(iceCatchOwner==null || !iceCatchOwner.IsFishingInProgress)return false;
        var bar=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        return bar==null || !bar.IsEnabled() || bar.m_Slider==null ||
            !bar.m_Slider.gameObject.activeInHierarchy || bar.IsPaused() || bar.m_handler==null;
    }

    private void ReleaseIceDisplay()
    {
        walkingIce=false;
        if(iceCancel?.Root!=null)UnityEngine.Object.Destroy(iceCancel.Root);
        iceCancel=null;
        if(workCost?.Root!=null)UnityEngine.Object.Destroy(workCost.Root);
        if(workEnergy?.Root!=null)UnityEngine.Object.Destroy(workEnergy.Root);
        workCost=null;workEnergy=null;workRead=false;workCaption=null;
        if(cancelDisc)UnityEngine.Object.Destroy(cancelDisc);
        cancelDisc=null;
        if(iceScreen!=null)iceScreen.enabled=iceScreenEnabled;
        iceScreen=null;
        SetIceVignette(null);
        ReleaseP5MouthMenuObject(ref iceCursor,iceHadCursor);
        ReleaseP5MouthMenuObject(ref iceBack,iceHadBack);
        var piece=iceProgress;iceProgress=null;iceHandler=IntPtr.Zero;
        if(piece!=null)DestroyP5NativePiece(piece);
    }
    private void ResetIceDisplay()
    {
        iceHole=null;iceBlocked=false;nextIceCheck=0;ReleaseIceDisplay();
    }
    // The fishing recipes and raw fish inventory harvest use the HUD's
    // accelerated-time widget. They do not own a fishing hole or alter its
    // catch/confirm state. Keep panel transitions and the native clock intact.
    private static bool IsFishingRecipe(string gear) => gear is
        "GEAR_Hook" or "GEAR_Line" or "GEAR_HookAndLine" or "GEAR_TipUp" or
        "GEAR_FishingLureA" or "GEAR_FishingLureB" or "GEAR_FishingLureC" or "GEAR_FishingLureD";

    private bool TryShowFishingSupplyProgress()
    {
        var timer=_p5SpatialNativeHud?.m_AccelTimePopup;
        bool manualWork=working?.View!=null && working.Owns;
        if(manualWork && timer?.m_Slider!=null && (!timer.m_Active || !timer.m_Slider.gameObject.activeInHierarchy)){
            // The native HUD normally only publishes this popup during
            // accelerated time. Waiting for strikes must still show that
            // exact artwork without starting the accelerated clock.
            var panel=working.Panel;
            timer.m_activeAccelerator=panel.Cast<Il2CppTLD.UI.IAccelerateTimeProvider>();
            timer.m_CancelCallback=panel.GetCancelAction();
            timer.SetActive(true,false);
            if(timer.m_ActionObject && !timer.m_ActionObject.activeSelf)timer.m_ActionObject.SetActive(true);
            if(!timer.m_Slider.gameObject.activeSelf)timer.m_Slider.gameObject.SetActive(true);
            if(timer.m_Label_Action)timer.m_Label_Action.text=panel.GetActionText();
            if(timer.m_Sprite_Action)timer.m_Sprite_Action.spriteName=panel.GetSpriteName();
            timer.m_Slider.value=working.Count/(float)working.Required;
        }
        if(working?.View!=null && working.Owns && iceProgress?.Root && iceProgress.Source && Time.timeScale>0 &&
           (timer==null || !timer.m_Active || !iceProgress.Source.gameObject.activeInHierarchy)){
            ShowIceDisplay();
            return true;
        }
        if(timer==null || (!timer.m_Active && !manualWork) || timer.m_Slider==null || Time.timeScale<=0f)return false;
        var provider=manualWork?working.Panel.Cast<Il2CppTLD.UI.IAccelerateTimeProvider>():timer.m_activeAccelerator;
        if(provider==null && !StudyProgressActive)return false;
        var examine=provider?.TryCast<Panel_Inventory_Examine>();
        var dismantle=provider?.TryCast<Panel_BreakDown>();
        var makingBait=examine!=null && examine.m_HarvestInProgress && examine.m_GearItem!=null;
        bool study=StudyProgressActive || provider?.TryCast<CharcoalItem>()!=null || provider?.TryCast<ResearchItem>()!=null ||
            (examine!=null && examine.m_ReadInProgress && examine.m_GearItem?.m_ResearchItem!=null);
        if(!study && !makingBait && (dismantle==null || !dismantle.m_IsBreakingDown)){
            var craft=provider.TryCast<Panel_Crafting>()?.m_CraftingOperation;
            if(craft==null || !craft.InProgress || craft.Blueprint?.m_CraftedResultGear==null)
                return false;
        }
        foreach(var state in _vrMenuPanels){
            var t=state.Panel;
            if(t==null || !t.gameObject.activeInHierarchy || !state.IsOpen)continue;
            if(t.name is "Panel_Crafting" or "Panel_Inventory" or "Panel_Inventory_Examine" or "Panel_BreakDown" || (study && t.name=="Panel_GenericProgressBar"))continue;
            return false;
        }
        var source=timer.m_Slider.transform;
        if(!source.gameObject.activeInHierarchy && !manualWork)return false;
        // The native clock half-dims the world behind the flat progress UI.
        // Return just that transition to clear when our world timer replaces
        // the panel. Never touch fades with callbacks, full fades or pauses.
        if(CameraFade.m_OnFadeFinished==null &&
           ((study && CameraFade.m_TargetAlpha>.01f) ||
            (iceProgress!=null && iceProgress.Source==source && Mathf.Abs(CameraFade.m_TargetAlpha-.5f)<.001f &&
             CameraFade.m_StartAlpha<.005f && CameraFade.CurrentAlpha<=.501f)))
        {
            CameraFade.FadeTo(0f,.06f,0f,null);
        }
        if(study){
            var head=_xrWorldCamera.transform;
            if(iceProgress==null || iceProgress.Root==null || iceProgress.Source!=source){
                ReleaseIceDisplay();
                iceProgress=BindP5NativePiece("Study action progress",source,Vector2.zero,.18f);
                if(iceProgress==null)return false;
            }
            UpdateP5NoticeBodyFrame(head);
            icePoint=_p5NoticeBodyOrigin+_p5NoticeBodyRotation*new Vector3(0,-.215f,1.10f);
            iceRotation=_p5NoticeBodyRotation;
            ShowIceDisplay();
            return true;
        }
        if(iceProgress==null || iceProgress.Root==null || iceProgress.Source!=source){
            ReleaseIceDisplay();
            var head=_xrWorldCamera.transform;
            var forward=Vector3.ProjectOnPlane(head.forward,Vector3.up);
            if(forward.sqrMagnitude<.001f)return false;
            icePoint=head.position+forward.normalized*.72f-Vector3.up*.30f;
            // Prefer the work surface as a whole. ClosestPoint on a box
            // projects the prompt onto its near edge and changes with eye height.
            // Use the very object that opened the action. Two nearby stations
            // and looking away during menu confirmation must not change it.
            Component target=dismantle?.m_BreakDown;
            if(!target && !makingBait)
                target=provider.TryCast<Panel_Crafting>()?.m_CurrentLocation?.TryCast<Component>();
            if(target){
                var station=target.GetComponentInParent<WorkBench>();
                var root=station?station.transform:target.transform;
                var bounds=new Bounds();
                bool found=false;
                foreach(var col in root.GetComponentsInChildren<Collider>(false)){
                    if(!col || !col.enabled || col.isTrigger)continue;
                    if(!found){bounds=col.bounds;found=true;}else bounds.Encapsulate(col.bounds);
                }
                if(found){
                    icePoint=working?.View!=null ? working.Touch+Vector3.up*.2f : bounds.center;
                    if(working?.View==null)icePoint.y=Mathf.Clamp(bounds.max.y+.19f,head.position.y-.47f,head.position.y-.10f);
                }
            }
            if(working?.View!=null){
                // Place it next to the impact on the side opposite the tool.
                var normal=Vector3.ProjectOnPlane(head.position-working.Touch,Vector3.up).normalized;
                var side=Vector3.Cross(normal,Vector3.up);
                icePoint=working.Touch+Vector3.up*.235f+normal*.092f+side*(working.Hand.Right?-.155f:.155f);
            }
            iceRotation=Quaternion.LookRotation(icePoint-head.position,Vector3.up);
            iceProgress=BindP5NativePiece("Fishing supplies",source,Vector2.zero,.18f);
            LoggerInstance.Msg($"Spatial supply timer icon={timer.m_Sprite_Action?.spriteName} at={icePoint} eye={head.position} start={CameraFade.m_StartAlpha} target={CameraFade.m_TargetAlpha} active={CameraFade.IsFading} cb={CameraFade.m_OnFadeFinished!=null}");
            if(iceProgress==null)return false;
        }
        ShowIceDisplay();
        return true;
    }
    private sealed class HeldTin
    {
        public GearItem Tin,Tool;
        public PhysicalHandGrabState Hand,ToolHand;
        public Vector3 Point,TinCurl,ToolCurl;
        public Transform TinView,ToolView;
        public int Scene;
        public bool Started,OpeningFinished,TinViewOpened,Research,DropRequested,CancelSent;
        public Vector3 DropPosition,RelativePosition;
        public Quaternion DropRotation,RelativeRotation;
        public float ClosedAt=-1f;
        public void Close(){
            if(TinView)UnityEngine.Object.Destroy(TinView.gameObject);
            if(ToolView)UnityEngine.Object.Destroy(ToolView.gameObject);
            TinView=ToolView=null;
        }
    }
    private HeldTin pendingTin;
    private bool heldTinHooksAttempted;
    private void InstallHeldTinOpeningHooks()
    {
        if(heldTinHooksAttempted)return;
        heldTinHooksAttempted=true;
        try
        {
            _harmony.Patch(AccessTools.Method(typeof(PlayerManager),"UseFoodInventoryItem",new[]{typeof(GearItem)}),
                prefix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(KeepOpenedHeldTin)));
            _harmony.Patch(AccessTools.Method(typeof(PlayerManager),"OnFoodOpeningComplete",new[]{typeof(bool),typeof(bool),typeof(float)}),
                postfix:new HarmonyLib.HarmonyMethod(typeof(CoreMod),nameof(HeldTinOpeningCompleted)));
        }
        catch(Exception e){LoggerInstance.Warning("Optional held-can opening hooks unavailable: "+e.Message);}
    }

    private static bool KeepOpenedHeldTin(PlayerManager __instance,GearItem __0,ref bool __result)
    {
        var core=Instance;
        var pending=core?.pendingTin;
        // TLD automatically calls food use after its native opening action.
        // The physically held tin must be returned first; actual consumption is
        // admitted exclusively by the existing mouth gesture afterward.
        if (core?._sessionStarted==true && pending!=null && __0 && pending.Tin==__0 &&
            __instance==GameManager.GetPlayerManagerComponent() && __0.m_FoodItem && __0.m_FoodItem.m_Opened)
        {
            __result=false;
            core.LoggerInstance.Msg("VR held can: native automatic eating skipped after opening "+__0.name);
            return false;
        }
        return true;
    }

    private static void HeldTinOpeningCompleted(PlayerManager __instance,bool __0)
    {
        var core=Instance;
        var pending=core?.pendingTin;
        if(pending==null || __instance!=GameManager.GetPlayerManagerComponent())return;
        pending.OpeningFinished=true;
        core.LoggerInstance.Msg($"VR held can opening complete success={__0}, opened={pending.Tin?.m_FoodItem?.m_Opened}, calories={pending.Tin?.m_FoodItem?.m_CaloriesRemaining:F2}, eating={__instance.m_FoodItemEaten==pending.Tin}");
    }

    private static Transform TinMeshRoot(GearItem gear)
    {
        if(!gear || !gear.m_FoodItem || !gear.m_FoodItem.m_GearRequiredToOpen)return null;
        var swap=gear.GetComponentInChildren<MeshSwapItem>(true);
        if(!swap)return null;
        var variant=gear.m_FoodItem.m_Opened?swap.m_MeshObjOpened:swap.m_MeshObjUnopened;
        return variant?variant.transform:null;
    }

    private Transform BorrowTinView(PhysicalHandGrabState hand,GearItem gear)
    {
        if(!gear)return null;
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        if(!anchor)return null;
        var view=GearDisplay(gear,null,out _,out _,visibleRoot:TinMeshRoot(gear));
        if(!view)return null;
        // A trigger may arrive in the same frame as a large tracked hand
        // motion, before the held rigidbody and rendered wrist have followed.
        // Recreate its last grip-relative pose using the current controller.
        ResolveHeldPhysicalPose(hand,anchor,false,out var position,out var rotation);
        view.SetPositionAndRotation(position,rotation);
        view.localScale=gear.transform.lossyScale;
        view.SetParent(anchor,true);
        view.gameObject.SetActive(false);
        return view;
    }
    private void UpdateHeldTinVariant(HeldTin pending)
    {
        if(pending.TinViewOpened || !pending.TinView || !pending.Tin ||
            !pending.Tin.m_FoodItem || !pending.Tin.m_FoodItem.m_Opened)return;
        pending.TinViewOpened=true;
        var variant=TinMeshRoot(pending.Tin);
        if(!variant)return;
        try
        {
            var old=pending.TinView;
            var view=GearDisplay(pending.Tin,old.parent,out _,out _,visibleRoot:variant);
            view.localPosition=old.localPosition;
            view.localRotation=old.localRotation;
            view.localScale=old.localScale;
            view.gameObject.SetActive(old.gameObject.activeSelf);
            pending.TinView=view;
            UnityEngine.Object.Destroy(old.gameObject);
        }
        catch(Exception e){LoggerInstance.Warning("Optional opened-can display unavailable: "+e.Message);}
    }
    private bool TinGrip(PhysicalHandGrabState hand)=>hand!=null &&
        (hand.Right?_rightControllerTracked&&_rightGripButton.Held:_leftControllerTracked&&_leftGripButton.Held);
    private void ClearPendingTin(){
        pendingTin?.Close();pendingTin=null;
    }
    private void ReturnTinGrip(PlayerManager pm,PhysicalHandGrabState hand,GearItem gear)
    {
        if(gear && hand!=null && gear.m_InPlayerInventory && !HandOwnsItem(hand) &&
            (hand.Right?_rightGripButton.Held:_leftGripButton.Held))
            ReturnBorrowedTool(pm,hand,gear,refreshFoodMesh:gear.m_FoodItem && gear.m_FoodItem.m_GearRequiredToOpen);
    }

    private void SampleBorrowedTinPose(HeldTin pending)
    {
        if(pending.TinView){
            pending.DropPosition=pending.TinView.position;
            pending.DropRotation=pending.TinView.rotation;
        }else{
            var anchor=pending.Hand.Right?_rightControllerAnchor:_leftControllerAnchor;
            if(anchor){
                pending.DropPosition=anchor.TransformPoint(pending.RelativePosition);
                pending.DropRotation=anchor.rotation*pending.RelativeRotation;
            }
        }
    }

    private void ReturnHeldTin(PlayerManager pm,HeldTin pending)
    {
        if(!pending.Tin || !pending.Tin.m_InPlayerInventory)return;
        var hand=pending.Hand;
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        var world=pending.Tin.Drop(1,false,false,false);
        if(!TryGetLiveGearItem(world,out var item) || item.m_InPlayerInventory)return;
        item.InitializeInteraction();
        if(item.GetComponentInChildren<MeshSwapItem>(true) is { } swap && swap)swap.Update();
        item.transform.SetPositionAndRotation(pending.DropPosition,pending.DropRotation);
        if(!pending.DropRequested && anchor && TinGrip(hand) && !HandOwnsItem(hand)){
            BeginPhysicalGrab(hand,anchor,item,suppressItemInfoPresentation:true);
            if(hand.HeldItem==item){
                item.transform.SetPositionAndRotation(pending.DropPosition,pending.DropRotation);
                RememberTouch(hand,anchor,item.transform);
                return;
            }
        }
        item.ToggleColliders(true);
        NormalizeVrWorldGearScale(item);NormalizeVrWorldGearColliders(item);
        item.EnablePhysics();
        var body=item.GetComponent<Rigidbody>();
        if(body){
            body.position=pending.DropPosition;body.rotation=pending.DropRotation;
            body.isKinematic=false;body.useGravity=true;body.detectCollisions=true;
            body.constraints=RigidbodyConstraints.None;
            body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            ApplyReleasedPhysicsProfile(item,body);body.WakeUp();
            RegisterReleasedGearGuard(item,body);
        }
        LoggerInstance.Msg($"VR borrowed item returned to world: {item.name}, released={pending.DropRequested}");
    }

    private bool TryShowHeldTinProgress()
    {
        var pending=pendingTin;
        if(pending==null)return false;
        var pm=GameManager.GetPlayerManagerComponent();
        if(!_sessionStarted || _titleActive || !pm ||
            pending.Scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){
            ClearPendingTin();return false;
        }
        UpdateHeldTinVariant(pending);
        var chooser=InterfaceManager.GetPanel<Panel_CanOpening>();
        bool choosing=chooser && chooser.IsEnabled();
        var tracked=pending.Hand.Right?_rightControllerTracked:_leftControllerTracked;
        if(!pending.DropRequested && tracked && !TinGrip(pending.Hand)){
            pending.DropRequested=true;
            SampleBorrowedTinPose(pending);
        }
        if(pending.TinView && pending.TinView.gameObject.activeSelf!=(!pending.DropRequested && TinGrip(pending.Hand)))
            pending.TinView.gameObject.SetActive(!pending.DropRequested && TinGrip(pending.Hand));
        if(pending.ToolView && pending.ToolView.gameObject.activeSelf!=TinGrip(pending.ToolHand))
            pending.ToolView.gameObject.SetActive(TinGrip(pending.ToolHand));
        var progress=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        var timer=!pending.Research && progress && progress.IsEnabled() && progress.m_Slider && progress.m_handler!=null
            && progress.m_handler.Target?.TryCast<PlayerManager>()==pm
            && !pending.OpeningFinished;
        if(pending.DropRequested && !pending.Research && !pending.CancelSent){
            if(timer && progress.CanUserCancelAction()){
                pending.CancelSent=true;progress.Cancel();return true;
            }
            if(choosing){pending.CancelSent=true;chooser.OnCancel();return true;}
        }
        if(timer && IsGameObjectActive(_menuQuad) && !_inspectModeActive){
            pending.Started=true;
            var source=progress.m_Slider.transform;
            if(iceProgress==null || iceProgress.Source!=source){
                ReleaseIceDisplay();
                icePoint=pending.Point+Vector3.up*.16f;
                iceHandler=progress.m_handler.Pointer;
                iceProgress=BindP5NativePiece("Can opening",source,Vector2.zero,.18f);
            }
            if(iceProgress!=null){
                if(pending.TinView && pending.TinView.gameObject.activeSelf){
                    var eye=_xrWorldCamera.transform;
                    icePoint=pending.TinView.position+eye.up*.15f+eye.forward*.025f;
                }
                walkingIce=progress.CanUserCancelAction();
                ShowIceDisplay();return true;
            }
        }
        if (pending.Started && !timer && !choosing && iceProgress!=null)
        {
            // The native panel closes one frame before the VR menu plane.
            // Keep the plane hidden through that exact transition and remove
            // the now-finished world progress graphic immediately.
            walkingIce=false;
            if(iceProgress.Root)iceProgress.Root.SetActive(false);
            if(iceCancel?.Root)iceCancel.Root.SetActive(false);
            bool anotherPanel=_vrMenuPanels.Any(state=>state.Panel && state.Panel.gameObject.activeInHierarchy && state.IsOpen &&
                (progress==null || state.Panel!=progress.transform));
            if(IsGameObjectActive(_menuQuad) && !anotherPanel)return true;
            ReleaseIceDisplay();
        }
        if(choosing || pm.IsActionInProgress || timer){
            pending.ClosedAt=-1f;return false;
        }
        if(pending.ClosedAt<0)pending.ClosedAt=Time.unscaledTime;
        if(Time.unscaledTime-pending.ClosedAt<.15f || IsModalWorldInteractionUiActive())return false;
        if(pm.GetControlMode()!=PlayerControlMode.Normal)return false;
        if(!pending.DropRequested)SampleBorrowedTinPose(pending);
        ClearPendingTin();
        ReturnTinGrip(pm,pending.ToolHand,pending.Tool);
        ReturnHeldTin(pm,pending);
        return false;
    }

    private void RefreshIceDisplay()
    {
        if(TryShowHeldTinProgress())return;
        if(!_sessionStarted||_titleActive||_xrWorldCamera==null||_menuQuad==null
           ||(!IsGameObjectActive(_menuQuad) && !StudyProgressActive && !Fire.IsStartingFireUIInProgress() && !(working?.View!=null && working.Owns))
           ||_inspectModeActive||_calibrationHand!=null||_p5MouthHand!=null){
            if(iceProgress!=null||iceHole!=null)ResetIceDisplay();
            return;
        }
        if(TryShowFishingSupplyProgress())return;
        var progress=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        var fire=progress && progress.IsEnabled()?progress.m_handler?.Target?.TryCast<Fire>():null;
        if(progress && progress.IsEnabled() && progress.m_handler!=null && Fire.IsStartingFireUIInProgress()){
            fire??=InterfaceManager.GetPanel<Panel_FireStart>()?.m_FireplaceInteraction?.Fire;
        }
        if(fire && Fire.IsStartingFireUIInProgress() && progress.m_Slider){
            var fireSource=progress.m_Slider.transform;
            if(iceProgress==null || iceProgress.Source!=fireSource){
                ReleaseIceDisplay();
                iceProgress=BindP5NativePiece("Fire starting progress",fireSource,Vector2.zero,.18f);
                if(iceProgress==null)return;
                iceHandler=progress.m_handler.Pointer;
            }
            var eye=_xrWorldCamera.transform;
            var host=fire.GetComponentInParent<FireplaceInteraction>() ?? InterfaceManager.GetPanel<Panel_FireStart>()?.m_FireplaceInteraction;
            var at=host ? FindInteractionAnchor(host.gameObject,out _) : fire.transform.position;
            var toward=(eye.position-at).normalized;
            icePoint=at+toward*.085f+Vector3.up*.12f;
            iceRotation=Quaternion.LookRotation(icePoint-eye.position,Vector3.up);
            ShowIceDisplay();
            return;
        }
        var clear=InterfaceManager.GetPanel<Panel_IceFishingHoleClear>();
        var fish=InterfaceManager.GetPanel<Panel_IceFishing>();
        if(clear!=null && clear.IsEnabled() && clear.m_IceFishingHole!=null)iceHole=clear.m_IceFishingHole;
        if(fish!=null && fish.IsEnabled() && fish.m_IceFishingHole!=null)iceHole=fish.m_IceFishingHole;
        if(progress==null||!progress.IsEnabled()||progress.m_Slider==null||progress.m_handler==null
            || !progress.m_Slider.gameObject.activeInHierarchy || progress.IsPaused()){
            if(iceProgress!=null)ReleaseIceDisplay();
            return;
        }
        var callback=progress.m_handler;
        if(iceHandler!=IntPtr.Zero && iceHandler!=callback.Pointer)ReleaseIceDisplay();
        var owner=callback.Target;
        var direct=owner?.TryCast<IceFishingHole>();
        var clearing=clear!=null && clear.IsClearingIce() && owner?.TryCast<Panel_IceFishingHoleClear>()==clear;
        if(direct!=null)iceHole=direct;
        // A physical strike dispatches PerformInteraction and UseTool together.
        // The intermediate tool panel can already be hidden on the first frame.
        if(clearing)iceHole=clear.m_IceFishingHole??iceBorrowed?.Hole??iceHole;
        if(iceHole==null||(!clearing && (iceHole.m_State!=FishingState.ActiveFishing ||
            (direct==null && (fish==null || owner?.TryCast<Panel_IceFishing>()!=fish))))){
            if(iceProgress!=null)ReleaseIceDisplay();
            return;
        }
        if(!clearing)iceCatchOwner=iceHole;
        // Do not cover a pause, catch, inventory or confirmation dialog.
        if(Time.unscaledTime>=nextIceCheck){
          nextIceCheck=Time.unscaledTime+.05f;iceBlocked=false;
          foreach(var state in _vrMenuPanels){
            var t=state.Panel;
            if(t==null||!t.gameObject.activeInHierarchy || t==progress.transform || (clear!=null&&t==clear.transform) || (fish!=null&&t==fish.transform))continue;
            if(t.name is "Panel_GenericProgressBar" or "Panel_IceFishing" or "Panel_IceFishingHoleClear")continue;
            if(state.IsOpen){iceBlocked=true;break;}
          }
        }
        if(iceBlocked){ReleaseIceDisplay();return;}
        if(progress.CanUserCancelAction() && GameManager.GetPlayerTransform() is { } actor && actor &&
            Vector3.ProjectOnPlane(actor.position-iceHole.transform.position,Vector3.up).sqrMagnitude>2.05f*2.05f){
            progress.MarkForCancel();
            walkingIce=false;
            return;
        }
        var source=progress.m_Slider.transform;
        if(iceProgress==null||iceProgress.Root==null||iceProgress.Source!=source){
            ReleaseIceDisplay();
            var head=_xrWorldCamera.transform;
            // The action belongs to the ice, not to the opening head pose.
            // Retain a little vertical space for the native tip-up and flag.
            var spot=iceHole.transform.position;
            var floorToEye=head.position-spot;
            var edge=Vector3.ProjectOnPlane(floorToEye,Vector3.up);
            var activeLine=iceHole.m_ActiveTipup!=null;
            float lift=activeLine ? .46f : .29f;
            icePoint=spot+Vector3.up*Mathf.Min(lift,Mathf.Max(.12f,floorToEye.y*.55f));
            // Menu and gesture share the centre of the same hole.
            var face=icePoint-head.position;
            var up=Mathf.Abs(face.normalized.y)>.96f?head.up:Vector3.up;
            if(face.sqrMagnitude<.045f)return;
            iceRotation=Quaternion.LookRotation(face,up);
            iceProgress=BindP5NativePiece("Ice progress",source,Vector2.zero,.18f);
            if(iceProgress==null)return;
            iceHandler=callback.Pointer;
        }
        walkingIce=progress.CanUserCancelAction();
        ShowIceDisplay();
    }
    private P5HudText iceCancel,workCost,workEnergy;
    private bool workRead;
    private UILabel workCaption;
    private void ReadWorkCost()
    {
        if(workRead)return;
        workRead=true;
        var hud=_p5SpatialNativeHud;
        var timer=hud?.m_AccelTimePopup;
        var clock=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        var isClock=iceHandler!=IntPtr.Zero;
        var caption=isClock?clock?.m_ProgressBarNameLabel:timer?.m_Label_Action;
        if(caption)
            for(int i=0;i<iceProgress.SourceWidgets.Length;i++)
                if(iceProgress.SourceWidgets[i]==caption){workCaption=iceProgress.Widgets[i].TryCast<UILabel>();break;}
        var provider=isClock?null:timer?.m_activeAccelerator;
        var panel=working is { } w && w.Owns ? w.Panel : provider?.TryCast<Panel_BreakDown>();
        string duration=null,energy=null;
        float minutes=0;
        var labels=(panel?panel:InterfaceManager.GetPanel<Panel_BreakDown>())?.GetPanelInfo();
        if(panel && panel.m_IsBreakingDown)
        {
            duration=labels?.m_DurationLabel?.text;
            energy=labels?.m_EstimatedCaloriesBurnedLabel?.text;
            minutes=60f*panel.m_DurationHours;
        }
        else if(isClock)
        {
            var clear=InterfaceManager.GetPanel<Panel_IceFishingHoleClear>();
            if(!clear || !clear.IsClearingIce() || !iceHole)return;
            if(iceBorrowed is { } ice && ice.View && ice.Owns(ice.Clock))minutes=ice.Minutes;
            else if(clear.m_ToolUsed?.m_IceFishingHoleClearItem is { } tool && tool)
                minutes=iceHole.NormalizedFrozen*tool.m_NumGameMinutesToClear*(clear.m_IsBuildingHole?clear.m_BuildHoleMultiplier:1f);
        }
        else if(provider?.TryCast<Panel_Crafting>()?.m_CraftingOperation is { } craft && craft.InProgress)
            minutes=craft.m_HoursToSpendCrafting*60f;
        else if(provider?.TryCast<Panel_Inventory_Examine>() is { } examine && examine.m_HarvestInProgress)
            duration=examine.m_HarvestTime_Label?.text;

        if(minutes>0 && float.IsFinite(minutes))
        {
            if(string.IsNullOrWhiteSpace(duration))
                duration=Utils.GetExpandedDurationString(Mathf.Max(1,Mathf.CeilToInt(minutes-.0001f)));
            if(string.IsNullOrWhiteSpace(energy)){
                float rate=GameManager.GetHungerComponent()?.m_CurrentCalorieBurnPerHour??0;
                if(rate>0 && float.IsFinite(rate))energy=$"≈ {Mathf.RoundToInt(rate*minutes/60f)} kcal";
            }
        }
        if(string.IsNullOrWhiteSpace(duration))return;
        // The two native breakdown labels are the shared NGUI type samples.
        // Never re-use their values for a different action.
        var font=labels?.m_DurationLabel;
        if(!font || (!font.bitmapFont && !font.trueTypeFont))font=caption;
        if(!font)return;
        var size=Mathf.Max(32,font.fontSize);
        P5HudText Line(string id,string text){
            if(string.IsNullOrWhiteSpace(text))return null;
            var row=CreateP5HudText(id,size*26,size*2,size,font);
            if(row==null)return null;
            row.Label.maxLineCount=1;
            row.Label.text=text;
            row.Label.color=new Color(font.color.r,font.color.g,font.color.b,1f);
            row.Root.SetActive(true);
            return row;
        }
        workCost=Line("TLDVR-Action-Duration",duration);
        workEnergy=Line("TLDVR-Action-Energy",energy);
        LoggerInstance.Msg($"VR work estimate {duration} / {energy} font={size}");
    }

    private float PlaceWorkRows()
    {
        // Use the rendered title baseline instead of guessing its position
        // from the width of the ice ring or the acceleration sprite.
        float distance=Vector3.Distance(_xrWorldCamera.transform.position,icePoint);
        float unit=Mathf.Clamp(distance,.47f,1.9f);
        float step=unit*.036f;
        var up=iceRotation*Vector3.up;
        float y=(iceHandler==IntPtr.Zero?-.28f:-.405f)*MeterWidth();
        if(workCaption && workCaption.gameObject.activeInHierarchy){
            var centre=workCaption.transform.TransformPoint(workCaption.localCenter);
            float measured=Vector3.Dot(centre-icePoint,up);
            if(float.IsFinite(measured) && Mathf.Abs(measured)<MeterWidth())y=measured;
        }
        void Place(P5HudText line){
            if(line?.Root==null)return;
            y-=step;
            line.Root.transform.SetPositionAndRotation(icePoint+up*y,iceRotation);
            line.Root.transform.localScale=Vector3.one*(unit*.024f/Mathf.Max(1,line.Label.fontSize));
        }
        Place(workCost);
        Place(workEnergy);
        return y-step;
    }
    private Texture2D cancelDisc;
    // The active OpenXR binding for cancelling these actions is right B.
    // The negative letter is transparent, including against snow or a dark bench.
    private Texture2D AddActionKey(P5HudText line,bool a,float scale=1f){
        const int size=80;
        var pixels=new Color[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            float u=(x-39.5f)/39f,v=(y-39.5f)/39f;
            float d=Mathf.Sqrt(u*u+v*v);
            float lobe=Mathf.Sqrt((u-.04f)*(u-.04f)+Mathf.Pow(Mathf.Abs(v)-.255f,2));
            float bar=Mathf.Max(Mathf.Abs(u+.277f)-.088f,Mathf.Abs(v)-.582f);
            float horizontal=Mathf.Max(Mathf.Abs(u+.09f)-.143f,Mathf.Min(Mathf.Abs(v)-.079f,Mathf.Abs(Mathf.Abs(v)-.498f)-.084f));
            float round=Mathf.Max(.04f-u,Mathf.Abs(lobe-.238f)-.088f);
            float hole=Mathf.Min(bar,Mathf.Min(horizontal,round));
            if(a){
                float stem=Mathf.Abs(Mathf.Abs(u)-(.245f-.33f*v))-.092f;
                hole=Mathf.Max(Mathf.Abs(v)-.57f,Mathf.Min(stem,Mathf.Max(Mathf.Abs(u)-.246f,Mathf.Abs(v+.133f)-.082f)));
            }
            float edge=Mathf.Clamp01((.984f-d)*38f);
            pixels[y*size+x]=new Color(1f,1f,1f,edge*Mathf.Clamp01(.5f+hole*38f));
        }
        var disc=new Texture2D(size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
        disc.SetPixels(pixels);disc.Apply(false,true);
        var go=new GameObject(a?"Right A":"Right B"){layer=line.Root.layer,hideFlags=HideFlags.HideAndDontSave};
        go.transform.SetParent(line.Root.transform,false);
        var icon=go.AddComponent(Il2CppType.Of<UITexture>()).TryCast<UITexture>();
        icon.mainTexture=disc;icon.color=line.Label.color;
        icon.width=icon.height=Mathf.RoundToInt(45f*scale);icon.pivot=UIWidget.Pivot.Center;
        go.transform.localPosition=Vector3.left*(line.Label.printedSize.x*.5f+34f*scale);
        icon.panel=line.Label.panel;
        icon.panel.AddWidget(icon);
        return disc;
    }
    private void DrawIcePointer()
    {
        if(!_sessionFocused || !_rightControllerRay ||
            _titleActive || IsGameObjectActive(_menuQuad) || _handRadialSide!=0)return;
        var pm=GameManager.GetPlayerManagerComponent();
        if (!IsNativeSurvivalPlacement(pm))
        {
            _placementGhost = null;
            if (pm?.GetControlMode() != PlayerControlMode.SafehouseCustomization) return;
            bool right = _activeWorldInteractionRight;
            var editingAim=EditingAim(right);
            if(!editingAim)return;
            float editingRange=EditingRayRange(pm);
            bool editingHit=Physics.Raycast(editingAim.position,editingAim.forward,out var hit,editingRange,P5DecalMask,QueryTriggerInteraction.Ignore);
            _rightControllerRay.SetPosition(0,editingAim.position);
            _rightControllerRay.SetPosition(1,editingHit?hit.point:editingAim.position+editingAim.forward*editingRange);
            _rightControllerRay.enabled = true;
            MarkBeam(_rightControllerRay, true, false);
            return;
        }
        var aim=PlacementAim(pm);
        if(!aim)return;
        float range=Mathf.Clamp(pm.m_PlacementDistance,.15f,8f);
        if(range>=2.7f)lastNativePlacementRange=range;
        bool hitPlacement=Physics.Raycast(aim.position,aim.forward,out var target,range,P5DecalMask,QueryTriggerInteraction.Ignore);
        _rightControllerRay.SetPosition(0,aim.position);
        _rightControllerRay.SetPosition(1,hitPlacement?target.point:aim.position+aim.forward*range);
        _rightControllerRay.enabled=true;MarkBeam(_rightControllerRay,true,false);
    }

    private void ShowIceDisplay()
    {
        var head=_xrWorldCamera.transform.position;
        // Only rotate the anchored progress display when the viewpoint moves.
        var toward=icePoint-head;
        if(pendingTin!=null && !pendingTin.Research && pendingTin.Started && toward.sqrMagnitude>.04f)
            iceRotation=Quaternion.LookRotation(toward,_xrWorldCamera.transform.up);
        else if(toward.sqrMagnitude>.04f && Vector3.ProjectOnPlane(toward,Vector3.up).sqrMagnitude>.001f)
            iceRotation=Quaternion.LookRotation(toward,Vector3.up);
        var middle=icePoint;
        if(iceHandler==IntPtr.Zero && _p5SpatialNativeHud?.m_AccelTimePopup?.m_Sprite_Action is { } icon &&
           icon.transform.IsChildOf(iceProgress.Source)){
            float offset=iceProgress.Source.InverseTransformPoint(icon.transform.position).x-iceProgress.BoundsCentre.x;
            middle-=iceRotation*Vector3.right*(offset*MeterWidth()/iceProgress.Width);
        }
        if(working?.View!=null && working.Owns && iceHandler==IntPtr.Zero && _p5SpatialNativeHud?.m_AccelTimePopup?.m_Slider is { } workSlider && working.Count<working.Required)
            workSlider.value=working.Count/(float)working.Required;
        PositionP5NativePiece(iceProgress,middle,iceRotation,MeterWidth(),true,
            allowInactiveSource:working?.View!=null && working.Owns);
        if(!iceProgress.Root.activeInHierarchy){ReleaseIceDisplay();return;}
        if(iceScreen==null){
            iceScreen=_menuQuad.GetComponent<Renderer>();
            if(iceScreen==null){ReleaseIceDisplay();return;}
            iceScreenEnabled=iceScreen.enabled;
            ReleaseControllerMenuMouse();
            ResetMenuPointerSmoothing();
        }
        iceScreen.enabled=false;
        var progress=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        var allow=iceHandler!=IntPtr.Zero ? progress!=null && progress.CanUserCancelAction()
            : _p5SpatialNativeHud?.m_AccelTimePopup?.m_CancelCallback!=null;
        if(working?.View!=null && working.Owns)allow=true;
        if(!workRead)try{ReadWorkCost();}
        catch(Exception ex){workRead=true;LoggerInstance.Warning("Optional action values unavailable. "+ex.Message);}
        float cancelY=PlaceWorkRows();
        if(allow && iceCancel==null){
            iceCancel=CreateP5HudText("TLDVR-Action-Cancel",420,56,32);
            if(iceCancel!=null){
                var text=Localization.Get("GAMEPLAY_Cancel");
                iceCancel.Label.text=string.IsNullOrEmpty(text)||text=="GAMEPLAY_Cancel"?"":text;
                cancelDisc=AddActionKey(iceCancel,false,.8f);
            }
        }
        if(iceCancel?.Root!=null){
            iceCancel.Root.SetActive(allow);
            float scale=Mathf.Clamp(Vector3.Distance(_xrWorldCamera.transform.position,icePoint),.47f,1.9f)*(.024f/32f);
            var below=icePoint+iceRotation*new Vector3(28f*scale,cancelY,0);
            iceCancel.Root.transform.SetPositionAndRotation(below,iceRotation);
            iceCancel.Root.transform.localScale=Vector3.one*scale;
        }
        var hud=_p5SpatialNativeHud;
        SetIceVignette(hud!=null?hud.m_AccelTimePopup?.m_Vignette:null);
        if(_rightControllerRay!=null)_rightControllerRay.enabled=false;
        HideP5MouthMenuObject(_menuCursor,ref iceCursor,ref iceHadCursor);
        HideP5MouthMenuObject(_menuBackdrop,ref iceBack,ref iceHadBack);
    }
}
