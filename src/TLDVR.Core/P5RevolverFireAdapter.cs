using HarmonyLib;
using Il2Cpp;
using System.Reflection;
using UnityEngine;

namespace TLDVR.Core;

// Native Gun spatial bridge. Rifle shares this boundary only after its real
// Fire/source/emission/FX gate (Core110). Native schedules and spring stay owners.
// Diagnostics are not an activation prerequisite and never decide gameplay.
public sealed partial class CoreMod
{
    private sealed class P5RevolverEffects
    {
        public PhysicalHandGrabState Hand;
        public vp_FPSShooter Shooter;
        public GameObject Anchor;
        public NativeEffectTransformState Transform;
        public Transform OriginalRenderTransform;
        public readonly List<MotionRendererState> Renderers = new();
    }
    private P5RevolverEffects _p5RevolverEffects;
    private vp_FPSShooter _p5RevolverRecoilShooter;
    private GearItem _p5RevolverRecoilGear;
    private Vector2 _p5PropLastNativeRecoil,_p5PropReturnFrom,_p5PropRecoilOutput;
    private float _p5PropShotStarted,_p5PropReturnStarted,_p5PropReturnDuration;
    private bool _p5PropReturning;
    private int _p5PropRecoilFrame=-1;
    private Vector2 _p5RecoilLastNativeCurrent;
    private bool _p5RevolverFault;
    private bool _p5RevolverHooksInstalled;
    private vp_FPSShooter _p5ActiveNativeFire;
    private RumbleEffect _p5RevolverRumble;
    private GearItem _p5RevolverRumbleGear;
    private bool _p5RevolverRumbleRight;
    private int _p5RevolverHapticFrame = -1;

    private void TryInstallP5RevolverFireHooks(Assembly assembly)
    {
        if (_p5RevolverHooksInstalled) return;
        _p5RevolverHooksInstalled = true;
        try
        {
            HarmonyMethod H(string n) => new(typeof(CoreMod).GetMethod(n,BindingFlags.Static | BindingFlags.NonPublic));
            _harmony.Patch(assembly.GetType("Il2Cpp.vp_FPSShooter").GetMethod("ShowMuzzleFlash"),                prefix: H(nameof(P5RevolverMuzzlePrefix)),postfix: H(nameof(P5RevolverMuzzleRestore)),finalizer: H(nameof(P5RevolverMuzzleFinalizer)));
            _harmony.Patch(assembly.GetType("Il2Cpp.vp_FPSWeapon").GetMethod("PlayFireAnimation"),                postfix: H(nameof(P5RevolverAnimationPostfix)));
            _harmony.Patch(assembly.GetType("Il2Cpp.GunItem").GetMethod("Fired"),prefix: H(nameof(P5RevolverProjectilePrefix)));
            _harmony.Patch(typeof(vp_FPSShooter).GetMethod("Fire"),prefix: H(nameof(P5RevolverFireContextPrefix)),                postfix: H(nameof(P5RevolverFireContextPostfix)),finalizer: H(nameof(P5RevolverFireContextFinalizer)));
            // Installed GunItem.Update is a unique, full 0x8D3-byte entry, not
            // a shared tiny animation setter. Its stamina branch uses native
            // Fire eligibility as an Aim proxy, even for authored hip-fire.
            _harmony.Patch(typeof(GunItem).GetMethod("Update"),prefix: H(nameof(P5RifleCarryUpdatePrefix)),
                postfix: H(nameof(P5RifleCarryUpdatePostfix)),finalizer: H(nameof(P5RifleCarryUpdateFinalizer)));
            _harmony.Patch(typeof(RumbleEffectManager).GetMethod("PlayEffect",new[] { typeof(RumbleEffectManager.RumbleEffectType) }),                postfix: H(nameof(P5RevolverNativeRumblePostfix)));
            LoggerInstance.Msg("P5-REV-FIRE native-muzzle-anchor/native-recoil-bridge installed=True");
        }
        catch (Exception e) { P5RevolverFault(e); }
        TryInstallP5NativeFireObservation();
        TryInstallP5AmmoSaveBoundary();
        TryInstallP5RifleWorldRoundBoundary();
        InstallP5FirearmMechanismState();
    }
    private static void P5RevolverFireContextPrefix(object __instance)
    {
        try
        {
            var core = Instance; var shooter = __instance as vp_FPSShooter; var hand = core?.FindP5SpatialGunHand();
            core._p5ActiveNativeFire = hand != null && shooter?.m_Weapon?.m_GunItem == hand.NativeEquippedItem?.m_GunItem ? shooter : null;
            core.BeginP5NativeFireObservation(shooter);
        }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private static void P5RevolverFireContextPostfix(vp_FPSShooter __instance) { if (Instance != null) { Instance.CompleteP5DirectGunFire(__instance); Instance.EndP5NativeFireObservation(); Instance._p5ActiveNativeFire = null; } }
    private static Exception P5RevolverFireContextFinalizer(Exception __exception) { if(Instance!=null){Instance._p5ActiveNativeFire=null;Instance._p5NativeFireObservation=null;} return __exception; }
    private static void P5RevolverNativeRumblePostfix(RumbleEffectManager.RumbleEffectType __0)
    {
        try
        {
            var core = Instance; var hand = core?.FindP5SpatialGunHand();
            if (hand == null || core._p5ActiveNativeFire?.m_Weapon?.m_GunItem != hand.NativeEquippedItem?.m_GunItem) return;
            RumbleEffect effect = null;
            if (RumbleEffectManager.m_RumbleEffectsDict == null
                || !RumbleEffectManager.m_RumbleEffectsDict.TryGetValue(__0,out effect) || effect == null || !effect.m_IsPlaying) return;
            core._p5RevolverRumble = effect;
            core._p5RevolverRumbleGear = hand.NativeEquippedItem;
            core._p5RevolverRumbleRight = hand.Right;
            core.LoggerInstance.Msg($"P5-REV-FIRE native-haptic-envelope bound=True type={__0} duration={effect.m_Duration:F7} hand={(hand.Right ? "right" : "left")} nativeRumbleEnabled={InputManager.m_IsRumbleEnabled} mapping=actual-native-values/max-low-high-single-XR-amplitude");
        }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private static void P5RevolverMuzzlePrefix(object __instance, out GameObject __state)
    {
        __state = null;
        var shooter = __instance as vp_FPSShooter;
        if (shooter == null) return;
        __state = shooter.m_MuzzleFlashTagObject;
        try
        {
            var core = Instance;
            var hand = core?.FindP5SpatialGunHand();
            if (hand == null || shooter.m_Weapon?.m_GunItem != hand.NativeEquippedItem?.m_GunItem) return;
            core.EnsureP5RevolverEffects(hand,shooter);
            if (core._p5RevolverEffects?.Shooter == shooter)
                shooter.m_MuzzleFlashTagObject = core._p5RevolverEffects.Anchor;
        }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private static Exception P5RevolverMuzzleFinalizer(object __instance, GameObject __state, Exception __exception)
    {
        try { if (__instance is vp_FPSShooter shooter) shooter.m_MuzzleFlashTagObject = __state; }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
        return __exception;
    }
    private static void P5RevolverMuzzleRestore(object __instance, GameObject __state)
    {
        try { if (__instance is vp_FPSShooter shooter) shooter.m_MuzzleFlashTagObject = __state; }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private static void P5RevolverProjectilePrefix(object __instance, GameObject __0)
    {
        try
        {
            var core = Instance;
            var hand = core?.FindP5SpatialGunHand();
            var shooter = core?._vrComfortFpsCamera?.CurrentShooter;
            if (hand == null || __0 == null || __instance as GunItem != hand.NativeEquippedItem?.m_GunItem
                || shooter?.m_Weapon?.m_GunItem != hand.NativeEquippedItem.m_GunItem
                || !core.TryP5RevolverMuzzle(hand,out var muzzle,out var barrel)) return;
            // Native Fire already owns ammo, accuracy/random spread and bullet type.
            // Move only that completed bullet's spatial basis, before vp_Bullet.Start.
            var nativeRotation = __0.transform.rotation;
            var spread = Quaternion.Inverse(shooter.m_Camera.transform.rotation) * nativeRotation;
            var rotation = barrel * spread;
            var controller = PlayerManager.GetPlayerController();
            if (controller == null) return;
            // Native helper expects the emitter offset from the player-space origin;
            // its horizontal extent minus capsule radius defines the backwards guard.
            // Keep its native ray mask, trigger policy and hit correction unchanged.
            var emitterOffset = controller.transform.InverseTransformPoint(muzzle);
            var position = PlayerManager.MaybeAdjustShotPositionForNearShot(emitterOffset,muzzle,rotation * Vector3.forward);
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z)) return;
            __0.transform.SetPositionAndRotation(position,rotation);
            core.LoggerInstance.Msg($"P5-REV-FIRE projectile-spatial-bridge gear={SafeInstanceId(hand.NativeEquippedItem)} projectile={SafeInstanceId(__0)} muzzle={muzzle.ToString("F7")} position={position.ToString("F7")} spreadQ={spread.ToString("F7")} barrelQ={barrel.ToString("F7")} projectileQ={rotation.ToString("F7")} guardOffset={emitterOffset.ToString("F7")} nativeGuard=True");
        }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private static void P5RevolverAnimationPostfix(object __instance)
    {
        try
        {
            var core = Instance;
            var weapon = __instance as vp_FPSWeapon;
            var hand = core?.FindP5SpatialGunHand();
            if (hand == null || weapon?.m_GunItem != hand.NativeEquippedItem?.m_GunItem) return;
            core.BeginP5RifleAuthoredFire(hand);
            var shooter = core._vrComfortFpsCamera?.CurrentShooter;
            if (shooter?.m_Weapon != weapon) return;
            core._p5RevolverRecoilShooter = shooter;
            core._p5RevolverRecoilGear = hand.NativeEquippedItem;
            core._p5RecoilLastNativeCurrent = shooter.m_Camera.m_RecoilSpring.m_Current;
            core._p5PropShotStarted=Time.realtimeSinceStartup;
            core._p5PropReturning=false;core._p5PropLastNativeRecoil=Vector2.zero;core._p5PropRecoilFrame=-1;
        }
        catch (Exception e) { Instance?.P5RevolverFault(e); }
    }
    private bool TryP5RevolverMuzzle(PhysicalHandGrabState hand, out Vector3 position, out Quaternion rotation)
    {
        position = default; rotation = Quaternion.identity;
        var emission = hand?.NativeWeapon?.m_BulletEmissionPoint?.transform;
        var source = hand?.NativeSourceProp;
        var visual = hand?.NativeWeaponTransform;
        if (!IsP5SpatialGun(hand?.NativeEquippedItem) || !hand.NativeVisualBound
            || emission == null || source == null || visual == null) return false;
        position = visual.TransformPoint(source.InverseTransformPoint(emission.position));
        if(hand.NativeEquippedItem.m_GunItem.m_GunType==GunType.Rifle&&TryP5RifleVisibleMuzzle(hand,out var actualMuzzle))position=actualMuzzle;
        rotation = visual.rotation * Quaternion.Inverse(source.rotation) * emission.rotation;
        return float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);
    }
    private void EnsureP5RevolverEffects(PhysicalHandGrabState hand, vp_FPSShooter shooter)
    {
        if (!TryP5RevolverMuzzle(hand,out var p,out var q) || shooter.m_MuzzleFlashComponent == null) return;
        if (_p5RevolverEffects != null && (_p5RevolverEffects.Hand != hand || _p5RevolverEffects.Shooter != shooter))
            ReleaseP5RevolverEffects(_p5RevolverEffects.Hand);
        if (_p5RevolverEffects == null)
        {
            var fx = shooter.m_MuzzleFlashComponent;
            var state = new P5RevolverEffects { Hand = hand, Shooter = shooter,
                Anchor = new GameObject("TLDVR-Revolver-NativeMuzzle"), Transform = new NativeEffectTransformState(fx.transform),
                OriginalRenderTransform = fx.m_RenderTransform };
            _p5RevolverEffects = state;
            // Retain actual native particle instances, authored materials and timing.
            // Isolate their parent from the animated flatscreen rig, at unit world scale.
            fx.transform.SetParent(null,true);
            foreach (var t in fx.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = MotionHandsLayer;
            foreach (var r in fx.GetComponentsInChildren<Renderer>(true))
            {
                state.Renderers.Add(new MotionRendererState(r));
                if (r.sharedMaterial != null) r.enabled = true;
            }
            LoggerInstance.Msg($"P5-REV-FIRE fx-bound hand={(hand.Right ? "right" : "left")} owner={DescribeP5Object(fx)} anchor={DescribeP5Object(state.Anchor)} nativeInstances=True renderers={state.Renderers.Count}");
        }
        _p5RevolverEffects.Anchor.transform.SetPositionAndRotation(p,q);
        // vp_MuzzleFlash.Update moves the owner to m_RenderTransform. Establish it
        // before Shoot places child systems in world space, avoiding a first-shot
        // second parent displacement when native Update runs later in the frame.
        shooter.m_MuzzleFlashComponent.transform.SetPositionAndRotation(p,q);
    }
    private void UpdateP5RevolverEffects(PhysicalHandGrabState hand)
    {
        try
        {
            if (_p5RevolverEffects != null && _p5RevolverEffects.Hand != hand
                && IsP5SpatialGun(hand.NativeEquippedItem)
                && _p5RevolverEffects.Shooter?.m_Weapon?.m_GunItem == hand.NativeEquippedItem.m_GunItem)
                _p5RevolverEffects.Hand = hand; // Existing native handoff; no ownership decision.
            if (_p5RevolverEffects?.Hand != hand) return;
            if (!TryP5RevolverMuzzle(hand,out var p,out var q)) { ReleaseP5RevolverEffects(hand); return; }
            _p5RevolverEffects.Anchor.transform.SetPositionAndRotation(p,q);
            _p5RevolverEffects.Shooter.m_MuzzleFlashComponent.transform.SetPositionAndRotation(p,q);
            UpdateP5RevolverHaptics(hand);
        }
        catch (Exception e) { P5RevolverFault(e); ReleaseP5RevolverEffects(hand); }
    }
    private void ReleaseP5RevolverEffects(PhysicalHandGrabState hand)
    {
        if (_p5RevolverEffects?.Hand != hand) return;
        var state = _p5RevolverEffects; _p5RevolverEffects = null;
        try
        {
            if (state.Shooter?.m_MuzzleFlashComponent != null)
                state.Shooter.m_MuzzleFlashComponent.m_RenderTransform = state.OriginalRenderTransform;
            state.Transform.Restore();
            foreach (var r in state.Renderers) r.Restore();
            if (state.Anchor != null) UnityEngine.Object.Destroy(state.Anchor);
        }
        catch (Exception e) { P5RevolverFault(e); }
    }
    private void UpdateP5RevolverHaptics(PhysicalHandGrabState hand)
    {
        // Native manager owns time, curves and stop. Respect its rumble enable;
        // OpenXR exposes one amplitude, so combine actual low/high output only.
        if (_p5RevolverRumble == null || ! _p5RevolverRumble.m_IsPlaying
            || !InputManager.m_IsRumbleEnabled || Time.timeScale <= 0f
            || hand.NativeEquippedItem != _p5RevolverRumbleGear || hand.Right != _p5RevolverRumbleRight
            || _p5RevolverHapticFrame == Time.frameCount) return;
        _p5RevolverHapticFrame = Time.frameCount;
        var high = _p5RevolverRumble.GetHighFrequencyValue();
        var low = _p5RevolverRumble.GetLowFrequencyValue();
        if (!float.IsFinite(high) || !float.IsFinite(low)) return;
        var amplitude = Mathf.Clamp01(Mathf.Max(high,low));
        if (amplitude > 0f) PulseControllerHaptics(hand.Right,amplitude,Mathf.Max(Time.unscaledDeltaTime,1f / 120f));
    }
    private void ApplyP5RevolverNativeRecoil(PhysicalHandGrabState hand, ref Quaternion rotation)
    {
        try
        {
            if (hand.NativeEquippedItem != _p5RevolverRecoilGear
                || _p5RevolverRecoilShooter?.m_Camera == null) return;
            var recoil = _p5RevolverRecoilShooter.m_Camera.m_RecoilSpring.m_Current;
            if (!float.IsFinite(recoil.x) || !float.IsFinite(recoil.y)) return;
            if(_p5PropRecoilFrame!=Time.frameCount){
                _p5PropRecoilFrame=Time.frameCount;
                var now=Time.realtimeSinceStartup;
                if(recoil==Vector2.zero&&_p5PropLastNativeRecoil!=Vector2.zero){
                    // Actual native20: RecoilSpring.Reset jumps11.75/17.97deg
                    // to zero in one frame. Keep the genuine kick, then return
                    // only the prop/attached hand over its measured native fire
                    // interval. No controller smoothing or native spring write.
                    _p5PropReturning=true;_p5PropReturnFrom=_p5PropLastNativeRecoil;
                    _p5PropReturnStarted=now;
                    _p5PropReturnDuration=Mathf.Clamp(now-_p5PropShotStarted,1f/120f,1.2f);
                }
                if(recoil!=Vector2.zero){_p5PropReturning=false;_p5PropRecoilOutput=recoil;}
                else if(_p5PropReturning){
                    var t=Mathf.Clamp01((now-_p5PropReturnStarted)/_p5PropReturnDuration);
                    _p5PropRecoilOutput=_p5PropReturnFrom*(1f-Mathf.SmoothStep(0,1,t));
                    if(t>=1)_p5PropReturning=false;
                }else _p5PropRecoilOutput=Vector2.zero;
                _p5PropLastNativeRecoil=recoil;
            }
            recoil=_p5PropRecoilOutput;
            var emission = hand.NativeWeapon?.m_BulletEmissionPoint?.transform;
            if (emission == null || hand.NativeSourceProp == null) return;
            var barrelBasis = Quaternion.Inverse(hand.NativeSourceProp.rotation) * emission.rotation;
            // Native current.x is yaw, current.y is pitch. Reuse the actual native
            // spring waveform in barrel coordinates; no camera write or invented kick.
            rotation *= barrelBasis * Quaternion.Euler(-recoil.y,recoil.x,0f) * Quaternion.Inverse(barrelBasis);
        }
        catch (Exception e) { P5RevolverFault(e); }
    }
    private void FilterP5NativeRecoilLook(ref Vector2 delta)
    {
        // Installed RecoilSpring.Update computes newCurrent-oldCurrent and
        // passes that exact delta to the already qualified UpdateMouseLook.
        // HUMAN172 and matched172 prove its yaw rotates the Body and XR view.
        // Keep the authored spring and prop transfer; only its camera route is
        // removed. Ordinary mouse/body turning is not a matching spring delta.
        try
        {
            var camera = _p5RevolverRecoilShooter?.m_Camera;
            var hand = FindP5SpatialGunHand();
            if (camera == null || camera != _vrComfortFpsCamera || hand == null
                || hand.NativeEquippedItem != _p5RevolverRecoilGear
                || camera.CurrentShooter != _p5RevolverRecoilShooter) return;
            var current = camera.m_RecoilSpring.m_Current;
            var authoredDelta = current - _p5RecoilLastNativeCurrent;
            if (!float.IsFinite(authoredDelta.x) || !float.IsFinite(authoredDelta.y)) return;
            // Exact arithmetic, not a tolerance that could consume user input.
            if (authoredDelta.x != 0f && delta.x == authoredDelta.x)
                delta = new Vector2(0f,delta.y);
            _p5RecoilLastNativeCurrent = current;
        }
        catch { /* Unknown input/source retains the existing P0 path. */ }
    }
    private void P5RevolverFault(Exception e)
    {
        if (_p5RevolverFault) return;
        _p5RevolverFault = true;
        LoggerInstance.Warning($"P5-REV-FIRE fail-open fault={e.GetType().Name}:{e.Message}");
    }
}
