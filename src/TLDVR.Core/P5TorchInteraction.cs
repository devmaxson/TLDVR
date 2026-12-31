using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private PhysicalHandGrabState _p5TorchSourcePanelHand;
    private GearItem _p5TorchSourcePanelGear;
    private Panel_TorchLight _p5TorchSourcePanel;
    private TorchItem _p5TorchLeavingHand;

    // One fire edge for a deliberate approach. TLD still owns availability, injection
    // animation, effect and the inventory decrement in EmergencyStimItem.OnInject.
    private GearItem _stimOwner;
    private bool _stimRight,_stimDown,_stimArmed;
    private int _stimFrame=-1,_stimPress=-1,_stimRelease=-1;
    private float _stimPrevious,_stimTime;
    private bool ForearmStimInput(PhysicalHandGrabState hand,int edge)
    {
        if(_stimFrame!=Time.frameCount || hand.NativeEquippedItem!=_stimOwner || hand.Right!=_stimRight){
            var now=Time.realtimeSinceStartup;
            if(hand.NativeEquippedItem!=_stimOwner || hand.Right!=_stimRight || now-_stimTime>.22f){
                _stimArmed=_stimDown=false;
                _stimPress=_stimRelease=-1;
                _stimPrevious=0f;
                _stimOwner=hand.NativeEquippedItem;
                _stimRight=hand.Right;
            }
            _stimFrame=Time.frameCount;
            var trigger=hand.Right?_rightTriggerHeld:_leftTriggerHeld;
            if(!trigger || !_leftControllerTracked || !_rightControllerTracked ||
                !_sessionFocused || !hand.NativeWeaponTransform || _inspectModeActive ||
                GameManager.GetPlayerManagerComponent().GetControlMode()!=PlayerControlMode.Normal){
                if(_stimDown)_stimRelease=_stimFrame;
                _stimArmed=_stimDown=false;
                _stimPrevious=0f;
            }else if(!_stimDown){
                var opposite=hand.Right?_leftControllerAnchor:_rightControllerAnchor;
                Vector3 wrist=opposite.position-opposite.forward*.068f;
                Vector3 elbow=wrist-opposite.forward*.26f;
                if(trialRig?.FullBody==true && trialWardrobe!=null){
                    int side=hand.Right?0:1;
                    wrist=trialRig.Joint(trialWardrobe.Actor.hands[side].wrist).position;
                    elbow=trialRig.Joint(3+3*side).position;
                }
                var axis=elbow-wrist;
                var visual=hand.NativeWeaponTransform;
                var local=hand.NativeDetachedLocalBounds;
                var centre=visual.TransformPoint(local.center);
                var tip=visual.TransformPoint(local.center-Vector3.up*local.extents.y);
                var nearest=wrist+axis*Mathf.Clamp(Vector3.Dot(tip-wrist,axis)/Mathf.Max(.001f,axis.sqrMagnitude),.13f,.91f);
                var d=(tip-nearest).magnitude;
                if(d>.115f)_stimArmed=true;
                var speed=(_stimPrevious-d)/Mathf.Max(.003f,now-_stimTime);
                if(_stimArmed && d<.076f && speed>.11f && Vector3.Distance(centre,nearest)>d+.013f){
                    _stimDown=true;
                    _stimArmed=false;
                    _stimPress=_stimFrame;
                    PulseControllerHaptics(hand.Right,.30f,.045f);
                }
                _stimPrevious=d;
            }
            _stimTime=now;
        }
        return edge==0?_stimDown:edge==1?_stimPress==Time.frameCount:_stimRelease==Time.frameCount;
    }

    // Probe only the burning end, never the hand, player feet or torch's
    // audio / camera-cheat offset. An idle torch cannot reach the floor test.
    private float _tipSampleAt,_tipBegan;
    private int _tipSurface,_tipGear;
    private bool _torchProbeFault;
    private TorchItem physicalTorchIgnition;
    private TorchContact torchDwell;
    private bool startingPhysicalTorch;
    private void ResetTorchContact()
    {
        startingPhysicalTorch=false;
        physicalTorchIgnition=physicalTorchContact=null;
        torchDwell=default;
        physicalTorchOutsideSince=-1f;
    }
    private TorchItem physicalTorchContact;
    private float physicalTorchOutsideSince=-1f;
    private bool PhysicalTorchLighting => physicalTorchIgnition && physicalTorchIgnition.IsSetToIgniteAfterDelay();
    private void MaintainPhysicalTorchMovement()
    {
        if(!PhysicalTorchLighting){physicalTorchIgnition=null;return;}
        var player=GameManager.GetPlayerManagerComponent();
        if(!player || player.m_ItemInHands?.m_TorchItem!=physicalTorchIgnition){
            physicalTorchIgnition=null;
            return;
        }
        if(player.GetControlMode()!=PlayerControlMode.Normal)return;
        player.m_FreezeMovement=false;
        if(!player.IsCharacterControllerEnabled())player.EnableCharacterController();
    }
    private static bool KeepPhysicalTorchHead()
    {
        var mod=Instance;
        return mod==null || (!mod.startingPhysicalTorch && !mod.PhysicalTorchLighting && !mod.FireViewActive);
    }
    // The fishing hole has a visual filler over the hut floor. Its floor
    // collider remains Wood after clearing. Keep the land ray independent.
    private IceFishingHole _torchHole;
    private float _nextHoleCheck;
    private int OpenWaterUnderTip(Vector3 tip, float now)
    {
        if (now >= _nextHoleCheck || _nextHoleCheck > now + 1f)
        {
            _nextHoleCheck = now + .28f;
            _torchHole = null;
#if !WINTERMUTE
            var holes = IceFishingHole.s_IceFishingHoles;
#else
            var holes=IceFishingHole.m_IceFishingHoles;
#endif
            if (holes == null) return 0;
            float best = .65f * .65f;
            for (int i = 0, count = holes.Count; i < count; ++i)
            {
                var h = holes[i];
                if (!h || !h.isActiveAndEnabled) continue;
                float d = (h.transform.position - tip).sqrMagnitude;
                if (d >= best) continue;
                _torchHole = h;
                best = d;
            }
        }
        var target = _torchHole;
#if !WINTERMUTE
        if (!target || !target.isActiveAndEnabled || target.m_FrozenPercent > 0f ||
            target.m_ActiveTipup || target.IsFishingInProgress) return 0;
#else
        if (!target || !target.isActiveAndEnabled || target.GetNormalizedFrozen()>0f || target.IsFishingInProgress())return 0;
#endif
        var local = tip - target.transform.position;
        return local.y <= -.02f && local.y > -.19f && local.x*local.x + local.z*local.z < .15f*.15f
            ? target.GetInstanceID() : 0;
    }

    private void CheckTorchContact(PhysicalHandGrabState hand)
    {
        if(_torchProbeFault || !_sessionFocused || !(hand.Right?_rightControllerTracked:_leftControllerTracked) ||
           hand.NativeReleasePending || !hand.NativeVisualBound ||
           !hand.HasNativeDetachedLocalBounds || !hand.NativeWeaponTransform || _menuWasOpen){torchDwell=default;return;}
        float now=Time.realtimeSinceStartup;
        if(now<_tipSampleAt)return;
        _tipSampleAt=now+.04f;
        try{
            var gear=hand.NativeEquippedItem;
            if(gear?.m_TorchItem is not { } torch || torch.IsExtinguishing() ||
                GameManager.GetPlayerManagerComponent()?.m_ItemInHands!=gear){torchDwell=default;_tipSurface=0;return;}
            var model=hand.NativeWeaponTransform;
            var bounds=hand.NativeDetachedLocalBounds;
            var tip=model.TransformPoint(bounds.center+Vector3.up*(bounds.extents.y-.012f));
            var id=gear.GetInstanceID();
            if(!torch.IsBurning()){
                _tipSurface=0;
                var host=AtFlame(tip,.09f,ignition:true);
                // The very end may already be above the fire while the
                // wrapped part of the torch is still touching the flame.
                if(!host)host=AtFlame(tip-model.up*.06f,.065f,ignition:true);
#if !WINTERMUTE
                if(!host || !host.Fire.IsBurning()){
#else
        if(!host || !host.IsBurning()){
#endif
                    torchDwell=default;
                    if(physicalTorchContact==torch){
                        if(physicalTorchOutsideSince<0f)physicalTorchOutsideSince=now;
                        if(now-physicalTorchOutsideSince>.15f){
                            if(torch.IsSetToIgniteAfterDelay())torch.CancelIgnite();
                            physicalTorchContact=null;
                        }
                    }
                    return;
                }
                physicalTorchOutsideSince=-1f;
#if !WINTERMUTE
                if(torchDwell.Try(id,host.Fire.GetInstanceID(),hand.Right,now,
                        !torch.IsSetToIgniteAfterDelay() && torch.CanBeLit() && host.CanLightTorch() &&
#else
        if(torchDwell.Try(id,host.GetInstanceID(),hand.Right,now,
            !torch.IsSetToIgniteAfterDelay() && torch.CanBeLit() && host.IsBurning() &&
#endif
                        GameManager.GetPlayerManagerComponent().GetControlMode()==PlayerControlMode.Normal)){
                    // Physical contact already located the source. IgniteFromSource
                    // starts a separate locked auto-turn *before* the delayed burn.
                    // Enter the torch's native timed fire branch directly instead.
                    physicalTorchContact=torch;
                    physicalTorchIgnition=torch;
                    startingPhysicalTorch=true;
                    try{torch.IgniteDelayed(1.5f,torch.m_IgniteAudio,true);}
                    finally{startingPhysicalTorch=false;}
                    SupportNote($"torch contact right={hand.Right} pending={torch.IsSetToIgniteAfterDelay()} lit={torch.IsBurning()}");
                    if(!torch.IsSetToIgniteAfterDelay() && !torch.IsBurning()){physicalTorchContact=null;return;}
                    MaintainPhysicalTorchMovement();
                    PulseControllerHaptics(hand.Right,.2f,.045f);
                    _tipSampleAt=now+.06f;
                }
                return;
            }
            torchDwell=default;
            physicalTorchContact=null;
            if(model.up.y>-.18f){_tipSurface=0;return;}
            int key=0;
            var actor = GameManager.GetPlayerTransform();
            if(actor && Mathf.Abs(tip.y-actor.position.y) < .42f)key=OpenWaterUnderTip(tip,now);
            bool water=key!=0;
            if(!water){
                if(!Physics.Raycast(tip+Vector3.up*.34f,Vector3.down,out var hit,.345f,
                      Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                      hit.normal.y<.34f || !hit.collider || hit.collider.transform.IsChildOf(model)){
                    _tipSurface=0;return;
                }
                key=hit.collider.GetInstanceID();
                var material=Utils.GetMaterialTagForObjectAtPosition(hit.collider.gameObject,hit.point);
                water=material=="Water";
                if(!water && material!="Snow"){_tipSurface=0;return;}
            }
            if(key!=_tipSurface || id!=_tipGear || now-_tipBegan>.45f){
                _tipGear=id;_tipSurface=key;_tipBegan=now;return;
            }
            if(now-_tipBegan<.105f)return;
            _tipSurface=0;
            if(water)torch.OnDroppedInWater();
            else torch.Extinguish(TorchState.Extinguished);
            if(!torch.IsBurning())PulseControllerHaptics(hand.Right,.2f,.045f);
        }catch(Exception e){
            _torchProbeFault=true;
            LoggerInstance.Warning("Torch surface unavailable. Native controls retained. "+e.Message);
        }
    }

    private void InstallP5TorchWorldRelease()
    {
        try
        {
            var method = AccessTools.Method(typeof(TorchItem), nameof(TorchItem.Extinguish), new[] { typeof(TorchState) });
            _harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoreMod), nameof(AllowP5TorchExtinguish)));
            var look=AccessTools.Method(typeof(PlayerManager),"RequestLookAtTarget",new[]{typeof(PlayerManager.LookAtTargetForTime)});
            if(look!=null)_harmony.Patch(look,prefix:new HarmonyMethod(typeof(CoreMod),nameof(KeepPhysicalTorchHead)));
        }
        catch (Exception e) { LoggerInstance.Warning("Torch world release hook unavailable: " + e.Message); }

    }

    private static bool AllowP5TorchExtinguish(TorchItem __instance, TorchState __0)
    {
        var leaving = Instance?._p5TorchLeavingHand;
        return __0 != TorchState.BlownOut || leaving == null || leaving != __instance;
    }

    private GearItem DropP5NativeEquippedGear(GearItem gear)
    {
        var manager = GameManager.GetPlayerManagerComponent();
        TorchItem burning = null;
        GearItem dropped = null;
        var previousDrop = _nativeVrDropInProgress;
        try
        {
            if (manager != null)
            {
                var previous = _p5TorchLeavingHand;
                try
                {
                    var torch = gear.m_TorchItem;
                    if (torch != null && manager.m_ItemInHands == gear && torch.IsBurning())
                        burning = torch;
                }
                catch (Exception e) { LoggerInstance.Warning("Torch release classification unavailable: " + e.Message); }
                try
                {
                    // The native stow path requests BlownOut inside UnequipImmediate.
                    // A VR world transfer keeps the same Torch and native burn clock.
                    _p5TorchLeavingHand = burning;
                    manager.UnequipImmediate(true);
                }
                finally { _p5TorchLeavingHand = previous; }
            }
            _nativeVrDropInProgress = true;
            dropped = gear.Drop(1, playSound: true, stickToFeet: false, force: true);
            return dropped;
        }
        finally
        {
            _nativeVrDropInProgress = previousDrop;
            if (dropped == null && burning != null && gear.m_InPlayerInventory
                && manager.m_ItemInHands != gear && burning.IsBurning())
                burning.Extinguish(TorchState.BlownOut);
        }
    }

    private static bool TryGetP5TorchBodyLength(GearItem gear,out float length)
    {
        length = 0f;
        var torch = gear?.m_TorchItem;
        if (torch == null) return false;
        try
        {
            // Installed TorchItem owns these solid body objects. Exclude its
            // RadialGradient/particles and preserve the Gear/rigidbody scale.
            var body = torch.m_TorchMeshGameObject;
            if (torch.m_TorchBurntMeshGameObject != null
                && torch.m_TorchBurntMeshGameObject.activeSelf)
                body = torch.m_TorchBurntMeshGameObject;
            if (body == null) return false;
            var min = new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
            var found = false;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!TryGetRendererMeshBounds(renderer,out var bounds)) continue;
                for (var x = -1; x <= 1; x += 2)
                for (var y = -1; y <= 1; y += 2)
                for (var z = -1; z <= 1; z += 2)
                {
                    var point = renderer.transform.TransformPoint(bounds.center
                        + Vector3.Scale(bounds.extents,new Vector3(x,y,z)));
                    point = Quaternion.Inverse(gear.transform.rotation)
                        * (point - gear.transform.position);
                    min = Vector3.Min(min,point);
                    max = Vector3.Max(max,point);
                    found = true;
                }
            }
            var size = max - min;
            length = Mathf.Max(size.x,Mathf.Max(size.y,size.z));
            return found && float.IsFinite(length) && length > 0.001f;
        }
        catch { return false; }
    }

    private bool EndP5TorchSourcePanelOwnership(PhysicalHandGrabState hand)
    {
        if (hand == _p5TorchSourcePanelHand)
        {
            _p5TorchSourcePanelHand = null;
            _p5TorchSourcePanelGear = null;
            _p5TorchSourcePanel = null;
        }
        return false;
    }

    private bool OwnsP5TorchSourcePanel(PhysicalHandGrabState hand)
    {
        try
        {
            var gear=hand?.NativeEquippedItem;
            if(!_sessionStarted||_inspectModeActive||hand==null||hand.NativeReleasePending
                ||hand.HeldItem!=null||gear?.m_TorchItem==null
                ||!(hand.Right?_rightGripButton.Held:_leftGripButton.Held)
                ||GameManager.GetPlayerManagerComponent()?.m_ItemInHands!=gear)
                return EndP5TorchSourcePanelOwnership(hand);
            var panel=InterfaceManager.GetPanel<Panel_TorchLight>();
            if(panel==null || _vrMenuPanels.Count==0)return EndP5TorchSourcePanelOwnership(hand);
            // Native Torch source selection implicitly owns PM.ItemInHands.
            // Only its exact physically held owner survives its own UI. Real
            // Grip release still calls the existing native OnCancel/Drop path.
            var panelTransform = panel.transform;
            foreach(var state in _vrMenuPanels)
                if(state.Panel != null && state.Panel != panelTransform && state.IsOpen)
                    return EndP5TorchSourcePanelOwnership(hand);
            if(panel.IsEnabled())
            {
                _p5TorchSourcePanelHand=hand;
                _p5TorchSourcePanelGear=gear;
                _p5TorchSourcePanel=panel;
                return true;
            }
            // Matched180: native source selection closes its panel before the
            // existing 50ms menu poll. Generic UI cleanup then dropped this
            // exact latched Torch (managed trace frame3450, first caller UI).
            // Retain ONLY the previously observed exact own-panel transaction
            // while all live panels are closed and the modal cache is stale.
            // No timer, native state write, forced equip or real-release delay.
            if(!_menuWasOpen&&!IsGameObjectActive(_menuQuad))
                return EndP5TorchSourcePanelOwnership(hand);
            if (hand == _p5TorchSourcePanelHand && gear == _p5TorchSourcePanelGear
                && panel == _p5TorchSourcePanel && hand.NativeGripLatched)
                return true;
            return EndP5TorchSourcePanelOwnership(hand);
        }
        catch { return EndP5TorchSourcePanelOwnership(hand); }
    }
}
