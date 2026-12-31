using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private void AttachP5SprayAuthoredEmitter(PhysicalHandGrabState hand,
        GameObject renderable, Transform sourceProp, Transform detachedRoot)
    {
        if (hand?.NativeEquippedItem?.m_SprayPaintCan == null
            || hand.NativeWeapon?.m_Renderable != renderable || renderable == null
            || sourceProp == null || detachedRoot == null) return;
        try
        {
            // Installed FPH_SprayCan has no FXInfos. Its authored bone-driven
            // activator owns a separate FX container with the native paint/dot
            // particles. Their old FPS geometry stays behind when the solid Can
            // is baked into the detached prop (172 native runtime evidence).
            // Move that exact referenced container, NOT its individual children:
            // native animation must still own SetActive and emission timing.
            foreach (var activator in hand.NativeWeapon
                .GetComponents<AnimateObjectActiveStatesFromBone>())
            {
                if (activator?.m_Bone == null || activator.m_Objects == null
                    || !activator.m_Bone.IsChildOf(renderable.transform)) continue;
                foreach (var entry in activator.m_Objects)
                {
                    var effect = entry?.m_Object?.transform;
                    if (effect == null || !effect.IsChildOf(renderable.transform)
                        || effect == sourceProp || sourceProp.IsChildOf(effect)
                        || effect.GetComponentsInChildren<ParticleSystem>(true).Length == 0
                        || effect.GetComponentsInChildren<Light>(true).Length != 0
                        || effect.GetComponentsInChildren<Renderer>(true)
                            .Any(HasRenderableMesh)) continue;
                    var localPosition = sourceProp.InverseTransformPoint(effect.position);
                    var localRotation = Quaternion.Inverse(sourceProp.rotation) * effect.rotation;
                    var localScale = DivideScale(effect.lossyScale, sourceProp.lossyScale);
                    if (!float.IsFinite(localPosition.x) || !float.IsFinite(localPosition.y)
                        || !float.IsFinite(localPosition.z)) continue;
                    var state = new NativeEffectTransformState(effect);
                    // Preserve native particles, local simulation, authored TRS,
                    // material, active flag and bone reference. No Play/Stop,
                    // synthetic effect, timer, ray or animation-state changes.
                    effect.SetParent(detachedRoot, false);
                    effect.localPosition = localPosition;
                    effect.localRotation = localRotation;
                    effect.localScale = localScale;
                    SetLayerRecursively(effect, MotionHandsLayer);
                    hand.NativeOriginalWeaponEffectTransformStates.Add(state);
                }
            }
        }
        catch { /* Unknown authored hierarchy retains native effects unchanged. */ }
    }

    private GearItem _p5SprayCommitGear;
    private PhysicalHandGrabState _p5SprayCommitHand;
    private float _p5SprayCommitHp;
    private bool _p5SprayCommitCompleted;

    private void RecordP5SprayCommitInput()
    {
        try
        {
            var player = GameManager.GetPlayerManagerComponent();
            var gear = player?.m_ItemInHands;
            if (gear?.m_SprayPaintCan == null || !player.IsInDecalPlacementMode()) return;
            var hand = _rightPhysicalGrab.NativeEquippedItem == gear ? _rightPhysicalGrab
                : _leftPhysicalGrab.NativeEquippedItem == gear ? _leftPhysicalGrab : null;
            if (hand?.NativeVisualBound != true || !hand.NativeGripLatched
                || hand.NativeReleasePending || !(hand.Right ? _rightGripButton.Held : _leftGripButton.Held)
                || !float.IsFinite(gear.CurrentHP) || gear.CurrentHP <= 0f) return;
            if (_p5SprayCommitHand == hand && _p5SprayCommitGear == gear) return;
            _p5SprayCommitHand = hand;
            _p5SprayCommitGear = gear;
            _p5SprayCommitHp = gear.CurrentHP;
            _p5SprayCommitCompleted = false;
        }
        catch { /* Unknown commit identity retains baseline cleanup. */ }
    }

    private bool RetainP5CommittedSprayPresentation(PhysicalHandGrabState hand, bool allowReleaseEdge = false)
    {
        try
        {
            var gear = _p5SprayCommitGear;
            var player = GameManager.GetPlayerManagerComponent();
            if (hand == null || hand != _p5SprayCommitHand || gear == null
                || hand.NativeEquippedItem != gear || gear.m_SprayPaintCan == null
                || hand.HeldItem != null || !hand.NativeVisualBound || !hand.NativeGripLatched
                || !_sessionStarted || _inspectModeActive || player == null
                || player.m_ItemInHands != null || player.IsInDecalPlacementMode()
                || !gear.m_InPlayerInventory || !float.IsFinite(gear.CurrentHP)
                || gear.CurrentHP <= 0f || gear.CurrentHP >= _p5SprayCommitHp) return false;
            var grip = hand.Right ? _rightGripButton : _leftGripButton;
            if (!grip.Held && !(allowReleaseEdge && (grip.ReleasedThisFrame
                || (_p5SprayCommitCompleted && hand.NativeReleasePending)))) return false;
            var panel = InterfaceManager.GetPanel<Panel_SprayPaint>();
            if (panel == null || panel.IsEnabled() || panel.m_SprayPaintCanToUse != gear) return false;
            foreach (var state in _vrMenuPanels)
                if (state.Panel == null || state.IsOpen) return false;
            // HUMAN143: native OnPlacedown commits paint and dequips into
            // inventory, but physical Grip still owns the detached presentation.
            // Never write native m_ItemInHands or re-equip. The existing hand
            // wrapper retains only presentation until intentional release/Stow;
            // any other native owner, real modal UI, depletion or unknown state
            // immediately takes the baseline cleanup path.
            _p5SprayCommitCompleted = true;
            return true;
        }
        catch { return false; }
    }

    private void ClearP5SprayCommitPresentation(PhysicalHandGrabState hand)
    {
        if (hand != _p5SprayCommitHand) return;
        _p5SprayCommitHand = null;
        _p5SprayCommitGear = null;
        _p5SprayCommitHp = 0f;
        _p5SprayCommitCompleted = false;
    }

    private bool OwnsP5SpraySelectionPanel(PhysicalHandGrabState hand)
    {
        try
        {
            var gear = hand?.NativeEquippedItem;
            if (!_sessionStarted || _inspectModeActive || hand?.NativeReleasePending == true || hand?.HeldItem != null
                || gear?.m_SprayPaintCan == null
                || GameManager.GetPlayerManagerComponent()?.m_ItemInHands != gear) return false;
            var panel = InterfaceManager.GetPanel<Panel_SprayPaint>();
            var matches = panel?.IsEnabled() == true && panel.m_SprayPaintCanToUse == gear;
            return matches;
        }
        catch { return false; } // Unknown UI/native identity retains baseline cleanup.
    }
    private bool OwnsP5SprayPlacementAfterPanelClose(PhysicalHandGrabState hand)
    {
        try
        {
            var gear = hand?.NativeEquippedItem;
            var player = GameManager.GetPlayerManagerComponent();
            if (!_sessionStarted || _inspectModeActive || hand == null
                || hand.NativeReleasePending || hand.HeldItem != null
                || gear?.m_SprayPaintCan == null || player?.m_ItemInHands != gear
                || !(hand.Right ? _rightGripButton.Held : _leftGripButton.Held)
                || !player.IsInDecalPlacementMode()) return false;
            var panel = InterfaceManager.GetPanel<Panel_SprayPaint>();
            if (panel == null || panel.IsEnabled() || panel.m_SprayPaintCanToUse != gear)
                return false;

            // A native selection-panel close enters PlaceDecal immediately, but
            // the later menu pass samples modal state on its existing schedule.
            // Only this same physically held Can may outlive that stale cache.
            // Any live/unknown panel or a real release retains normal UI cleanup.
            if (_vrMenuPanels.Count == 0) return false;
            foreach (var state in _vrMenuPanels)
                if (state.Panel == null || state.IsOpen) return false;
            return true;
        }
        catch { return false; } // Unknown state preserves normal cleanup.
    }

    private const int P5DecalMask = 0x101C0B41;

    private sealed class P5SprayRayScope
    {
        public Vector3 NativeOrigin,NativeDirection,XrOrigin,XrDirection;
        public bool Mapped;
        public bool MeshPlacement;
        public float Reach;
    }
    [ThreadStatic] private static P5SprayRayScope _p5SprayRayScope;
    private bool _p5SprayRayInstalled,_p5SprayRayInstallAttempted;

    // The hole has one extra native ray, separate from the ordinary mesh query.
    // 2.61 CheckForValidHolePlacement reads only the argument's transform.
    // A disabled, never activated stand-in lets the original code keep its own
    // distance, layers and decision. Neither live camera is moved.
    private vp_FPSCamera _iceQueryOrigin;
#if !WINTERMUTE
    private static void AlignIceValidation(PlayerManager __instance,ref vp_FPSCamera __0)
    {
        var scope=_p5SprayRayScope;
        var mod=Instance;
        if(scope==null || !scope.MeshPlacement || !scope.Mapped || mod?._sessionStarted!=true || mod._iceBridgeFailed
            || __instance==null || __instance.m_ObjectToPlaceIceFishingHole==null || __0==null
            || __0!=GameManager.GetVpFPSCamera() || !IsNativeSurvivalPlacement(__instance))return;
        try {
            if(mod._iceQueryOrigin==null){
                var root=new GameObject("TLDVR-IcePlacementQuery");
                root.SetActive(false);
                try {
                    var origin=root.AddComponent<vp_FPSCamera>();
                    origin.enabled=false;
                    mod._iceQueryOrigin=origin;
                }catch{UnityEngine.Object.Destroy(root);throw;}
                mod.LoggerInstance.Msg("Ice placement uses the same tracked ray for both native checks.");
            }
            mod._iceQueryOrigin.transform.SetPositionAndRotation(scope.XrOrigin,Quaternion.LookRotation(scope.XrDirection));
            __0=mod._iceQueryOrigin;
        }catch(Exception ex){
            if(!mod._iceBridgeFailed)mod.LoggerInstance.Warning("Extra ice placement check kept native view: "+ex.Message);
            mod._iceBridgeFailed=true;
        }
    }
#endif
    private bool _iceBridgeFailed;

    private void InstallP5SprayRayHooks()
    {
        if (_p5SprayRayInstallAttempted) return;
        _p5SprayRayInstallAttempted = true;
        try
        {
            var check = typeof(PlayerManager).GetMethod("DoPositionCheck",BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var cast = typeof(PhysicsScene).GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Single(m => m.Name == "Raycast" && m.ReturnType == typeof(int)
                    && m.GetParameters().Length == 6);
            HarmonyMethod Hook(string name) => new(typeof(CoreMod).GetMethod(name,BindingFlags.Static | BindingFlags.NonPublic));
            // Both installed native bodies are substantial/distinct (not tiny
            // aliased Bow completion setters). Only the array raycast is hooked.
            // Install inactive query hook first; a failed scope install changes nothing.
            _harmony.Patch(cast,prefix: Hook(nameof(P5SprayRaycastPrefix)));
            _harmony.Patch(check,prefix: Hook(nameof(P5SprayPositionPrefix)),finalizer: Hook(nameof(P5SprayPositionFinalizer)));
            _p5SprayRayInstalled = true;
#if !WINTERMUTE
            try {
                var ice=typeof(PlayerManager).GetMethod("CheckForValidHolePlacement", BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
                _harmony.Patch(ice,prefix: Hook(nameof(AlignIceValidation)));
            } catch(Exception ex){ LoggerInstance.Warning("Ice placement ray unavailable: "+ex.Message); }
#endif
            LoggerInstance.Msg("P5-SPRAY ray-bridge installed: native scoped placement query only; camera writes=False mask/range/eligibility unchanged.");
        }
        catch (Exception exception)
        {
            LoggerInstance.Warning($"P5-SPRAY ray-bridge fail-open installation={exception.GetType().Name}:{exception.Message}");
        }
        try
        {
            var rotate = typeof(Utils).GetMethod(nameof(Utils.InputControlRotate),
                new[] { typeof(MonoBehaviour), typeof(float), typeof(float) });
            _harmony.Patch(rotate, postfix: new HarmonyMethod(typeof(CoreMod), nameof(NativePlacementRotationPostfix)));
        }
        catch (Exception exception) { LoggerInstance.Warning("VR placement rotation unavailable: " + exception.Message); }
    }

    private int _placementObject, _placementFocus;
    private bool _placementStickArmed;
    private Transform _placementTwistAim;
    private Quaternion _placementTwistRotation;
    private float _placementTwist;
    private int _placementTwistFrame=-1;

    private static void NativePlacementRotationPostfix(MonoBehaviour __0, float __2, ref float __result)
    {
        var mod = Instance;
        if (mod == null || !mod.SharedTrackedGameplay() || (!mod._rightControllerTracked && !mod._leftControllerTracked)) return;
        var player = __0?.TryCast<PlayerManager>();
        if (!IsNativeSurvivalPlacement(player)) return;
        var owner = player.m_ObjectToPlace.GetInstanceID();
        var generation = System.Threading.Volatile.Read(ref mod._p5InteractionFocusGeneration);
        if (owner != mod._placementObject || generation != mod._placementFocus)
        {
            mod._placementObject = owner;
            mod._placementFocus = generation;
            mod._placementStickArmed = false;
            mod._placementTwistAim=null;
        }
        var aim=mod.PlacementAim(player);
        if(aim && mod._placementTwistFrame!=Time.frameCount){
            mod._placementTwistFrame=Time.frameCount;
            if(aim!=mod._placementTwistAim){
                mod._placementTwistAim=aim;mod._placementTwist=0f;
            }else{
                var previous=mod._placementTwistRotation;
                var transported=Quaternion.FromToRotation(previous*Vector3.forward,aim.forward)*(previous*Vector3.up);
                var projected=Vector3.ProjectOnPlane(transported,aim.forward);
                if(projected.sqrMagnitude>.04f)
                    mod._placementTwist+=Vector3.SignedAngle(projected,aim.up,aim.forward);
            }
            mod._placementTwistRotation=aim.rotation;
            if(Mathf.Abs(mod._placementTwist)>=12f && Mathf.Approximately(__result,0f)){
                float sign=Mathf.Sign(mod._placementTwist);
                __result=-sign*__2;
                mod._placementTwist-=sign*12f;
                return;
            }
        }
        mod.SampleMotionControllerInput();
        if (!mod._p5LookStickReadable) { mod._placementStickArmed = false; return; }
        var stick = mod.ReadP5FocusedStick(mod._rightControllerStick, .18f,
            mod._p5LookStickReadable, ref mod._p5LookArmedGeneration);
        if (Mathf.Abs(stick.y) < .25f) { mod._placementStickArmed = true; return; }
        if (!mod._placementStickArmed || Mathf.Abs(stick.y) < .65f || Mathf.Abs(stick.x) > .45f) return;
        mod._placementStickArmed = false;
        // TLD owns the angle per wheel notch and applies the returned angle to the mesh.
        if (Mathf.Approximately(__result, 0f)) __result = Mathf.Sign(stick.y) * __2;
    }

    private float wheelPlacementUntil=-1;
    private GameObject _placementGhost;
    private bool placementLeft,placementByHand;
    private int placementSwitch=-1;

    private Transform PlacementAim(PlayerManager pm)
    {
        if(_placementGhost!=pm.m_ObjectToPlace){
            _placementGhost=pm.m_ObjectToPlace;
            bool fromWheel = Time.unscaledTime <= wheelPlacementUntil;
#if !WINTERMUTE
            bool decoration = pm.m_ObjectToPlaceDecorationItem != null
                || GameManager.GetSafehouseManager()?.IsCustomizing() == true;
#else
            const bool decoration=false; // No safehouse decorations in the campaign.
#endif
            placementLeft = fromWheel || (decoration && !_activeWorldInteractionRight);
            // Inventory Use and the wheel both enter TLD's PlaceMesh mode.
            // Inventory uses the right-hand pointer, the wheel retains the left hand.
            placementByHand = true;
            wheelPlacementUntil=-1;
        }
        if(!placementByHand || !_sessionFocused)return null;
        return placementLeft ? (_leftControllerTracked?_leftPlacementAim:null)
            : (_rightControllerTracked?_rightControllerAimAnchor:null);
    }

    private bool PlacementEdge(PlayerManager pm,bool left,bool right)
    {
        var aim=PlacementAim(pm);
        if(!placementByHand)return true;
        if(left==right || placementSwitch==Time.frameCount)return false;
        if(left==placementLeft)return aim!=null;
        placementLeft=left;
        placementSwitch=Time.frameCount;
        return false;
    }

    private static bool IsNativeSurvivalPlacement(PlayerManager player)
    {
        return player != null && player.GetControlMode() == PlayerControlMode.PlaceMesh
            && player.IsInMeshPlacementMode() && player.m_ObjectToPlace != null;
    }

    private static void P5SprayPositionPrefix(PlayerManager __instance, out P5SprayRayScope __state)
    {
        __state = _p5SprayRayScope;
        _p5SprayRayScope = null;
        try
        {
            var mod = Instance;
            if (mod?._sessionStarted != true || !mod._p5SprayRayInstalled || __instance == null) return;
            var mesh = IsNativeSurvivalPlacement(__instance);
            if (!mesh)
            {
                var gear = __instance.m_ItemInHands;
                if (gear?.m_SprayPaintCan == null || !__instance.IsInDecalPlacementMode()
                    || __instance.m_DecalToPlace == null || __instance.m_ObjectToPlaceGearItem != null
#if !WINTERMUTE
                    || __instance.m_ObjectToPlaceDecorationItem != null) return;
#else
) return;
#endif
                var owner = mod._rightPhysicalGrab.NativeEquippedItem == gear ? mod._rightPhysicalGrab
                    : mod._leftPhysicalGrab.NativeEquippedItem == gear ? mod._leftPhysicalGrab : null;
                if (owner?.NativeVisualBound != true || owner.NativeReleasePending) return;
            }
            var fps = GameManager.GetVpFPSCamera();
            var xr = mod._xrWorldCamera;
            if (fps == null || xr == null) return;
            var nativeOrigin = fps.transform.position;
            var xrOrigin = xr.transform.position;
            var nativeDirection = fps.transform.forward;
            var xrDirection = xr.transform.forward;
            if(mesh && mod.PlacementAim(__instance) is { } aim){
                xrOrigin=aim.position;
                xrDirection=aim.forward;
            }
            // The body and tracked eye have different standing heights. The native
            // placement code still decides range from the player camera to the hit.
            var separation = (xrOrigin - nativeOrigin).sqrMagnitude;
            var reach = __instance.m_PlacementDistance;
            if (!float.IsFinite(separation) || !float.IsFinite(reach) || reach <= 0f
                || separation > reach * reach
                || !float.IsFinite(xrOrigin.x) || !float.IsFinite(xrOrigin.y) || !float.IsFinite(xrOrigin.z)
                || !float.IsFinite(xrDirection.x) || !float.IsFinite(xrDirection.y) || !float.IsFinite(xrDirection.z)) return;
            // Do not start a decal ray beyond a solid surface between the eyes.
            if (!mesh && separation > .0001f && Physics.Linecast(nativeOrigin, xrOrigin,
                    P5DecalMask, QueryTriggerInteraction.Ignore)) return;
            _p5SprayRayScope = new P5SprayRayScope { NativeOrigin=nativeOrigin, NativeDirection=nativeDirection,
                XrOrigin=xrOrigin, XrDirection=xrDirection, MeshPlacement=mesh, Reach=reach };
        }
        catch { _p5SprayRayScope = null; }
    }

    private static void P5SprayRaycastPrefix(ref Vector3 origin, ref Vector3 direction, int layerMask,
        ref float maxDistance, QueryTriggerInteraction queryTriggerInteraction)
    {
        var scope = _p5SprayRayScope;
        if (scope == null || !float.IsPositiveInfinity(maxDistance)
            || queryTriggerInteraction != QueryTriggerInteraction.Ignore
            || (origin-scope.NativeOrigin).sqrMagnitude > .000001f
            || Vector3.Dot(direction.normalized,scope.NativeDirection) < .99999f) return;
        if (scope.MeshPlacement)
        {
            // Survival 2.60 uses these two base masks and conditionally includes
            // layer 17 in its single nonallocating view ray inside DoPositionCheck.
            int nativeMask = layerMask & ~(1 << 17);
            if (scope.Mapped || (nativeMask != P5DecalMask && nativeMask != 0x10000100)) return;
            if ((scope.XrOrigin - scope.NativeOrigin).sqrMagnitude > .0001f
                && Physics.Linecast(scope.NativeOrigin, scope.XrOrigin, layerMask, queryTriggerInteraction)) return;
        }
        else if (layerMask != P5DecalMask) return;
        if(scope.MeshPlacement)maxDistance=scope.Reach;
        origin = scope.XrOrigin;
        direction = scope.XrDirection;
        scope.Mapped = true;
    }

    private static Exception P5SprayPositionFinalizer(Exception __exception, P5SprayRayScope __state)
    {
        _p5SprayRayScope = __state;
        return __exception; // Never swallow a native exception.
    }
}
